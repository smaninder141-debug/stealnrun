using System;
using System.Collections.Generic;
using StealAndRun.Combat;
using StealAndRun.Heat;
using StealAndRun.Loot;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace StealAndRun.AI
{
    /// <summary>An AI officer's job (GDD §9.3), on every machine.</summary>
    public enum PoliceState : byte { Patrol = 0, Search = 1, Pursue = 2, Cuff = 3, Recover = 4, Down = 5 }

    /// <summary>The weapon an AI officer has drawn, on every machine: a drawn one panics pedestrians who see it (GDD §9.1).</summary>
    public enum PoliceWeapon : byte { None = 0, Taser = 1, Pistol = 2 }

    /// <summary>
    /// An AI police officer on foot (GDD §9.3). The server runs it. It sees like a cop (GDD §4.3), and whatever it sees
    /// counts as a cop seeing it (<see cref="HeatSystem"/> asks <see cref="CanSee"/>); it knows only what the cops' map
    /// shows plus its own eyes, and goes after robbers with heat only. Every think it takes one job, in order: a cuff or a
    /// recovery it has under way; cuff a robber with heat who is down or knocked over; pursue a Spotted robber with the
    /// force their heat allows (watch, taser and tackle, guns), holding fire unless only the robber can be hit; recover a
    /// loose bag it sees; search a Hunted robber's circle; walk the sidewalks. Outside play it only patrols. It can be
    /// shot, run over and downed, and comes back whole at the Station. Near players a <see cref="NavMeshAgent"/> walks
    /// it; beyond <c>farRange</c> of every player it slides along a NavMesh path (TECH §2: far mode). Everyone else sees
    /// its pose sent 10 times a second and smooths between them, as for a pedestrian. One enum state machine with
    /// Enter / Tick / Exit (TECH §6.6). An officer with a cruiser (<see cref="PoliceCruiser"/>) chooses its job the same
    /// way, but does it by car while seated (<see cref="TickInCar"/>): it gets out near the job and walks back to the car
    /// once the job is better done by car (GDD §9.3). Seated it is hidden, and nothing hits it.
    /// </summary>
    public sealed class PoliceUnit : NetworkBehaviour, IDamageable, ICarVictim
    {
        public const ulong NoOne = ulong.MaxValue;

        [SerializeField] Balance balance;
        [SerializeField] NavMeshAgent agent;
        [Tooltip("The root capsule on the AI layer: what cars run into.")]
        [SerializeField] Collider body;
        [Tooltip("The trigger capsule on the Hitbox layer that shots hit.")]
        [SerializeField] Collider hitbox;
        [SerializeField] Transform visual;
        [SerializeField] OutfitView outfitView;
        [Tooltip("Under Visual: shown while the taser is drawn.")]
        [SerializeField] GameObject taserModel;
        [Tooltip("Under Visual: shown while the pistol is drawn.")]
        [SerializeField] GameObject pistolModel;
        [Tooltip("The players' weapons: officers carry the same taser and pistol (GDD §8.1).")]
        [SerializeField] WeaponCatalog catalog;
        [SerializeField] Material tracerMaterial;

        static readonly List<PoliceUnit> s_all = new List<PoliceUnit>();
        static readonly List<Suspect> s_suspects = new List<Suspect>();
        static readonly List<PlayerAvatar> s_suspectAvatars = new List<PlayerAvatar>();
        static readonly List<int> s_ways = new List<int>();
        static readonly HashSet<string> s_missingWeapons = new HashSet<string>();

        /// <summary>Every officer, on every machine.</summary>
        public static IReadOnlyList<PoliceUnit> All => s_all;

        /// <summary>Server: (officer, attacker client id) - a bullet hurt an officer who was up (GDD §4.3: shooting at police).</summary>
        public static event Action<PoliceUnit, ulong> Shot;
        /// <summary>Server: (officer, attacker client id or <see cref="NoOne"/>) - the officer went down.</summary>
        public static event Action<PoliceUnit, ulong> WentDown;
        /// <summary>Server: (officer, driver client id) - a car hurt or knocked over an officer who was up (GDD §4.3: hit-and-run).</summary>
        public static event Action<PoliceUnit, ulong> RunOver;
        /// <summary>Server: (officer, muzzle) - it fired a dart or a shot. Raised before the hit is applied, so pedestrians hear it first (GDD §9.1).</summary>
        public static event Action<PoliceUnit, Vector3> Fired;

        // x, y, z and yaw in degrees.
        readonly NetworkVariable<Vector4> _pose = new NetworkVariable<Vector4>();
        readonly NetworkVariable<byte> _state = new NetworkVariable<byte>();
        readonly NetworkVariable<byte> _weapon = new NetworkVariable<byte>();
        // Goes up each time the server puts the officer somewhere new (back at the Station, moved): clients jump, not slide.
        readonly NetworkVariable<byte> _life = new NetworkVariable<byte>();
        readonly NetworkVariable<byte> _index = new NetworkVariable<byte>();
        readonly NetworkVariable<float> _health = new NetworkVariable<float>(); // police.health, written at spawn
        // Server time until which a car has knocked it over.
        readonly NetworkVariable<double> _knockedUntil = new NetworkVariable<double>(0);
        // In its cruiser: hidden, and in nobody's way.
        readonly NetworkVariable<bool> _inCar = new NetworkVariable<bool>(false);

        // Server: who it is, and the Station point it starts from and comes back to.
        int _startIndex;
        bool _placed;
        Vector3 _home;
        Quaternion _homeRotation = Quaternion.identity;
        float _nextThink, _nextSend, _nextFarCheck, _upAt, _dodgeUntil, _lastCarHit = -10f, _tackleReadyAt;
        // Server: when a weapon, tackle or reaction timer runs out before the next beat: a think of its own then (NextTimer).
        float _wakeAt = float.PositiveInfinity;

        // Server: at a roadblock (GDD §9.3) it stands at its post, facing the road, instead of patrolling.
        bool _posted;
        Vector3 _post, _postLook;

        // Server: patrol and search.
        SidewalkGraph _graph;
        int _from = -1, _to = -1;
        bool _searchRunning;
        Vector3 _searchCentre;

        // Server: since when it has had _sightOf in its own sight (-1: not now), and the force their heat allowed then.
        PlayerAvatar _sightOf;
        PoliceForce _sightForce;
        float _sightSince = -1f;

        // Server: holds under way (for the logs).
        bool _cuffHeld, _recoverHeld;
        string _cuffLabel = "", _bagLabel = "";

        // Server: the taser and the pistol.
        readonly Gun _taser = new Gun { Kind = PoliceWeapon.Taser };
        readonly Gun _pistol = new Gun { Kind = PoliceWeapon.Pistol };

        // Server: what the job wants - go somewhere at a speed, or stand (facing something).
        bool _going, _look, _agentDirty = true;
        // Near: the destination last handed to the agent. A target that creeps (a crawling or walking robber) moves under
        // half a metre per think, so each new request is compared with this, not with the previous request.
        Vector3 _agentFor;
        // Server: its cruiser (GDD §9.3), the spawner that makes it again and its place at the Station.
        PoliceSpawner _spawner;
        int _cruiserSlot = -1;
        PoliceCruiser _cruiser;
        // Server, in the car: since when the robber's car it chases has stood still (-1: moving); how close it has come
        // to where it drives and when it last came closer.
        Vehicle _stillCar;
        float _carStillSince = -1f, _carBestGap = float.PositiveInfinity, _carProgressAt;
        Vector3 _carGoal;

        // Server: the bags it gave up on (out of reach, or no way there) and where each lay then: left alone while they lie
        // there, every one of them, so two such bags in sight cannot keep it going from one to the other.
        readonly Dictionary<LootBag, Vector3> _unreachable = new Dictionary<LootBag, Vector3>();
        static readonly List<LootBag> s_forget = new List<LootBag>();
        Vector3 _destination, _lookAt;
        float _speed, _progressCheckAt, _progressDistance;

        // Server, far mode: the NavMesh path it slides along.
        NavMeshPath _farPath;
        Vector3[] _farCorners;
        int _farCorner;
        Vector3 _farFor;
        bool _farDirty = true, _farFailed;

        // Everyone else.
        Vector4 _fromPose, _toPose;
        float _poseStart, _poseSpan = 0.1f, _lastArrival;
        bool _snap = true, _shownFlat;

        /// <summary>Its job, on every machine.</summary>
        public PoliceState State => (PoliceState)_state.Value;
        /// <summary>The weapon it has drawn, on every machine.</summary>
        public PoliceWeapon Weapon => (PoliceWeapon)_weapon.Value;
        /// <summary>Down (GDD §9.3): lying on the ground until it is back at the Station. It sees nothing.</summary>
        public bool IsDown => State == PoliceState.Down;
        /// <summary>Knocked over by a car (GDD §6.3), on every machine: it stands still, uses no force and cuffs nobody, but still sees.</summary>
        public bool IsKnocked => IsSpawned && ServerNow < _knockedUntil.Value;
        /// <summary>In its cruiser, on every machine (GDD §9.3): hidden, nothing hits it, it sees from the driver's seat.</summary>
        public bool InCar => IsSpawned && _inCar.Value;
        /// <summary>Server: its own cruiser, if it has one (GDD §9.3).</summary>
        public PoliceCruiser Cruiser => _cruiser;
        /// <summary>Its eyes count as a cop's (GDD §4.3, §9.3): spawned and not down.</summary>
        public bool CanSee => IsSpawned && !IsDown;
        /// <summary>May cuff, recover and use force (GDD §9.3): it sees and is on its feet.</summary>
        public bool CanAct => CanSee && !IsKnocked;
        /// <summary>Health, on every machine (GDD §9.3).</summary>
        public float Health => _health.Value;
        /// <summary>Goes up each time the server puts this officer somewhere new: clients snap there.</summary>
        public byte Life => _life.Value;
        /// <summary>Which of the spawner's officers this is (from 0), on every machine.</summary>
        public int Index => _index.Value;
        /// <summary>How logs name it ("Officer 1").</summary>
        public string OfficerName => $"Officer {Index + 1}";
        /// <summary>What this machine draws it in, read back from the renderers (tests and bots).</summary>
        public Look Look => outfitView.Rendered();
        /// <summary>The body's clothes.</summary>
        public OutfitView OutfitView => outfitView;
        /// <summary>Where it sees and shoots from (GDD §4.3): eye height on a standing body.</summary>
        public Vector3 EyePosition => InCar && _cruiser != null ? SeatEye(_cruiser.Vehicle)
            : transform.position + Vector3.up * (balance.onFoot.standHeight * balance.combat.eyeHeightFraction);
        /// <summary>Server: beyond every player's far range, sliding along a NavMesh path.</summary>
        public bool IsFar { get; private set; }
        /// <summary>Server: the robber it is after (pursuing, searching for or cuffing), else null.</summary>
        public PlayerAvatar Target { get; private set; }
        /// <summary>Server: the bag it is going to recover, else null.</summary>
        public LootBag BagTarget { get; private set; }
        /// <summary>Not the server: how many poses have arrived (tests and bots).</summary>
        public int PosesReceived { get; private set; }
        /// <summary>Every machine: how many of its darts and shots this machine has drawn (tests and bots).</summary>
        public int ShotsSeen { get; private set; }
        /// <summary>Server: how fast it really moves (the agent near players, the slide far away); zero standing still or down.</summary>
        public Vector3 Velocity { get; private set; }

        double ServerNow => NetworkManager.ServerTime.Time;

        /// <summary>Server, before spawning: officer <paramref name="index"/> of the spawner, at its Station point.</summary>
        internal void ServerPlace(int index, Vector3 position, Quaternion rotation)
        {
            _startIndex = index;
            _home = position;
            _homeRotation = rotation;
            _placed = true;
            transform.SetPositionAndRotation(position, rotation);
        }

        /// <summary>
        /// Server, tests and dev tools: put this officer here, its jobs dropped, patrolling from the nearest sidewalk
        /// point. Not while it is down.
        /// </summary>
        public void ServerTeleport(Vector3 position, Quaternion rotation)
        {
            if (!IsServer || !IsSpawned || IsDown) return;
            if (InCar) SetInCar(false);
            transform.SetPositionAndRotation(position, rotation);
            if (agent.enabled) agent.Warp(position);
            _dodgeUntil = 0f;
            _agentDirty = true;
            _farDirty = true;
            SetState(PoliceState.Patrol);
            // Near or far at once, so it can see what happens next to it this very frame.
            SetFar(NearestPlayer() > balance.civilians.farRange);
            _nextFarCheck = Time.time + 0.5f;
            _nextThink = 0f;
            _wakeAt = float.PositiveInfinity;
            SendPose(Time.time, true);
            unchecked { _life.Value++; } // clients snap to the new place instead of gliding across the map
        }

        /// <summary>
        /// Server: whole again at its Station point (GDD §9.3): after lying down, and at Prep and Lobby. Full health,
        /// patrolling, weapon away, full magazines, no cooldowns.
        /// </summary>
        public void ServerReset()
        {
            if (!IsServer || !IsSpawned) return;
            bool wasDown = IsDown;
            if (InCar) SetInCar(false);
            _health.Value = balance.police.health;
            _knockedUntil.Value = 0;
            _taser.Refill();
            _pistol.Refill();
            _tackleReadyAt = 0f;
            _lastCarHit = -10f;
            _dodgeUntil = 0f;
            if (agent.enabled) agent.enabled = false;
            transform.SetPositionAndRotation(_home, _homeRotation);
            // Near or far at once (as ServerTeleport), so the forced pose below sets the near send rate when players
            // stand by: else clients would see it frozen at the Station for a far interval, then jump.
            SetFar(NearestPlayer() > balance.civilians.farRange);
            _nextFarCheck = Time.time + 0.5f;
            _farDirty = true;
            _agentDirty = true;
            SetState(PoliceState.Patrol);
            _nextThink = 0f;
            _wakeAt = float.PositiveInfinity;
            unchecked { _life.Value++; }
            // With its cruiser, at the wheel on the Station road (a new car if the old one burned or is gone). At a
            // roadblock it is back at its post instead, its car where it stands.
            if (_spawner != null && !_posted)
            {
                _cruiser = _spawner.ServerCruiserFor(this, _cruiserSlot, _cruiser);
                if (_cruiser != null) Mount();
            }
            SendPose(Time.time, true);
            Debug.Log($"[Police] {OfficerName}: " + (wasDown ? "back on its feet at the Station" : "back at the Station")
                      + (InCar ? ", in its cruiser" : ""));
        }

        // ------------------------------------------------------------ server: the cruiser (GDD §9.3)

        /// <summary>Server, once spawned: this officer drives cruiser <paramref name="slot"/> of <paramref name="spawner"/>, starting at the wheel.</summary>
        internal void ServerGiveCruiser(PoliceSpawner spawner, int slot)
        {
            if (!IsServer || !IsSpawned) return;
            _spawner = spawner;
            _cruiserSlot = slot;
            _cruiser = spawner.ServerCruiserFor(this, slot, null);
            if (_cruiser != null) Mount();
        }

        /// <summary>Server, once spawned: <paramref name="car"/>, already parked and claimed for it, is this officer's cruiser; it stays on foot.</summary>
        internal void ServerTakeCar(PoliceSpawner spawner, PoliceCruiser car)
        {
            if (!IsServer || !IsSpawned) return;
            _spawner = spawner;
            _cruiserSlot = 0;
            _cruiser = car;
        }

        /// <summary>Server: on a roadblock (GDD §9.3). With nothing else to do it stands at <paramref name="post"/> facing <paramref name="look"/>, and leaves its car parked.</summary>
        internal void ServerPost(Vector3 post, Vector3 look)
        {
            if (!IsServer) return;
            _posted = true;
            _post = post;
            _postLook = look;
            _nextThink = 0f;
        }

        /// <summary>Server: the roadblock is lifted: an officer with a cruiser like any other again.</summary>
        internal void ServerUnpost()
        {
            if (!IsServer || !_posted) return;
            _posted = false;
            if (IsSpawned && State == PoliceState.Patrol && !InCar) EnterPatrol();
            _nextThink = 0f;
        }

        /// <summary>Server: standing at a roadblock.</summary>
        public bool Posted => _posted;

        /// <summary>Server: its cruiser left the world (cleared at a match reset). Seated, it is on foot where the car was.</summary>
        internal void ServerCarGone(PoliceCruiser car)
        {
            if (!IsServer || car != _cruiser) return;
            if (InCar && IsSpawned) LeaveCar(false, "its cruiser is gone");
            _cruiser = null;
        }

        /// <summary>Server: a shot hurt its cruiser (GDD §9.3): with the officer in it, that is shooting at police.</summary>
        internal void ServerShotInCar(PoliceCruiser car, ulong attackerClientId)
        {
            if (!IsServer || car != _cruiser || !InCar || IsDown || attackerClientId == NoOne) return;
            Shot?.Invoke(this, attackerClientId);
        }

        /// <summary>Into the driver's seat: hidden, out of everyone's way, its job done by car from the next think.</summary>
        void Mount()
        {
            if (_cruiser == null || InCar) return;
            if (agent.enabled)
            {
                if (agent.isOnNavMesh) agent.ResetPath();
                agent.enabled = false;
            }
            Hold();
            Velocity = Vector3.zero;
            _dodgeUntil = 0f;
            ShowWeapon(PoliceWeapon.None);
            SetInCar(true);
            SitInCar();
            _carStillSince = -1f;
            _carBestGap = float.PositiveInfinity;
            _nextThink = 0f;
            _wakeAt = float.PositiveInfinity;
            SendPose(Time.time, true);
            Debug.Log($"[Police] {OfficerName}: in its cruiser");
        }

        /// <summary>
        /// Out of the car beside the driver's door (the other door when there is no ground there), parking it: an officer
        /// on foot again. <paramref name="park"/>: the car stays put (not when it is gone).
        /// </summary>
        void LeaveCar(bool park, string why)
        {
            var car = _cruiser;
            SetInCar(false);
            if (car != null && car.IsSpawned)
            {
                transform.SetPositionAndRotation(Door(car.Vehicle), Quaternion.Euler(0f, car.transform.eulerAngles.y, 0f));
                if (park) car.ServerOrder(CruiserOrder.Park);
            }
            else if (NavMesh.SamplePosition(transform.position, out var hit, 6f, NavMesh.AllAreas)) transform.position = hit.position;
            SetFar(NearestPlayer() > balance.civilians.farRange); // the agent back on, near players
            _nextFarCheck = Time.time + 0.5f;
            _farDirty = true;
            _agentDirty = true;
            _nextThink = 0f;
            SendPose(Time.time, true);
            Debug.Log($"[Police] {OfficerName}: out of its cruiser ({why})");
        }

        void SetInCar(bool seated)
        {
            if (_inCar.Value != seated) _inCar.Value = seated;
            ApplyBody();
        }

        void SitInCar()
        {
            var car = _cruiser.Vehicle;
            transform.SetPositionAndRotation(car.transform.position, Quaternion.Euler(0f, car.transform.eulerAngles.y, 0f));
        }

        /// <summary>The driver's eyes: left of the middle, high in the cabin.</summary>
        static Vector3 SeatEye(Vehicle car)
        {
            Vector3 size = car.Def.size;
            return car.Centre - car.transform.right * (size.x * 0.25f) + car.transform.up * (size.y * 0.3f);
        }

        /// <summary>A spot on walkable ground beside the driver's door, or the passenger's, or the nearest to the car.</summary>
        static Vector3 Door(Vehicle car)
        {
            float side = car.Def.size.x * 0.5f + 0.7f;
            Vector3 middle = car.transform.position;
            Vector3 right = car.transform.right;
            foreach (float s in new[] { -1f, 1f })
                if (NavMesh.SamplePosition(middle + right * (side * s), out var hit, 1f, NavMesh.AllAreas)) return hit.position;
            if (NavMesh.SamplePosition(middle, out var near, 6f, NavMesh.AllAreas)) return near.position;
            return middle - right * side;
        }

        /// <summary>
        /// GDD §9.3, every think in the car: its job done by car. Patrol: the lanes. A robber in a car: follow at heat 1,
        /// ram from heat 2, and get out once that car has stood still within <c>dismountRange</c>. Anything else (a robber
        /// on foot, a cuff, a bag, a search): drive there and get out within <c>dismountRange</c>, or once the car gets no
        /// closer near it. A burning car puts it out on foot.
        /// </summary>
        void TickInCar(float now)
        {
            var car = _cruiser;
            ShowWeapon(PoliceWeapon.None);
            if (car == null || !car.IsSpawned) { SetInCar(false); return; }
            if (car.Wrecked) { LeaveCar(false, "its cruiser is burning"); return; }
            var p = balance.police;
            var robber = Target;
            var force = PoliceForce.Watch;
            Vehicle theirs = null;
            if (robber != null && (State == PoliceState.Pursue || State == PoliceState.Cuff))
            {
                force = PoliceMath.ForceFor(HeatSystem.LevelOf(robber), p.taserFromHeat, p.gunsFromHeat);
                UpdateReaction(robber, HeatSystem.LineOfSight(EyePosition, robber, balance.heat.spotRange), force, now);
                if (NoForceOn(robber) || CuffedByOther(robber)) force = PoliceForce.Watch;
                if (State == PoliceState.Pursue) theirs = robber.CurrentVehicle;
            }

            Vector3 goal;
            bool siren;
            switch (State)
            {
                case PoliceState.Pursue when robber != null:
                    goal = theirs != null ? theirs.transform.position : robber.transform.position;
                    siren = force != PoliceForce.Watch;
                    break;
                case PoliceState.Cuff when robber != null:
                    goal = robber.transform.position;
                    siren = force != PoliceForce.Watch;
                    break;
                case PoliceState.Recover when BagTarget != null:
                    goal = BagTarget.transform.position;
                    siren = false;
                    break;
                case PoliceState.Search when robber != null && robber.Heat != null:
                    goal = robber.Heat.LastKnown;
                    siren = false;
                    break;
                default:
                    car.ServerOrder(CruiserOrder.Patrol);
                    _carBestGap = float.PositiveInfinity;
                    return;
            }

            // At heat 1 it only follows: a car that stops is followed still, from the car.
            bool stoodStill = force != PoliceForce.Watch && StoodStill(car, theirs, now);
            if (!PoliceMath.GetsOutFor(State, theirs != null, stoodStill))
            {
                if (force == PoliceForce.Watch) car.ServerOrder(CruiserOrder.Follow, quarry: theirs, distance: p.carFollowDistance);
                else car.ServerOrder(CruiserOrder.Ram, quarry: theirs, emergency: true);
                _carBestGap = float.PositiveInfinity;
                return;
            }

            float gap = PoliceMath.Flat(car.transform.position, goal);
            if ((goal - _carGoal).sqrMagnitude > 100f) _carBestGap = float.PositiveInfinity; // somewhere else now
            _carGoal = goal;
            if (gap < _carBestGap - 1f)
            {
                _carBestGap = gap;
                _carProgressAt = now;
            }
            // Near it and no closer for a while (in the way of something, or no road there): the rest on foot.
            bool noCloser = now - _carProgressAt > 4f && gap <= p.remountRange;
            if (gap <= p.dismountRange || noCloser)
            {
                car.ServerOrder(CruiserOrder.Park, emergency: siren);
                if (car.Stopped) LeaveCar(true, theirs != null ? "the car stopped" : "near enough");
                return;
            }
            car.ServerOrder(CruiserOrder.Head, goal, stopShort: p.dismountRange * 0.5f, emergency: siren);
        }

        /// <summary>The robber's car it chases has stood still for <c>stoppedCarSeconds</c> within <c>dismountRange</c> of the cruiser.</summary>
        bool StoodStill(PoliceCruiser car, Vehicle theirs, float now)
        {
            if (theirs != _stillCar)
            {
                _stillCar = theirs;
                _carStillSince = -1f;
            }
            if (theirs == null) return false;
            bool near = PoliceMath.Flat(car.transform.position, theirs.transform.position) <= balance.police.dismountRange;
            if (!near || theirs.Motor.GroundVelocity.magnitude >= 1f) _carStillSince = -1f;
            else if (_carStillSince < 0f) _carStillSince = now;
            return _carStillSince >= 0f && now - _carStillSince >= balance.police.stoppedCarSeconds;
        }

        /// <summary>
        /// GDD §9.3, every think on foot with a cruiser that can drive: back to it once the job is better done by car
        /// (<see cref="PoliceMath.BackToCar"/>). It goes to the driver's door, and gets in beside it.
        /// </summary>
        void MaybeBackToCar(float now)
        {
            var car = _cruiser;
            if (car == null || !car.IsSpawned || car.Wrecked || IsKnocked || IsDown) return;
            if (_posted && State == PoliceState.Patrol) return; // a roadblock officer with nothing to do stays at its post
            var p = balance.police;
            var robber = Target;
            Vector3 me = transform.position;
            float distance = 0f;
            bool drivingOff = false;
            switch (State)
            {
                case PoliceState.Pursue:
                    if (robber == null) return;
                    distance = PoliceMath.Flat(me, robber.transform.position);
                    var theirs = robber.CurrentVehicle;
                    drivingOff = theirs != null && theirs.Motor.GroundVelocity.magnitude > p.runSpeed;
                    break;
                case PoliceState.Search:
                    if (robber == null || robber.Heat == null) return;
                    distance = Mathf.Max(0f, PoliceMath.Flat(me, robber.Heat.LastKnown) - robber.Heat.SearchRadius);
                    break;
            }
            if (!PoliceMath.BackToCar(State, distance, drivingOff, p.remountRange)) return;
            float toCar = car.Vehicle.DistanceFrom(me + Vector3.up * 0.8f);
            // Beside it; or as near as the way goes, or no way at all (nobody near enough to see it get in).
            if (toCar <= 2f || (toCar <= 5f && Stuck(now)) || FarFailed)
            {
                Mount();
                return;
            }
            Go(Door(car.Vehicle), State == PoliceState.Patrol ? balance.onFoot.walkSpeed : p.runSpeed);
        }

        /// <summary>Server, tests and dev tools: the taser is not ready for <paramref name="seconds"/>.</summary>
        public void ServerDelayTaser(float seconds)
        {
            if (!IsServer) return;
            _taser.ReadyAt = Mathf.Max(_taser.ReadyAt, Time.time + seconds);
        }

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            agent.enabled = false;
            outfitView.Show(Look.Plain(TeamColors.Cops)); // plain police blue to everyone (GDD §9.3)
            _state.OnValueChanged += OnStateChanged;
            _weapon.OnValueChanged += OnWeaponChanged;
            _knockedUntil.OnValueChanged += OnKnockedChanged;
            _inCar.OnValueChanged += OnInCarChanged;

            if (IsServer)
            {
                // Written here, not before the spawn: a value set now reaches clients with the spawn.
                _index.Value = (byte)Mathf.Clamp(_startIndex, 0, byte.MaxValue);
                _health.Value = balance.police.health;
                if (!_placed)
                {
                    _home = transform.position;
                    _homeRotation = transform.rotation;
                }
                _graph = SidewalkGraph.Instance;
                ResolveWeapons();
                IsFar = true; // the first tick decides
                _nextFarCheck = 0f;
                Enter(PoliceState.Patrol); // the job it starts in
                ApplyBody();
                ApplyWeapon();
                SendPose(Time.time, true);
                Debug.Log($"[Police] {OfficerName}: on patrol from the Station");
                return;
            }

            _pose.OnValueChanged += OnPose;
            _life.OnValueChanged += OnLife;
            // NGO raises no OnValueChanged for the values that come with the spawn.
            ApplyBody();
            ApplyWeapon();
            _fromPose = _toPose = PoseNow();
            if (_pose.Value != Vector4.zero)
            {
                Place(_pose.Value);
                _snap = false;
                _lastArrival = Time.time;
            }
        }

        public override void OnNetworkDespawn()
        {
            s_all.Remove(this);
            _state.OnValueChanged -= OnStateChanged;
            _weapon.OnValueChanged -= OnWeaponChanged;
            _knockedUntil.OnValueChanged -= OnKnockedChanged;
            _inCar.OnValueChanged -= OnInCarChanged;
            _pose.OnValueChanged -= OnPose;
            _life.OnValueChanged -= OnLife;
            if (!IsServer || NetworkManager == null || NetworkManager.ShutdownInProgress) return;
            // Let go of anything it holds (the holders also notice a destroyed officer).
            var robber = Target;
            if (robber != null && robber.IsSpawned) robber.Health.ServerCuffByOfficer(this, false);
            var bag = BagTarget;
            if (bag != null && bag.IsSpawned)
            {
                var recovery = RecoveryOf(bag);
                if (recovery != null) recovery.ServerRecoverByOfficer(this, false);
            }
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer) ServerTick();
            else Follow();
            if ((IsDown || IsKnocked) != _shownFlat) ApplyBody(); // a knock-over ends on the clock, not by a change
        }

        // ------------------------------------------------------------ server: think

        void ServerTick()
        {
            float now = Time.time;
            if (IsDown)
            {
                Tick(now);
                SendPose(now, false);
                return;
            }
            if (InCar)
            {
                // Seated: it goes where the car goes, and thinks as ever.
                if (_cruiser != null && _cruiser.IsSpawned) SitInCar();
                if (now >= _nextThink)
                {
                    _nextThink = now + Mathf.Max(0.02f, balance.police.thinkSeconds);
                    Think(now);
                }
                SendPose(now, false);
                return;
            }
            if (now >= _nextFarCheck)
            {
                _nextFarCheck = now + 0.5f;
                SetFar(NearestPlayer() > balance.civilians.farRange);
            }
            if (!IsFar && !IsKnocked && now >= _dodgeUntil) SenseCars(now);
            if (now >= _nextThink || now >= _wakeAt)
            {
                // On the beat, not from this frame, so frame overshoot does not add up. A weapon, tackle or reaction timer
                // that runs out before the next beat gets a think of its own, so GDD §9.3's 0.7 s and 0.5 s are met.
                if (now >= _nextThink)
                {
                    float beat = Mathf.Max(0.02f, balance.police.thinkSeconds);
                    _nextThink = _nextThink + beat > now ? _nextThink + beat : now + beat;
                }
                Think(now);
                float timer = NextTimer(now);
                _wakeAt = timer < _nextThink ? timer : float.PositiveInfinity;
            }
            Move(now);
            SendPose(now, false);
        }

        /// <summary>
        /// The end of the earliest timer still running after <paramref name="now"/> that the officer acts on: the taser or
        /// the pistol ready again, the tackle back, the reaction time up (only when it may use force). Worked out after
        /// every think, so timers that overlap (a dart's 3 s and a tackle's 5 s) each get their think.
        /// </summary>
        float NextTimer(float now)
        {
            float at = float.PositiveInfinity;
            if (_taser.ReadyAt > now) at = Mathf.Min(at, _taser.ReadyAt);
            if (_pistol.ReadyAt > now) at = Mathf.Min(at, _pistol.ReadyAt);
            if (_tackleReadyAt > now) at = Mathf.Min(at, _tackleReadyAt);
            if (_sightSince >= 0f && _sightForce != PoliceForce.Watch)
            {
                // A hair after, so PoliceMath.Reacted (now - since >= reaction) is sure to say yes in float arithmetic.
                float reacted = _sightSince + balance.police.reactionSeconds + 1e-3f;
                if (reacted > now) at = Mathf.Min(at, reacted);
            }
            return at;
        }

        float NearestPlayer()
        {
            float nearest = float.PositiveInfinity;
            Vector3 me = transform.position;
            foreach (var p in PlayerAvatar.All)
                if (p != null) nearest = Mathf.Min(nearest, PoliceMath.Flat(p.transform.position, me));
            return nearest;
        }

        /// <summary>Look around and decide (GDD §9.3). Knocked over, it keeps its job and does nothing else.</summary>
        void Think(float now)
        {
            Validate();
            if (IsKnocked)
            {
                ShowWeapon(PoliceWeapon.None);
                return;
            }
            Choose();
            if (InCar)
            {
                TickInCar(now);
                return;
            }
            Tick(now);
            MaybeBackToCar(now);
        }

        /// <summary>
        /// Drop a target robber who is gone, busted or no longer a robber, and a target bag that is gone, no longer
        /// loose, or being recovered by someone else.
        /// </summary>
        void Validate()
        {
            var robber = Target;
            if (!ReferenceEquals(robber, null)
                && (robber == null || !robber.IsSpawned || robber.Health.IsBusted || robber.Match.Team != Team.Robbers))
            {
                if (_cuffHeld && robber != null && robber.Health.IsBusted) Debug.Log($"[Police] {OfficerName}: cuffed {_cuffLabel}: busted");
                else if (robber != null && robber.IsSpawned) robber.Health.ServerCuffByOfficer(this, false);
                _cuffHeld = false;
                Target = null;
            }

            var bag = BagTarget;
            if (ReferenceEquals(bag, null)) return;
            bool gone = bag == null || !bag.IsSpawned;
            var recovery = gone ? null : RecoveryOf(bag);
            if (!gone && bag.IsLoose && recovery != null && (!recovery.Held || recovery.Officer == this)) return;
            if (_recoverHeld) Debug.Log($"[Police] {OfficerName}: " + (gone ? $"recovered {_bagLabel}" : $"stopped recovering {_bagLabel}"));
            if (recovery != null) recovery.ServerRecoverByOfficer(this, false);
            _recoverHeld = false;
            BagTarget = null;
        }

        /// <summary>
        /// GDD §9.3, the jobs in order: a cuff or recovery under way finishes first; then cuff a robber who is down or
        /// knocked over; pursue a Spotted suspect; recover a bag in sight; search a Hunted suspect's circle; patrol.
        /// Outside play, only patrol.
        /// </summary>
        void Choose()
        {
            if (!MatchManager.PlayingNow) { Begin(PoliceState.Patrol, null, null); return; }
            if (State == PoliceState.Cuff && HoldsCuffs()) return;
            if (State == PoliceState.Recover && Recovering()) return;

            var cuff = FindCuff();
            if (cuff != null) { Begin(PoliceState.Cuff, cuff, null); return; }

            var suspect = FindSuspect(out bool live);
            if (suspect != null && live) { Begin(PoliceState.Pursue, suspect, null); return; }

            var bag = FindBag();
            if (bag != null) { Begin(PoliceState.Recover, null, bag); return; }

            if (suspect != null) { Begin(PoliceState.Search, suspect, null); return; }
            Begin(PoliceState.Patrol, null, null);
        }

        /// <summary>Take this job, unless it is the one it has.</summary>
        void Begin(PoliceState state, PlayerAvatar target, LootBag bag)
        {
            if (state == State && target == Target && bag == BagTarget) return;
            SetState(state, target, bag);
        }

        /// <summary>Every change of job goes through here (TECH §6.6): Exit the old one, then Enter the new one.</summary>
        void SetState(PoliceState next, PlayerAvatar target = null, LootBag bag = null)
        {
            var previous = State;
            Exit(previous);
            Target = target;
            BagTarget = bag;
            if (_state.Value != (byte)next) _state.Value = (byte)next;
            Enter(next);
            string about = target != null ? $" ({target.PlayerName.Value}, heat {HeatSystem.LevelOf(target)})"
                : bag != null ? $" ({_bagLabel})" : "";
            Debug.Log($"[Police] {OfficerName}: {previous} -> {next}{about}");
        }

        void Enter(PoliceState state)
        {
            // The reaction clock (GDD §9.3) runs on when a job about the same robber follows another (pursue, cuff, pursue):
            // both keep it up to date, so a robber seen all along is not given a fresh 0.5 s. Any other job starts it again.
            if ((state != PoliceState.Pursue && state != PoliceState.Cuff) || Target != _sightOf)
            {
                _sightOf = null;
                _sightSince = -1f;
            }
            switch (state)
            {
                case PoliceState.Patrol:
                    EnterPatrol();
                    break;
                case PoliceState.Search:
                    _searchCentre = Target != null && Target.Heat != null ? Target.Heat.LastKnown : transform.position;
                    _searchRunning = true;
                    Go(_searchCentre, balance.police.runSpeed);
                    break;
                case PoliceState.Cuff:
                    _cuffHeld = false;
                    _cuffLabel = Target != null ? Target.PlayerName.Value.ToString() : "";
                    break;
                case PoliceState.Recover:
                    _recoverHeld = false;
                    _bagLabel = BagTarget != null ? $"the {BagTarget.Category} ${BagTarget.Value:N0} bag" : "a bag";
                    break;
                case PoliceState.Down:
                    // Drops what it was doing and lies where it fell (GDD §9.3).
                    _upAt = Time.time + balance.match.copDownedSeconds;
                    if (agent.enabled)
                    {
                        if (agent.isOnNavMesh) agent.ResetPath();
                        agent.enabled = false;
                    }
                    _going = false;
                    _look = false;
                    _dodgeUntil = 0f;
                    Velocity = Vector3.zero;
                    ShowWeapon(PoliceWeapon.None);
                    break;
            }
        }

        void Exit(PoliceState state)
        {
            switch (state)
            {
                case PoliceState.Cuff:
                {
                    var robber = Target;
                    if (robber != null && robber.IsSpawned) robber.Health.ServerCuffByOfficer(this, false);
                    if (_cuffHeld && robber != null && !robber.Health.IsBusted) Debug.Log($"[Police] {OfficerName}: stopped cuffing {_cuffLabel}");
                    _cuffHeld = false;
                    ShowWeapon(PoliceWeapon.None);
                    break;
                }
                case PoliceState.Recover:
                {
                    var bag = BagTarget;
                    if (bag != null && bag.IsSpawned)
                    {
                        var recovery = RecoveryOf(bag);
                        if (recovery != null) recovery.ServerRecoverByOfficer(this, false);
                    }
                    if (_recoverHeld) Debug.Log($"[Police] {OfficerName}: stopped recovering {_bagLabel}");
                    _recoverHeld = false;
                    break;
                }
                case PoliceState.Pursue:
                    ShowWeapon(PoliceWeapon.None);
                    break;
            }
        }

        /// <summary>The job's work: every think, and every frame while down.</summary>
        void Tick(float now)
        {
            switch (State)
            {
                case PoliceState.Patrol: TickPatrol(now); break;
                case PoliceState.Search: TickSearch(now); break;
                case PoliceState.Pursue: TickPursue(now); break;
                case PoliceState.Cuff: TickCuff(now); break;
                case PoliceState.Recover: TickRecover(now); break;
                case PoliceState.Down:
                    if (now >= _upAt) ServerReset();
                    break;
            }
        }

        // ------------------------------------------------------------ server: choosing

        bool HoldsCuffs()
        {
            var robber = Target;
            // A robber who crawls into the robbers' base is let go (GDD §9.3: no cuffs there).
            return robber != null && robber.IsSpawned && robber.Health.CuffingOfficer == this && !InRobberBase(robber.transform.position);
        }

        bool Recovering()
        {
            var bag = BagTarget;
            var recovery = bag != null && bag.IsSpawned ? RecoveryOf(bag) : null;
            return recovery != null && recovery.Held && recovery.Officer == this;
        }

        /// <summary>
        /// GDD §4.5, §9.3: the nearest robber to cuff - one with heat, on foot, down or knocked over (tased, tackled), not
        /// busted, nobody else cuffing them and not in the robbers' base, whom this officer sees, or the one it is already
        /// going to and nearly at.
        /// </summary>
        PlayerAvatar FindCuff()
        {
            PlayerAvatar best = null;
            float bestDistance = float.MaxValue;
            float near = balance.match.cuffRange + balance.network.interactRangeSlack;
            Vector3 me = transform.position, eye = EyePosition;
            foreach (var robber in PlayerAvatar.All)
            {
                if (!Cuffable(robber)) continue;
                float d = PoliceMath.Flat(me, robber.transform.position);
                if (d >= bestDistance) continue;
                bool going = State == PoliceState.Cuff && robber == Target && d <= near;
                if (!going && !HeatSystem.LineOfSight(eye, robber, balance.heat.spotRange)) continue;
                best = robber;
                bestDistance = d;
            }
            return best;
        }

        bool Cuffable(PlayerAvatar robber)
        {
            if (robber == null || !robber.IsSpawned || robber.Match.Team != Team.Robbers || robber.CurrentVehicle != null) return false;
            var h = robber.Health;
            if (HeatSystem.LevelOf(robber) <= 0 || h.IsBusted || (!h.IsDowned && !h.IsStunned)) return false;
            if (InRobberBase(robber.transform.position)) return false; // GDD §9.3: no cuffs at the robbers' spawn either
            return !h.BeingCuffed || h.CuffingOfficer == this; // one holder at a time
        }

        /// <summary>
        /// GDD §9.3: the suspect to go after (<see cref="PoliceMath.PickSuspect"/>) from every robber with heat who is not
        /// busted and is Spotted, in this officer's sight, or Hunted with a search circle. <paramref name="live"/>: someone
        /// sees them, so it is a pursuit; otherwise a search.
        /// </summary>
        PlayerAvatar FindSuspect(out bool live)
        {
            var p = balance.police;
            s_suspects.Clear();
            s_suspectAvatars.Clear();
            Vector3 eye = EyePosition;
            foreach (var robber in PlayerAvatar.All)
            {
                if (robber == null || !robber.IsSpawned || robber.Match.Team != Team.Robbers || robber.Heat == null) continue;
                var heat = robber.Heat;
                if (heat.Level <= 0 || robber.Health.IsBusted) continue;
                bool ownSight = HeatSystem.LineOfSight(eye, robber, balance.heat.spotRange);
                bool spotted = heat.Spotted;
                if (!spotted && !ownSight && heat.SearchRadius <= 0.5f) continue;
                // The response table (GDD §9.3): with enough units after this robber already, an officer who does not
                // see them itself and is not one of those leaves them alone.
                if (PoliceDispatcher.Active && !ownSight && robber != Target
                    && DispatchMath.EnoughAfter(OthersAfter(robber), heat.Level, p.unitsByHeat)) continue;
                Vector3 at = spotted || ownSight ? robber.transform.position : heat.LastKnown;
                s_suspects.Add(new Suspect(heat.Level, spotted, ownSight, ClaimedByOther(robber), robber == Target, at));
                s_suspectAvatars.Add(robber);
            }
            int pick = PoliceMath.PickSuspect(s_suspects, transform.position, p.taserFromHeat, p.gunsFromHeat);
            live = pick >= 0 && (s_suspects[pick].spotted || s_suspects[pick].ownSight);
            return pick >= 0 ? s_suspectAvatars[pick] : null;
        }

        /// <summary>How many other officers that are up have this robber as their target.</summary>
        int OthersAfter(PlayerAvatar robber)
        {
            int n = 0;
            foreach (var officer in s_all)
                if (officer != null && officer != this && officer.CanSee && officer.Target == robber) n++;
            return n;
        }

        /// <summary>Another officer that is up already has this robber as its target.</summary>
        bool ClaimedByOther(PlayerAvatar robber)
        {
            foreach (var officer in s_all)
                if (officer != null && officer != this && officer.CanSee && officer.Target == robber) return true;
            return false;
        }

        /// <summary>
        /// GDD §9.3: the nearest loose bag it sees within <c>bagSightRange</c> that nobody else is recovering (never a
        /// practice bag at home). The one it is already going for stays its bag while in range, seen or not.
        /// </summary>
        LootBag FindBag()
        {
            var p = balance.police;
            Vector3 eye = EyePosition;
            LootBag best = null;
            float bestDistance = float.MaxValue;
            ForgetMovedBags();
            foreach (var bag in LootBag.All)
            {
                if (bag == null || !bag.IsSpawned || !bag.IsLoose || bag.IsPracticeAtHome) continue;
                var recovery = RecoveryOf(bag);
                if (recovery == null || (recovery.Held && recovery.Officer != this)) continue;
                Vector3 at = bag.transform.position;
                float d = Vector3.Distance(eye, at);
                if (d > p.bagSightRange || d >= bestDistance) continue;
                if (_unreachable.TryGetValue(bag, out var gaveUpAt) && (at - gaveUpAt).sqrMagnitude <= 0.25f) continue;
                if (bag != BagTarget && !HeatSystem.ClearView(eye, at + Vector3.up * 0.3f, p.bagSightRange)) continue;
                if (!Reachable(at)) continue;
                best = bag;
                bestDistance = d;
            }
            return best;
        }

        static BagRecovery RecoveryOf(LootBag bag) => bag.GetComponent<BagRecovery>();

        /// <summary>A bag it gave up on that is gone, or no longer lies where it was given up (picked up, thrown), is worth
        /// a look again.</summary>
        void ForgetMovedBags()
        {
            if (_unreachable.Count == 0) return;
            s_forget.Clear();
            foreach (var pair in _unreachable)
                if (pair.Key == null || !pair.Key.IsSpawned || (pair.Key.transform.position - pair.Value).sqrMagnitude > 0.25f)
                    s_forget.Add(pair.Key);
            foreach (var bag in s_forget) _unreachable.Remove(bag);
            s_forget.Clear();
        }

        /// <summary>
        /// Whether a cop standing on the walkable ground nearest to <paramref name="at"/> would have it within reach (as
        /// BagRecovery measures it), with room for the agent stopping short of that spot by its stopping distance: a bag on
        /// a car roof or a booth is not worth running to.
        /// </summary>
        bool Reachable(Vector3 at) =>
            NavMesh.SamplePosition(at, out var hit, 4f, NavMesh.AllAreas)
            && Vector3.Distance(hit.position + Vector3.up * 0.6f, at) + agent.stoppingDistance <= balance.loot.pickupRange;

        // ------------------------------------------------------------ server: jobs

        void EnterPatrol()
        {
            if (_graph == null) _graph = SidewalkGraph.Instance;
            _from = -1;
            if (_posted) { _to = -1; Go(_post, balance.police.runSpeed); return; }
            _to = _graph != null && _graph.Count > 0 ? NearestPatrolNode(transform.position) : -1;
            if (_to < 0) { Hold(); return; }
            Go(TargetFor(_to, -1), balance.onFoot.walkSpeed);
        }

        /// <summary>GDD §9.3: walk the sidewalks like a pedestrian, weapon away.</summary>
        void TickPatrol(float now)
        {
            ShowWeapon(PoliceWeapon.None);
            if (_posted)
            {
                // GDD §9.3, a roadblock: back to the post, then stand facing the road.
                if (PoliceMath.Flat(transform.position, _post) <= 1f) Hold(_postLook);
                else Go(_post, balance.police.runSpeed);
                return;
            }
            if (_graph == null || _to < 0) { EnterPatrol(); return; } // no sidewalks yet: look again next think
            if (Arrived(0.8f) || Stuck(now) || FarFailed) NextNode();
        }

        void NextNode()
        {
            int next = NextPatrolNode();
            if (next < 0) return;
            _from = _to;
            _to = next;
            Go(TargetFor(_to, _from), balance.onFoot.walkSpeed);
        }

        /// <summary>
        /// The next sidewalk point as a pedestrian picks it (<see cref="PedestrianMath.NextNode"/>), but never one at the
        /// robbers' base (GDD §8.3): the other ways on, or back the way it came when there is no other.
        /// </summary>
        int NextPatrolNode()
        {
            var all = _graph.Neighbours(_to);
            s_ways.Clear();
            foreach (int n in all)
                if (!InRobberBase(_graph.Point(n))) s_ways.Add(n);
            IReadOnlyList<int> ways = s_ways.Count > 0 ? s_ways : all;
            return PedestrianMath.NextNode(ways, _from, UnityEngine.Random.value);
        }

        /// <summary>The nearest sidewalk point away from the robbers' base, or the nearest of all if every one is at it.</summary>
        int NearestPatrolNode(Vector3 position)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _graph.Count; i++)
            {
                Vector3 point = _graph.Point(i);
                if (InRobberBase(point)) continue;
                float d = PoliceMath.Flat(point, position);
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            return best >= 0 ? best : _graph.Nearest(position);
        }

        /// <summary>The sidewalk point, nudged a little to one side so not everyone walks the same line.</summary>
        Vector3 TargetFor(int node, int from)
        {
            Vector3 point = _graph.Point(node);
            if (from < 0) return point;
            Vector3 along = point - _graph.Point(from);
            along.y = 0f;
            if (along.sqrMagnitude < 0.01f) return point;
            along.Normalize();
            return point + new Vector3(along.z, 0f, -along.x) * UnityEngine.Random.Range(-0.8f, 0.8f);
        }

        /// <summary>
        /// GDD §4.3, §9.3: a Hunted robber's circle on the cops' map. Run to its middle (the last known position), then
        /// walk from one random spot inside it to the next until the robber is seen or the circle is gone.
        /// </summary>
        void TickSearch(float now)
        {
            ShowWeapon(PoliceWeapon.None);
            var robber = Target;
            if (robber == null || robber.Heat == null) { Hold(); return; }
            var heat = robber.Heat;
            if (PoliceMath.Flat(heat.LastKnown, _searchCentre) > 1f)
            {
                // A new report moved the circle: run to its middle first.
                _searchCentre = heat.LastKnown;
                _searchRunning = true;
            }
            if (_searchRunning)
            {
                Go(_searchCentre, balance.police.runSpeed);
                if (!Arrived(1.5f) && !Stuck(now) && !FarFailed) return;
                _searchRunning = false;
            }
            else if (!Arrived(1f) && !Stuck(now) && !FarFailed) return;
            NextSearchSpot(heat);
        }

        void NextSearchSpot(PlayerHeat heat)
        {
            Vector3 centre = heat.LastKnown;
            float radius = heat.SearchRadius;
            Vector3 spot = centre;
            for (int i = 0; i < 6; i++)
            {
                Vector3 point = PoliceMath.SearchPoint(centre, radius, UnityEngine.Random.value, UnityEngine.Random.value);
                if (!NavMesh.SamplePosition(point, out var hit, 4f, NavMesh.AllAreas)) continue;
                spot = hit.position;
                break;
            }
            Go(spot, balance.onFoot.walkSpeed);
        }

        /// <summary>
        /// GDD §9.3: after a robber someone sees, with the force their heat allows. Watching, it keeps
        /// <c>followDistance</c> behind them, weapon away; with the taser it runs at them; with guns it closes to
        /// <c>holdRange</c> and stops there to shoot. No force at all outside play, while knocked over, at the robbers'
        /// base (GDD §8.3), or on a robber someone else is cuffing.
        /// </summary>
        void TickPursue(float now)
        {
            var robber = Target;
            if (robber == null) { Hold(); ShowWeapon(PoliceWeapon.None); return; }
            var p = balance.police;
            var force = PoliceMath.ForceFor(HeatSystem.LevelOf(robber), p.taserFromHeat, p.gunsFromHeat);
            bool sees = HeatSystem.LineOfSight(EyePosition, robber, balance.heat.spotRange);
            UpdateReaction(robber, sees, force, now);
            if (NoForceOn(robber) || CuffedByOther(robber)) force = PoliceForce.Watch;

            var car = robber.CurrentVehicle;
            if (car != null) { PursueCar(car, force, sees, now); return; }

            Vector3 at = robber.transform.position;
            switch (force)
            {
                case PoliceForce.Watch:
                    ShowWeapon(PoliceWeapon.None);
                    KeepBehind(at);
                    break;
                case PoliceForce.Taser:
                    ShowWeapon(sees ? Drawn(PoliceWeapon.Taser) : PoliceWeapon.None);
                    Go(at, p.runSpeed);
                    if (sees) Engage(robber, force, now);
                    break;
                default:
                    ShowWeapon(sees ? Drawn(PoliceWeapon.Pistol) : PoliceWeapon.None);
                    if (sees && PoliceMath.Flat(transform.position, at) <= p.holdRange) Hold(at);
                    else Go(at, p.runSpeed);
                    if (sees) Engage(robber, force, now);
                    break;
            }
        }

        /// <summary>
        /// GDD §9.3: a robber in a car cannot be darted or tackled. The officer keeps behind a car it can keep up with and
        /// stands where it is while the car is faster; with guns it shoots the car itself.
        /// </summary>
        void PursueCar(Vehicle car, PoliceForce force, bool sees, float now)
        {
            var p = balance.police;
            bool seesCar = force == PoliceForce.Guns && HeatSystem.CanSeeCar(EyePosition, car, balance.heat.spotRange);
            ShowWeapon(force == PoliceForce.Guns && (sees || seesCar) ? Drawn(PoliceWeapon.Pistol)
                : force == PoliceForce.Taser && sees ? Drawn(PoliceWeapon.Taser) : PoliceWeapon.None);
            Vector3 at = car.transform.position;
            if (car.Motor.GroundVelocity.magnitude > p.runSpeed) Hold(at);
            else KeepBehind(at);
            if (force == PoliceForce.Guns && PoliceMath.Reacted(now, _sightSince, p.reactionSeconds)) TryShootCar(car, now);
        }

        /// <summary>Keep <c>followDistance</c> behind <paramref name="at"/>: walk, and run once it is <c>followSlack</c> farther.</summary>
        void KeepBehind(Vector3 at)
        {
            var p = balance.police;
            Vector3 me = transform.position;
            float gap = PoliceMath.Flat(me, at);
            if (gap <= p.followDistance) { Hold(at); return; }
            Go(PoliceMath.FollowPoint(me, at, p.followDistance), gap > p.followDistance + p.followSlack ? p.runSpeed : balance.onFoot.walkSpeed);
        }

        /// <summary>
        /// GDD §4.5, §9.3: cuff a robber who is down or knocked over. Run to them, put the cuffs on from close by (the hold
        /// is <see cref="PlayerHealth"/>'s, by the players' rule) and stay beside them while it runs (a downed robber can
        /// crawl). Tackle them again if they would get up first; stop anyone reviving them whose heat allows force, and
        /// otherwise wait beside them.
        /// </summary>
        void TickCuff(float now)
        {
            var robber = Target;
            if (robber == null) { Hold(); ShowWeapon(PoliceWeapon.None); return; }
            var h = robber.Health;
            Vector3 at = robber.transform.position;
            float gap = PoliceMath.Flat(transform.position, at);
            if (gap > 1f) Go(at, balance.police.runSpeed);
            else Hold(at);

            bool mine = h.CuffingOfficer == this;
            if (_cuffHeld && !mine)
            {
                _cuffHeld = false;
                Debug.Log($"[Police] {OfficerName}: stopped cuffing {_cuffLabel}");
            }

            var reviver = h.BeingRevived ? h.Holder : null;
            if (reviver != null) { StopRevive(reviver, now); return; }
            ShowWeapon(PoliceWeapon.None);
            var p = balance.police;
            UpdateReaction(robber, HeatSystem.LineOfSight(EyePosition, robber, balance.heat.spotRange),
                PoliceMath.ForceFor(HeatSystem.LevelOf(robber), p.taserFromHeat, p.gunsFromHeat), now);

            if (h.IsStunned && !h.IsDowned) KeepDown(robber, mine, gap, now);
            if (!mine && gap > balance.match.cuffRange - 1f) return;
            if (h.ServerCuffByOfficer(this, true) && !_cuffHeld)
            {
                _cuffHeld = true;
                Debug.Log($"[Police] {OfficerName}: cuffing {_cuffLabel}");
            }
        }

        /// <summary>
        /// GDD §9.3: a knocked-over robber whose stun would end before the cuffs are on is tackled again (the later end
        /// counts) when in reach and in sight - with heat that allows a tackle, and not at the robbers' base.
        /// </summary>
        void KeepDown(PlayerAvatar robber, bool mine, float gap, float now)
        {
            var p = balance.police;
            var h = robber.Health;
            if (PoliceMath.ForceFor(HeatSystem.LevelOf(robber), p.taserFromHeat, p.gunsFromHeat) == PoliceForce.Watch) return;
            if (now < _tackleReadyAt || gap > p.tackleRange || NoForceOn(robber)) return;
            float cuffLeft = (1f - (mine ? h.HoldProgress : 0f)) * balance.match.cuffSeconds;
            if (h.StunSecondsLeft >= cuffLeft + p.thinkSeconds) return;
            if (!HeatSystem.LineOfSight(EyePosition, robber, p.tackleRange + 1f)) return;
            Tackle(robber, now, " again: the stun would have ended before the cuffs");
        }

        /// <summary>
        /// GDD §9.3: someone is reviving the robber this officer would cuff. A reviver whose heat allows force, in its
        /// sight and away from the robbers' base, gets that force (stunning or downing them ends the revive); anyone else
        /// is left alone, and the officer waits beside the robber.
        /// </summary>
        void StopRevive(PlayerAvatar reviver, float now)
        {
            var p = balance.police;
            var force = PoliceMath.ForceFor(HeatSystem.LevelOf(reviver), p.taserFromHeat, p.gunsFromHeat);
            bool sees = HeatSystem.LineOfSight(EyePosition, reviver, balance.heat.spotRange);
            UpdateReaction(reviver, sees, force, now);
            if (force == PoliceForce.Watch || !sees || reviver.Match.Team != Team.Robbers || NoForceOn(reviver))
            {
                ShowWeapon(PoliceWeapon.None);
                return;
            }
            ShowWeapon(Drawn(force == PoliceForce.Guns ? PoliceWeapon.Pistol : PoliceWeapon.Taser));
            Engage(reviver, force, now);
        }

        /// <summary>
        /// GDD §4.2, §9.3: recover a loose bag. Run to it and, within reach, hold on it as a cop would
        /// (<see cref="BagRecovery"/> runs the clock); then the bag is gone, and nobody is paid.
        /// </summary>
        void TickRecover(float now)
        {
            ShowWeapon(PoliceWeapon.None);
            var bag = BagTarget;
            var recovery = bag != null ? RecoveryOf(bag) : null;
            if (recovery == null) { Hold(); return; }
            Vector3 at = bag.transform.position;
            // Measured as BagRecovery measures a cop's reach.
            bool inReach = Vector3.Distance(transform.position + Vector3.up * 0.6f, at) <= balance.loot.pickupRange;
            if (inReach) Hold(at);
            else Go(at, balance.police.runSpeed);

            bool mine = recovery.Held && recovery.Officer == this;
            if (_recoverHeld && !mine)
            {
                _recoverHeld = false;
                Debug.Log($"[Police] {OfficerName}: stopped recovering {_bagLabel}");
            }
            if (!mine && !inReach)
            {
                // As close as the way goes and still out of reach, or no way there: left alone while it lies there, so the
                // next think finds the officer another job.
                // The agent comes to rest within its stopping distance of the end of its way, not on it.
                bool stopped = Arrived(agent.stoppingDistance + 0.1f) && Velocity.sqrMagnitude < 0.04f;
                if (Stuck(now) || FarFailed || stopped)
                {
                    _unreachable[bag] = at;
                    Hold();
                    Debug.Log($"[Police] {OfficerName}: cannot reach {_bagLabel}");
                }
                return;
            }
            if (recovery.ServerRecoverByOfficer(this, true) && !_recoverHeld)
            {
                _recoverHeld = true;
                Debug.Log($"[Police] {OfficerName}: recovering {_bagLabel}");
            }
        }

        // ------------------------------------------------------------ server: force

        /// <summary>
        /// GDD §9.3, the reaction time: the clock runs from when it got <paramref name="subject"/> in its own sight. It
        /// starts again for someone else, when their heat reaches a new force, and whenever it loses sight of them.
        /// </summary>
        void UpdateReaction(PlayerAvatar subject, bool sees, PoliceForce force, float now)
        {
            if (subject != _sightOf || force > _sightForce)
            {
                _sightOf = subject;
                _sightSince = -1f;
            }
            _sightForce = force;
            if (!sees) _sightSince = -1f;
            else if (_sightSince < 0f) _sightSince = now;
        }

        /// <summary>
        /// No force at all on <paramref name="robber"/> (GDD §8.3, §9.3): outside play, while this officer is knocked over,
        /// or when they are within <c>baseNoForceRadius</c> of a robbers' spawn point (the base is a no-fire zone).
        /// </summary>
        bool NoForceOn(PlayerAvatar robber) =>
            !MatchManager.PlayingNow || !MatchManager.CombatAllowedNow || IsKnocked || InRobberBase(robber.transform.position);

        /// <summary>Someone else is putting the cuffs on this robber: there is nothing left to use force for.</summary>
        bool CuffedByOther(PlayerAvatar robber) => robber.Health.BeingCuffed && robber.Health.CuffingOfficer != this;

        /// <summary>GDD §8.3, §9.3: within <c>baseNoForceRadius</c> of a robbers' spawn point, where officers use no force
        /// and cuff nobody. <see cref="PlayerHealth.CuffableBy"/> asks it every frame of a hold.</summary>
        public bool InRobberBase(Vector3 position)
        {
            var spawns = SpawnPoints.Instance;
            return spawns != null && spawns.NearBase(Team.Robbers, position, balance.police.baseNoForceRadius);
        }

        /// <summary>
        /// GDD §9.3: once it has had the robber (on foot) in its own sight for the reaction time - a tackle when they are
        /// in reach, else a dart (taser) or a shot (guns) when that weapon is ready and only the robber can be hit.
        /// </summary>
        void Engage(PlayerAvatar robber, PoliceForce force, float now)
        {
            if (force == PoliceForce.Watch || !PoliceMath.Reacted(now, _sightSince, balance.police.reactionSeconds)) return;
            if (CanTackle(robber, now)) { Tackle(robber, now, ""); return; }
            if (force == PoliceForce.Taser) TryDart(robber, now);
            else TryShoot(robber, now);
        }

        /// <summary>A robber on foot who is up and not knocked over, within reach and in sight, with the tackle ready.</summary>
        bool CanTackle(PlayerAvatar robber, float now)
        {
            var p = balance.police;
            var h = robber.Health;
            if (now < _tackleReadyAt || !h.CanBeHit || h.IsStunned || h.IsDowned) return false;
            if (PoliceMath.Flat(transform.position, robber.transform.position) > p.tackleRange) return false;
            return HeatSystem.LineOfSight(EyePosition, robber, p.tackleRange + 1f);
        }

        /// <summary>GDD §9.3: knocked over for a while, like the taser; nobody is credited.</summary>
        void Tackle(PlayerAvatar robber, float now, string why)
        {
            var p = balance.police;
            robber.Health.ServerStun(p.tackleStunSeconds, PlayerHealth.NoOne);
            _tackleReadyAt = now + p.tackleCooldownSeconds;
            Debug.Log($"[Police] {OfficerName}: tackled {robber.PlayerName.Value}{why}");
        }

        void TryDart(PlayerAvatar robber, float now)
        {
            var h = robber.Health;
            if (!_taser.Ready(now) || !h.CanBeHit) return;
            Vector3 aim = Chest(robber);
            if (Vector3.Distance(EyePosition, aim) > balance.police.taseRange) return;
            if (LineOfFire(_taser.Def, aim, h, robber, null)) Fire(_taser, aim, now);
        }

        void TryShoot(PlayerAvatar robber, float now)
        {
            var h = robber.Health;
            if (!_pistol.Ready(now) || !h.CanBeHit) return;
            Vector3 aim = Chest(robber);
            if (Vector3.Distance(EyePosition, aim) > balance.police.shootRange) return;
            if (LineOfFire(_pistol.Def, aim, h, robber, null)) Fire(_pistol, aim, now);
        }

        /// <summary>GDD §9.3: at guns, a robber's car is shot at (its body takes the hits) when the officer sees it.</summary>
        void TryShootCar(Vehicle car, float now)
        {
            var p = balance.police;
            var health = car.Health;
            if (!_pistol.Ready(now) || health == null || !health.CanBeHit) return;
            Vector3 aim = car.Centre;
            if (Vector3.Distance(EyePosition, aim) > p.shootRange || !HeatSystem.CanSeeCar(EyePosition, car, p.shootRange)) return;
            if (LineOfFire(_pistol.Def, aim, health, null, car)) Fire(_pistol, aim, now);
        }

        Vector3 Chest(PlayerAvatar robber) =>
            robber.transform.position + Vector3.up * (robber.BodyHeight * balance.police.aimHeightFraction);

        /// <summary>
        /// GDD §9.3: officers are never fined, so they hold fire unless only the target can be hit. The first thing on the
        /// line to <paramref name="aim"/> must be <paramref name="intended"/>, and no bystander may stand in the cone a
        /// stray round could fly down, out to the weapon's range: a pedestrian, a player on foot (other than the target) or
        /// another officer - crowds are cover from AI fire - and any car (other than the target's) between the officer and
        /// the target; a stray round that ends in a car body beyond the target hurts nobody. A player lying down or busted
        /// is no bystander: a round cannot hurt them.
        /// </summary>
        bool LineOfFire(WeaponDef def, Vector3 aim, IDamageable intended, PlayerAvatar targetAvatar, Vehicle targetCar)
        {
            Vector3 origin = EyePosition;
            Vector3 delta = aim - origin;
            float distance = delta.magnitude;
            if (distance < 0.01f) return false;
            Vector3 dir = delta / distance;
            if (!ShotRay.Cast(origin, dir, distance + 1f, transform, null, out var hit)) return false;
            if (!ReferenceEquals(hit.collider.GetComponentInParent<IDamageable>(), intended)) return false;
            return !BystanderInCone(origin, dir, def.maxRange, distance, targetAvatar, targetCar);
        }

        bool BystanderInCone(Vector3 origin, Vector3 dir, float maxRange, float targetDistance, PlayerAvatar targetAvatar, Vehicle targetCar)
        {
            float spread = balance.police.aimSpread;
            float r = balance.onFoot.standHeight * 0.5f;
            Vector3 middle = Vector3.up * r;
            foreach (var pedestrian in Pedestrian.All)
            {
                if (pedestrian == null || pedestrian.IsDown) continue;
                if (PoliceMath.InDangerCone(origin, dir, pedestrian.transform.position + middle, r, maxRange, spread)) return true;
            }
            foreach (var player in PlayerAvatar.All)
            {
                if (player == null || player == targetAvatar || player.CurrentVehicle != null) continue;
                if (player.Health.IsBusted || player.Health.IsDowned) continue;
                if (PoliceMath.InDangerCone(origin, dir, player.transform.position + middle, r, maxRange, spread)) return true;
            }
            foreach (var officer in s_all)
            {
                if (officer == null || officer == this || officer.IsDown || officer.InCar) continue; // seated: its car is a car
                if (PoliceMath.InDangerCone(origin, dir, officer.transform.position + middle, r, maxRange, spread)) return true;
            }
            foreach (var car in Vehicle.All)
            {
                if (car == null || car == targetCar) continue;
                // Only what is between them: a sphere of the car's body farther from the eye than the robber is beside or
                // behind them, where a stray round hurts nobody. A car across the line in front is caught by its own spheres.
                Vector3 size = car.Def.size;
                float reach = Mathf.Min(maxRange, targetDistance);
                if (PoliceMath.InDangerConeAlong(origin, dir, car.Centre, car.transform.forward, size.z * 0.5f, size.x * 0.5f, reach, spread))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Server: one dart or shot at <paramref name="aim"/>, strayed by the officer's spread. Pedestrians hear it first
        /// (<see cref="Fired"/>); whatever the round meets first is hit as by a player's round, crediting nobody (an AI's
        /// attacker id is <see cref="PlayerHealth.NoOne"/>); everyone sees the tracer.
        /// </summary>
        void Fire(Gun gun, Vector3 aim, float now)
        {
            var def = gun.Def;
            Vector3 origin = EyePosition;
            Vector3 direction = WeaponMath.Spread((aim - origin).normalized, balance.police.aimSpread, UnityEngine.Random.value, UnityEngine.Random.value);
            Fired?.Invoke(this, origin);

            Vector3 end = origin + direction * def.maxRange;
            string result = "missed";
            if (ShotRay.Cast(origin, direction, def.maxRange, transform, null, out var hit))
            {
                end = hit.point;
                result = $"hit {hit.collider.name}";
                var target = hit.collider.GetComponentInParent<IDamageable>();
                if (target != null && !ReferenceEquals(target, this) && target.CanBeHit)
                {
                    bool downed = target.TakeHit(def.DamageAt(hit.distance), PlayerHealth.NoOne, target.WorldToHitSpace(hit.point), out bool critical);
                    if (def.stunSeconds > 0f && target is PlayerHealth struck) struck.ServerStun(def.stunSeconds, PlayerHealth.NoOne);
                    result = $"hit {Describe(target)}" + (critical ? " in the head" : "") + (downed ? ", down" : "");
                }
            }

            int left = gun.Rounds - 1;
            gun.ReadyAt = PoliceMath.NextReady(now, left, def.FireInterval, balance.police.shotSeconds, def.reloadSeconds);
            gun.Rounds = left > 0 ? left : def.magazine;
            ShotEffectRpc(gun.Index, origin, end);
            Debug.Log($"[Police] {OfficerName}: {(gun.Kind == PoliceWeapon.Taser ? "dart" : "shot")} - {result}");
        }

        static string Describe(IDamageable target)
        {
            if (target is PlayerHealth player) return player.Avatar.PlayerName.Value.ToString();
            if (target is PoliceUnit officer) return officer.OfficerName;
            return target is Component component ? component.name : "something";
        }

        /// <summary>Every machine: an officer's dart or shot, drawn like a player's.</summary>
        [Rpc(SendTo.ClientsAndHost)]
        void ShotEffectRpc(byte weapon, Vector3 origin, Vector3 end)
        {
            ShotsSeen++;
            var def = catalog != null ? catalog.Get(weapon) : null;
            if (def == null) return;
            ShotEffects.Tracer(origin, end, tracerMaterial, def.tint);
            StealAndRun.Audio.Sfx.Shot(origin, def.damage, def.pellets);
        }

        void ShowWeapon(PoliceWeapon weapon)
        {
            if (_weapon.Value != (byte)weapon) _weapon.Value = (byte)weapon;
        }

        /// <summary>That weapon, if the officer has it (none when its def is missing from the catalog).</summary>
        PoliceWeapon Drawn(PoliceWeapon kind)
        {
            var gun = kind == PoliceWeapon.Taser ? _taser : kind == PoliceWeapon.Pistol ? _pistol : null;
            return gun != null && gun.Def != null ? kind : PoliceWeapon.None;
        }

        /// <summary>Server: the taser and pistol from the catalog, by id (GDD §8.1); a missing one means no force of that kind.</summary>
        void ResolveWeapons()
        {
            Resolve(_taser, "weapon.taser");
            Resolve(_pistol, "weapon.pistol");
        }

        void Resolve(Gun gun, string id)
        {
            int index = catalog != null ? catalog.IndexOf(id) : -1;
            gun.Def = index >= 0 ? catalog.Get(index) : null;
            gun.Index = (byte)Mathf.Clamp(index, 0, byte.MaxValue);
            gun.Refill();
            if (gun.Def == null && s_missingWeapons.Add(id))
                Debug.LogError($"[Police] no {id} in the weapon catalog: officers use no force of that kind");
        }

        /// <summary>Server: one of an officer's weapons, with its own rounds and clock (GDD §9.3: as a player's, reloads included).</summary>
        sealed class Gun
        {
            public PoliceWeapon Kind;
            public WeaponDef Def;
            public byte Index;
            public int Rounds;
            public float ReadyAt;

            public bool Ready(float now) => Def != null && now >= ReadyAt;

            public void Refill()
            {
                Rounds = Def != null ? Def.magazine : 0;
                ReadyAt = 0f;
            }
        }

        // ------------------------------------------------------------ server: moving

        /// <summary>The job wants to go to <paramref name="destination"/> at <paramref name="speed"/> (applied in <see cref="Move"/>).</summary>
        void Go(Vector3 destination, float speed)
        {
            float moved = !_going ? float.PositiveInfinity : (destination - _destination).sqrMagnitude;
            if (moved > 1f)
            {
                _progressCheckAt = Time.time + 3f;
                _progressDistance = float.PositiveInfinity;
                _farFailed = false;
                _farDirty = true;
            }
            if (!_going || (destination - _agentFor).sqrMagnitude > 0.25f || !Mathf.Approximately(speed, _speed)) _agentDirty = true;
            _going = true;
            _look = false;
            _destination = destination;
            _speed = speed;
        }

        /// <summary>The job wants it to stand where it is.</summary>
        void Hold()
        {
            _going = false;
            _look = false;
        }

        /// <summary>The job wants it to stand where it is, facing <paramref name="lookAt"/>.</summary>
        void Hold(Vector3 lookAt)
        {
            _going = false;
            _look = true;
            _lookAt = lookAt;
        }

        bool AgentReady => agent.enabled && agent.isOnNavMesh;

        /// <summary>Every frame: knocked over it stands still; stepping out of a car's way, the step runs; else what the job wants.</summary>
        void Move(float now)
        {
            if (IsKnocked)
            {
                if (AgentReady)
                {
                    agent.isStopped = true;
                    agent.velocity = Vector3.zero; // stops where it was hit, no slide while it lies there
                }
                _agentDirty = true;
                Velocity = Vector3.zero;
                return;
            }
            if (now < _dodgeUntil)
            {
                Velocity = AgentReady ? agent.velocity : Vector3.zero;
                return;
            }
            if (IsFar) FarStep(Time.deltaTime);
            else NearStep();
        }

        void NearStep()
        {
            if (!AgentReady)
            {
                Velocity = Vector3.zero;
                return;
            }
            if (_going)
            {
                if (_agentDirty)
                {
                    _agentDirty = false;
                    agent.speed = _speed;
                    agent.isStopped = false;
                    agent.updateRotation = true;
                    agent.SetDestination(OnMesh(_destination));
                    _agentFor = _destination;
                }
            }
            else
            {
                if (!agent.isStopped || agent.hasPath)
                {
                    agent.isStopped = true;
                    agent.ResetPath();
                }
                agent.updateRotation = false;
                if (_look) Face(_lookAt);
            }
            Velocity = agent.velocity;
        }

        /// <summary>
        /// Far mode (TECH §2): no agent; slide along a NavMesh path to where the job wants it, at its speed. The path is
        /// worked out again when the destination moves more than a metre; with no path the job picks another spot (patrol,
        /// search) or waits.
        /// </summary>
        void FarStep(float dt)
        {
            if (!_going)
            {
                if (_look) Face(_lookAt);
                Velocity = Vector3.zero;
                return;
            }
            Vector3 position = transform.position;
            if (_farDirty || (_destination - _farFor).sqrMagnitude > 1f) PlanFarPath(position);
            if (_farFailed || _farCorners == null)
            {
                Velocity = Vector3.zero;
                return;
            }
            Vector3 start = position;
            float step = _speed * dt;
            while (step > 0f && _farCorner < _farCorners.Length)
            {
                Vector3 to = _farCorners[_farCorner] - position;
                float d = to.magnitude;
                if (d <= step)
                {
                    position = _farCorners[_farCorner];
                    step -= d;
                    _farCorner++;
                    continue;
                }
                position += to / d * step;
                step = 0f;
            }
            Vector3 moved = position - start;
            transform.position = position;
            Vector3 flat = new Vector3(moved.x, 0f, moved.z);
            if (flat.sqrMagnitude > 0.000001f) transform.rotation = Quaternion.LookRotation(flat);
            Velocity = dt > 0f ? moved / dt : Vector3.zero;
        }

        void PlanFarPath(Vector3 from)
        {
            _farDirty = false;
            _farFor = _destination;
            _farCorner = 0;
            _farCorners = null;
            _farFailed = true;
            if (_farPath == null) _farPath = new NavMeshPath();
            if (!NavMesh.SamplePosition(from, out var start, 4f, NavMesh.AllAreas)) return;
            if (!NavMesh.SamplePosition(_destination, out var end, 4f, NavMesh.AllAreas)) return;
            if (!NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, _farPath)) return;
            if (_farPath.status == NavMeshPathStatus.PathInvalid) return;
            var corners = _farPath.corners;
            if (corners.Length == 0) return;
            _farCorners = corners;
            _farFailed = false;
        }

        /// <summary>Within <paramref name="within"/> of where the job sent it (near: by the agent's path; far: at the end of the slide).</summary>
        bool Arrived(float within)
        {
            if (!_going) return true;
            if (PoliceMath.Flat(transform.position, _destination) <= within) return true;
            if (IsFar)
                return !_farDirty && (_destination - _farFor).sqrMagnitude <= 1f && _farCorners != null && _farCorner >= _farCorners.Length;
            return AgentReady && !_agentDirty && !agent.pathPending && agent.remainingDistance <= within;
        }

        /// <summary>Far away with no NavMesh path to where the job sent it: patrols and searches pick another spot.</summary>
        bool FarFailed => IsFar && _farFailed;

        /// <summary>No closer after 3 s (a parked car on the spot, say): the job picks another spot.</summary>
        bool Stuck(float now)
        {
            if (!_going || !AgentReady || _agentDirty || agent.pathPending || now < _progressCheckAt) return false;
            float left = agent.remainingDistance;
            bool stuck = left > _progressDistance - 0.5f;
            _progressCheckAt = now + 3f;
            _progressDistance = left;
            return stuck;
        }

        void Face(Vector3 point)
        {
            Vector3 look = point - transform.position;
            look.y = 0f;
            if (look.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), 360f * Time.deltaTime);
        }

        /// <summary>The nearest NavMesh point (within 2 m, else 4 m), or the point itself.</summary>
        static Vector3 OnMesh(Vector3 point)
        {
            if (NavMesh.SamplePosition(point, out var hit, 2f, NavMesh.AllAreas)) return hit.position;
            if (NavMesh.SamplePosition(point, out hit, 4f, NavMesh.AllAreas)) return hit.position;
            return point;
        }

        void SetFar(bool far)
        {
            if (far == IsFar && (far || agent.enabled)) return;
            IsFar = far;
            _farDirty = true;
            _agentDirty = true;
            _nextSend = 0f; // the new send rate from the next frame, not after a send scheduled at the old one
            if (far)
            {
                if (agent.enabled) agent.enabled = false;
                _dodgeUntil = 0f;
                return;
            }
            if (NavMesh.SamplePosition(transform.position, out var hit, 4f, NavMesh.AllAreas)) transform.position = hit.position;
            agent.enabled = true;
            agent.Warp(transform.position);
        }

        /// <summary>
        /// GDD §9.1, as a pedestrian: a car going fast enough whose path passes close in the next moments makes it step
        /// aside at a run, so a passing driver is not framed for a hit-and-run. A deliberate ram still hits.
        /// </summary>
        void SenseCars(float now)
        {
            var c = balance.civilians;
            Vector3 me = transform.position;
            foreach (var car in Vehicle.All)
            {
                if (car == null) continue;
                Vector3 velocity = car.Motor.GroundVelocity;
                if (velocity.magnitude * 3.6f < c.dodgeMinKmh) continue;
                if (!PedestrianMath.WillPassClose(me, car.Centre, velocity, c.dodgeLookAheadSeconds, c.dodgeRadius)) continue;
                Dodge(car, velocity, now, c);
                break;
            }
        }

        void Dodge(Vehicle car, Vector3 velocity, float now, Balance.Civilians c)
        {
            Vector3 me = transform.position;
            Vector3 spot = me + PedestrianMath.DodgeDirection(me, car.Centre, velocity) * c.dodgeStep;
            if (NavMesh.SamplePosition(spot, out var hit, 2f, NavMesh.AllAreas)) spot = hit.position;
            _dodgeUntil = now + c.dodgeSeconds;
            _agentDirty = true; // the job's own way on, once the step is done
            if (!AgentReady) return;
            agent.speed = balance.police.runSpeed;
            agent.isStopped = false;
            agent.updateRotation = true;
            agent.SetDestination(spot);
        }

        void SendPose(float now, bool force)
        {
            if (!force && now < _nextSend) return;
            var n = balance.network;
            _nextSend = now + 1f / Mathf.Max(1f, IsFar ? n.aiFarSendRate : n.aiSendRate);
            var pose = PoseNow();
            if (force || (pose - _pose.Value).sqrMagnitude > 0.0001f) _pose.Value = pose;
        }

        Vector4 PoseNow()
        {
            Vector3 p = transform.position;
            return new Vector4(p.x, p.y, p.z, transform.eulerAngles.y);
        }

        // ------------------------------------------------------------ server: hurt, down, back

        /// <summary>
        /// Server, a car ran into this officer (GDD §6.3, §9.3), as it would a player: hurt, and knocked over for a moment,
        /// or downed outright at speed.
        /// </summary>
        public void HitByCar(Vector3 carVelocity, ulong driverClientId)
        {
            if (!IsServer || !IsSpawned || IsDown || InCar || Time.time - _lastCarHit < 1f) return;
            var cb = balance.combat;
            var outcome = WeaponMath.CarHitOutcome(carVelocity.magnitude * 3.6f, cb.carHitMinKmh, cb.carHitDownKmh, cb.carHitMaxDamage, out float damage);
            if (outcome == WeaponMath.CarHit.None) return;
            _lastCarHit = Time.time;
            if (driverClientId != NoOne) RunOver?.Invoke(this, driverClientId);
            if (outcome == WeaponMath.CarHit.Downed)
            {
                GoDown(driverClientId);
                return;
            }
            if (Hurt(damage, driverClientId)) return;
            _knockedUntil.Value = ServerNow + cb.knockdownSeconds;
            _dodgeUntil = 0f;
            _sightSince = -1f; // it has to find the robber again once it is up
            Debug.Log($"[Police] {OfficerName}: knocked over by a car ({damage:0} damage)");
        }

        bool Hurt(float amount, ulong attackerClientId)
        {
            if (amount > 0f) _health.Value = Mathf.Max(0f, _health.Value - amount);
            if (_health.Value > 0f) return false;
            GoDown(attackerClientId);
            return true;
        }

        /// <summary>GDD §9.3: drops what it was doing and lies down; back at the Station, whole, after <c>copDownedSeconds</c>.</summary>
        void GoDown(ulong attackerClientId)
        {
            if (InCar) LeaveCar(false, "down");
            _health.Value = 0f;
            _knockedUntil.Value = 0;
            SetState(PoliceState.Down);
            var attacker = attackerClientId != NoOne ? PlayerAvatar.Find(attackerClientId) : null;
            Debug.Log($"[Police] {OfficerName}: down" + (attacker != null ? $" ({attacker.PlayerName.Value})" : ""));
            WentDown?.Invoke(this, attackerClientId);
        }

        // ------------------------------------------------------------ IDamageable (bullets)

        /// <summary>Up and in the world: shots and cars can hurt it.</summary>
        public bool CanBeHit => IsSpawned && !IsDown && !InCar;

        public float Speed => IsServer ? Velocity.magnitude : 0f;

        public Vector3 WorldToHitSpace(Vector3 worldPoint) => worldPoint - transform.position;

        public bool ResolveHit(Vector3 hitSpacePoint, out Vector3 worldPoint)
        {
            var f = balance.onFoot;
            worldPoint = transform.position + hitSpacePoint;
            if (hitSpacePoint.y < -0.3f || hitSpacePoint.y > f.standHeight + 0.4f) return false;
            return new Vector2(hitSpacePoint.x, hitSpacePoint.z).magnitude <= f.radius + 0.25f;
        }

        /// <summary>
        /// Server, GDD §9.3: bullets hurt an officer as they hurt a player (headshots too). A hit that hurts is shooting at
        /// police (<see cref="Shot"/>); a taser dart does nothing to it. Returns whether it went down.
        /// </summary>
        public bool TakeHit(float damage, ulong attackerClientId, Vector3 hitSpacePoint, out bool critical)
        {
            var cb = balance.combat;
            critical = hitSpacePoint.y >= balance.onFoot.standHeight - cb.headZone;
            if (!IsServer || IsDown) return false;
            if (damage > 0f && attackerClientId != NoOne) Shot?.Invoke(this, attackerClientId);
            return Hurt(critical ? damage * cb.headshotMultiplier : damage, attackerClientId);
        }

        // ------------------------------------------------------------ everyone else: smoothing

        void OnPose(Vector4 previous, Vector4 current)
        {
            PosesReceived++;
            float now = Time.time;
            if (_snap)
            {
                _snap = false;
                Place(current);
                _lastArrival = now;
                return;
            }
            _fromPose = PoseNow();
            _toPose = current;
            // A little longer than the gap, so a pose that comes a moment late does not leave them standing still.
            // Up to the far send interval: a far officer's poses come 2 a second, not 10 (TECH §2).
            _poseSpan = Mathf.Clamp(now - _lastArrival, 0.05f, 1f / Mathf.Max(1f, balance.network.aiFarSendRate)) * 1.15f;
            _lastArrival = now;
            _poseStart = now;
        }

        void OnLife(byte previous, byte current)
        {
            Place(_pose.Value);
            _snap = true; // the pose for the new place may still be on its way
        }

        void Place(Vector4 pose)
        {
            _fromPose = _toPose = pose;
            _poseStart = Time.time;
            transform.SetPositionAndRotation(new Vector3(pose.x, pose.y, pose.z), Quaternion.Euler(0f, pose.w, 0f));
        }

        void Follow()
        {
            float k = Mathf.Clamp01((Time.time - _poseStart) / _poseSpan);
            Vector3 a = new Vector3(_fromPose.x, _fromPose.y, _fromPose.z), b = new Vector3(_toPose.x, _toPose.y, _toPose.z);
            transform.SetPositionAndRotation(Vector3.Lerp(a, b, k), Quaternion.Euler(0f, Mathf.LerpAngle(_fromPose.w, _toPose.w, k), 0f));
        }

        // ------------------------------------------------------------ look

        void OnStateChanged(byte previous, byte current) => ApplyBody();

        void OnKnockedChanged(double previous, double current) => ApplyBody();

        void OnInCarChanged(bool previous, bool current) => ApplyBody();

        void OnWeaponChanged(byte previous, byte current) => ApplyWeapon();

        /// <summary>
        /// Greybox, every machine: an officer down or knocked over lies on the ground; one who is down is in nobody's way
        /// and cannot be hit; one in its cruiser is not drawn, in nobody's way and cannot be hit.
        /// </summary>
        void ApplyBody()
        {
            bool down = IsDown;
            bool flat = down || IsKnocked;
            bool seated = _inCar.Value;
            _shownFlat = flat;
            visual.localRotation = flat ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            visual.localPosition = flat ? new Vector3(0f, balance.onFoot.radius, 0f) : Vector3.zero;
            if (visual.gameObject.activeSelf == seated) visual.gameObject.SetActive(!seated);
            body.enabled = !down && !seated;
            hitbox.enabled = !down && !seated;
        }

        /// <summary>Every machine: the weapon drawn, in the hand.</summary>
        void ApplyWeapon()
        {
            var weapon = Weapon;
            if (taserModel != null) taserModel.SetActive(weapon == PoliceWeapon.Taser);
            if (pistolModel != null) pistolModel.SetActive(weapon == PoliceWeapon.Pistol);
        }
    }
}

using System;
using System.Collections.Generic;
using StealAndRun.Combat;
using StealAndRun.Heat;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace StealAndRun.AI
{
    public enum PedestrianMood : byte { Walking = 0, Panicked = 1, Dodging = 2, Down = 3, Calling = 4 }

    /// <summary>
    /// An AI civilian on foot (GDD §9.1). The server runs it: it walks the <see cref="SidewalkGraph"/> at the players'
    /// walk speed, panics and runs from gunfire or a drawn weapon it can see, steps out of the way of a car coming at
    /// it, and can be shot or run over. A robber's crime it sees, it phones in: it stands still with a phone to its
    /// ear for a few seconds (<see cref="Witness"/>), then the call reaches <see cref="HeatSystem"/> - unless the robber
    /// gets out of its sight first or scares it off. Near players it walks with a <see cref="NavMeshAgent"/>; beyond
    /// <c>farRange</c> of every player it just slides along its sidewalk (TECH §2: far mode). Everyone else sees its
    /// pose sent 10 times a second and smooths between them. It wears an outfit from the civilians' pool (GDD §9.2), so a
    /// clean robber in the same outfit looks exactly like it to a cop.
    /// </summary>
    public sealed class Pedestrian : NetworkBehaviour, IDamageable, ICarVictim
    {
        public const ulong NoOne = ulong.MaxValue;
        static readonly float[] FleeAngles = { 0f, 35f, -35f, 70f, -70f, 110f, -110f };

        [SerializeField] Balance balance;
        [SerializeField] NavMeshAgent agent;
        [SerializeField] Collider body;
        [SerializeField] Transform visual;
        [SerializeField] OutfitView outfitView;
        [Tooltip("The civilians' outfit pool (GDD §9.2), the same asset robbers wear from.")]
        [SerializeField] OutfitCatalog outfits;
        [Tooltip("Shown at the ear while on the phone to the police.")]
        [SerializeField] GameObject phone;

        static readonly List<Pedestrian> s_all = new List<Pedestrian>();
        static readonly List<Vector3> s_players = new List<Vector3>();
        public static IReadOnlyList<Pedestrian> All => s_all;

        /// <summary>Server: (pedestrian, player client id) - a player's bullet, taser dart or car hit them.</summary>
        public static event Action<Pedestrian, ulong> Hurt;
        /// <summary>Server: (pedestrian, driver client id) - a car ran into them hard enough to hurt.</summary>
        public static event Action<Pedestrian, ulong> RunOver;

        // x, y, z and yaw in degrees.
        readonly NetworkVariable<Vector4> _pose = new NetworkVariable<Vector4>();
        readonly NetworkVariable<byte> _mood = new NetworkVariable<byte>();
        // Goes up each time this pedestrian is put back somewhere else after going down: clients jump, not slide.
        readonly NetworkVariable<byte> _life = new NetworkVariable<byte>();
        readonly NetworkVariable<float> _health = new NetworkVariable<float>(100f);
        // Which outfit of the pool it wears.
        readonly NetworkVariable<byte> _outfit = new NetworkVariable<byte>(0);

        // Server.
        SidewalkGraph _graph;
        int _from = -1, _to = -1, _startOutfit;
        Vector3 _target, _threat;
        readonly Witness _witness = new Witness();
        float _calmAt, _dodgeUntil, _downUntil, _nextSense, _nextSend, _nextFarCheck, _lastCarHit = -10f;
        float _progressCheckAt, _progressDistance;
        // Where the last AI officer's round of this frame came from: its hit on this pedestrian came from there.
        Vector3 _aiShotFrom;
        int _aiShotFrame = -1;

        // Everyone else.
        Vector4 _fromPose, _toPose;
        float _poseStart, _poseSpan = 0.1f, _lastArrival;
        bool _snap = true;

        public PedestrianMood Mood => (PedestrianMood)_mood.Value;
        public bool IsDown => Mood == PedestrianMood.Down;
        public bool IsPanicked => Mood == PedestrianMood.Panicked;
        public bool IsDodging => Mood == PedestrianMood.Dodging;
        /// <summary>On the phone to the police about a robber, on every machine.</summary>
        public bool IsCalling => Mood == PedestrianMood.Calling;
        /// <summary>Server: the client id of the robber this pedestrian is phoning in, or <see cref="Witness.NoOne"/>.</summary>
        public ulong CallingAbout => _witness.Robber;
        /// <summary>Server: when the current call started.</summary>
        public float CallStarted => _witness.Started;
        public float Health => _health.Value;
        /// <summary>Goes up each time the server puts this pedestrian somewhere new (back on its feet, or moved): clients snap there.</summary>
        public int Life => _life.Value;
        /// <summary>The civilians' outfit pool (GDD §9.2).</summary>
        public OutfitCatalog Outfits => outfits;
        /// <summary>The outfit it wears: an index into <see cref="Outfits"/>, on every machine.</summary>
        public int Outfit => _outfit.Value;
        /// <summary>What this machine draws it in, read back from the renderers (tests and bots).</summary>
        public Look Look => outfitView.Rendered();
        /// <summary>The body's clothes (tests compare it with a player's).</summary>
        public OutfitView OutfitView => outfitView;
        /// <summary>Server: beyond every player's far range, sliding along its sidewalk.</summary>
        public bool IsFar { get; private set; }
        /// <summary>Not the server: how many poses have arrived (tests and bots).</summary>
        public int PosesReceived { get; private set; }
        /// <summary>Server: the sidewalk point it is walking to.</summary>
        public Vector3 WalkTarget => _target;

        /// <summary>
        /// Server, before spawning: start on the sidewalk from point <paramref name="from"/> to <paramref name="to"/>,
        /// wearing outfit <paramref name="outfit"/> of the pool.
        /// </summary>
        internal void ServerPlace(int from, int to, int outfit)
        {
            _from = from;
            _to = to;
            _startOutfit = outfit;
        }

        /// <summary>Server: dress in outfit <paramref name="index"/> of the pool (out-of-range indices are ignored).</summary>
        public void ServerSetOutfit(int index)
        {
            if (!IsServer || outfits == null || index < 0 || index >= outfits.Count || index > byte.MaxValue) return;
            if (_outfit.Value != index) _outfit.Value = (byte)index;
        }

        /// <summary>
        /// Server, GDD §9.1: as a new passer-by, whichever outfit the fewest of the other pedestrians wear
        /// (<see cref="OutfitMath.ComeBackIn"/>), so no outfit ever has fewer wearers than the deal gave it.
        /// </summary>
        void ServerRedress()
        {
            if (outfits == null) return;
            var counts = new int[outfits.Count];
            foreach (var p in s_all)
                if (p != this && p.Outfit < counts.Length) counts[p.Outfit]++;
            ServerSetOutfit(OutfitMath.ComeBackIn(counts, UnityEngine.Random.value));
        }

        /// <summary>Server: put this pedestrian here, calm, walking to the nearest sidewalk point (tests and dev tools).</summary>
        public void ServerTeleport(Vector3 position)
        {
            if (!IsServer || IsDown) return;
            transform.position = position;
            if (agent.enabled) agent.Warp(position);
            _witness.Clear();
            _calmAt = 0f;
            SetMood(PedestrianMood.Walking);
            if (_graph != null)
            {
                _from = -1;
                _to = _graph.Nearest(position);
                _target = TargetFor(_to, -1);
            }
            // Near or far at once, so it can see what happens next to it this very frame (a carjacking).
            SetFar(NearestPlayer() > balance.civilians.farRange);
            if (agent.enabled) Go(_target, balance.onFoot.walkSpeed);
            _nextFarCheck = Time.time + 0.5f;
            SendPose(Time.time, true);
            unchecked { _life.Value++; } // clients snap to the new place instead of gliding across the map
        }

        /// <summary>
        /// Server: a passer-by to play someone who has just appeared (a driver pulled out of their car): the one
        /// farthest from every player, so nobody sees them vanish from where they were. Never one who is down or on
        /// the phone. Null if there is none.
        /// </summary>
        public static Pedestrian ServerBorrow()
        {
            Pedestrian best = null;
            float bestDistance = -1f;
            foreach (var p in s_all)
            {
                if (!p.IsServer || p.IsDown || p.IsCalling) continue;
                float d = p.NearestPlayer();
                if (d <= bestDistance) continue;
                best = p;
                bestDistance = d;
            }
            return best;
        }

        public override void OnNetworkSpawn()
        {
            s_all.Add(this);
            // The server dresses it before anyone draws it; clients have the outfit with the spawn already.
            if (IsServer) ServerSetOutfit(_startOutfit);
            _outfit.OnValueChanged += OnOutfitChanged;
            ApplyOutfit();
            agent.enabled = false;
            _mood.OnValueChanged += OnMoodChanged;
            ApplyMood();

            if (IsServer)
            {
                _graph = SidewalkGraph.Instance;
                _health.Value = balance.civilians.health;
                if (_to < 0 && _graph != null) _to = _graph.Nearest(transform.position);
                _target = _to >= 0 && _graph != null ? TargetFor(_to, _from) : transform.position;
                IsFar = true;          // the first tick decides
                _nextFarCheck = 0f;
                WeaponHandler.ShotFired += OnShotFired;
                PoliceUnit.Fired += OnOfficerFired;
                HeatSystem.CrimeCommitted += OnCrime;
                SendPose(Time.time, true);
                return;
            }

            _pose.OnValueChanged += OnPose;
            _life.OnValueChanged += OnLife;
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
            _outfit.OnValueChanged -= OnOutfitChanged;
            _mood.OnValueChanged -= OnMoodChanged;
            _pose.OnValueChanged -= OnPose;
            _life.OnValueChanged -= OnLife;
            WeaponHandler.ShotFired -= OnShotFired;
            PoliceUnit.Fired -= OnOfficerFired;
            HeatSystem.CrimeCommitted -= OnCrime;
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer) ServerTick();
            else Follow();
        }

        // ------------------------------------------------------------ server: walking

        void ServerTick()
        {
            var c = balance.civilians;
            float now = Time.time;
            if (IsDown)
            {
                if (now >= _downUntil) ServerComeBack();
                SendPose(now, false);
                return;
            }
            if (now >= _nextFarCheck)
            {
                _nextFarCheck = now + 0.5f;
                SetFar(NearestPlayer() > c.farRange);
            }
            if (IsFar) FarStep();
            else NearStep(now, c);
            SendPose(now, false);
        }

        float NearestPlayer()
        {
            float nearest = float.PositiveInfinity;
            Vector3 me = transform.position;
            foreach (var p in PlayerAvatar.All)
            {
                Vector3 d = p.transform.position - me;
                d.y = 0f;
                nearest = Mathf.Min(nearest, d.magnitude);
            }
            return nearest;
        }

        void SetFar(bool far)
        {
            if (far == IsFar && (far || agent.enabled)) return;
            IsFar = far;
            if (far)
            {
                if (agent.enabled) agent.enabled = false;
                if (Mood != PedestrianMood.Walking) Calm(); // nothing to fear out here
                return;
            }
            agent.enabled = true;
            agent.Warp(transform.position);
            Go(_target, balance.onFoot.walkSpeed);
        }

        void FarStep()
        {
            float step = balance.onFoot.walkSpeed * Time.deltaTime;
            Vector3 position = transform.position;
            Vector3 to = _target - position;
            if (to.magnitude <= step)
            {
                transform.position = _target;
                NextNode();
                return;
            }
            Vector3 direction = to.normalized;
            transform.position = position + direction * step;
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(flat);
        }

        void NearStep(float now, Balance.Civilians c)
        {
            if (now >= _nextSense)
            {
                _nextSense = now + c.senseInterval;
                Sense(now, c);
            }
            switch (Mood)
            {
                case PedestrianMood.Panicked:
                    if (now >= _calmAt) Calm();
                    else if (Arrived(1f)) Flee();
                    break;
                case PedestrianMood.Dodging:
                    if (now < _dodgeUntil) break;
                    if (_witness.Calling) StartCalling();
                    else if (now < _calmAt) { SetMood(PedestrianMood.Panicked); Flee(); }
                    else { SetMood(PedestrianMood.Walking); Go(_target, balance.onFoot.walkSpeed); }
                    break;
                case PedestrianMood.Calling:
                    Face(_witness.LastSeen);
                    break;
                default:
                    if (Arrived(0.8f) || Stuck(now)) NextNode();
                    break;
            }
        }

        bool Arrived(float within) => agent.enabled && !agent.pathPending && agent.remainingDistance <= within;

        /// <summary>No closer after 3 s (a parked car on the sidewalk point, say): walk on to the next one.</summary>
        bool Stuck(float now)
        {
            if (!agent.enabled || agent.pathPending || now < _progressCheckAt) return false;
            float left = agent.remainingDistance;
            bool stuck = left > _progressDistance - 0.5f;
            _progressCheckAt = now + 3f;
            _progressDistance = left;
            return stuck;
        }

        void Go(Vector3 destination, float speed)
        {
            if (!agent.enabled) return;
            agent.speed = speed;
            agent.isStopped = false;
            agent.updateRotation = true;
            agent.SetDestination(destination);
            _progressCheckAt = Time.time + 3f;
            _progressDistance = float.PositiveInfinity;
        }

        void NextNode()
        {
            if (_graph == null || _to < 0) return;
            int next = PedestrianMath.NextNode(_graph.Neighbours(_to), _from, UnityEngine.Random.value);
            if (next < 0) return;
            _from = _to;
            _to = next;
            _target = TargetFor(_to, _from);
            if (!IsFar) Go(_target, balance.onFoot.walkSpeed);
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

        // ------------------------------------------------------------ server: panic and dodge

        Vector3 Eye => transform.position + Vector3.up * (balance.onFoot.standHeight * balance.combat.eyeHeightFraction);

        void Sense(float now, Balance.Civilians c)
        {
            Vector3 me = transform.position;
            Vector3 eye = Eye;
            if (_witness.Calling) CheckCall(now, eye, c);
            SenseWeapons(me, eye, c);

            if (IsDodging) return;
            foreach (var car in Vehicle.All)
            {
                Vector3 velocity = car.Motor.GroundVelocity;
                if (velocity.magnitude * 3.6f < c.dodgeMinKmh) continue;
                if (!PedestrianMath.WillPassClose(me, car.Centre, velocity, c.dodgeLookAheadSeconds, c.dodgeRadius)) continue;
                Dodge(car, velocity, now, c);
                break;
            }
        }

        /// <summary>
        /// Drawn guns in sight. A robber's is a crime: a calm pedestrian phones it in (GDD §9.1), unless it is pointed
        /// at them, which scares them off. A cop's only panics them, and not while they are on the phone; so does an AI
        /// officer's (GDD §9.3). With witnesses off (tests not about them) every drawn gun panics, as before.
        /// </summary>
        void SenseWeapons(Vector3 me, Vector3 eye, Balance.Civilians c)
        {
            bool witnesses = Witness.Enabled;
            float reach = witnesses ? Mathf.Max(c.witnessRange, c.seeWeaponRange) : c.seeWeaponRange;
            foreach (var player in PlayerAvatar.All)
            {
                if (player.Weapons == null || player.Weapons.Equipped == null) continue;
                if (!HeatSystem.LineOfSight(eye, player, reach)) continue;
                Vector3 at = player.transform.position;
                bool near = (player.EyePosition - eye).sqrMagnitude <= c.seeWeaponRange * c.seeWeaponRange;
                if (!witnesses || player.Match.Team != Team.Robbers)
                {
                    if (near && !_witness.Calling) { Panic(at); return; }
                    continue;
                }
                if (player.CurrentVehicle == null && Witness.PointsAt(at, player.transform.forward, me, c.threatRange, c.threatAngle))
                {
                    if (_witness.Calling) Debug.Log($"[Witness] {name}: scared off by {player.PlayerName.Value}'s gun");
                    Panic(at); // drops any call
                    return;
                }
                if (SeeCrime(player, Crime.WeaponSeen, 0)) continue;
                if (near && IsPanicked) Panic(at); // keeps running from it
            }
            float see2 = c.seeWeaponRange * c.seeWeaponRange;
            foreach (var officer in PoliceUnit.All)
            {
                if (officer == null || !officer.CanSee || officer.Weapon == PoliceWeapon.None) continue;
                Vector3 officerEye = officer.EyePosition;
                if ((officerEye - eye).sqrMagnitude > see2 || !HeatSystem.ClearView(eye, officerEye, c.seeWeaponRange)) continue;
                if (!_witness.Calling) { Panic(officer.transform.position); return; }
            }
        }

        /// <summary>Server: a robber's crime that needs a witness. Seen from here, it is phoned in.</summary>
        void OnCrime(PlayerAvatar robber, Crime crime, int id)
        {
            if (!Witness.Enabled || IsDown || IsFar || robber == null) return;
            if (HeatSystem.LineOfSight(Eye, robber, balance.civilians.witnessRange)) SeeCrime(robber, crime, id);
        }

        /// <summary>
        /// Saw <paramref name="robber"/> commit <paramref name="crime"/>: start a phone call, or add it to the call about
        /// them. False when this pedestrian cannot: panicking, down, far, or on the phone about someone else; or when
        /// the robber is busted.
        /// </summary>
        bool SeeCrime(PlayerAvatar robber, Crime crime, int id)
        {
            if (IsDown || IsFar || IsPanicked) return false;
            bool fresh = !_witness.Calling;
            if (!_witness.See(robber.OwnerClientId, robber.Health.IsBusted, crime, id, robber.transform.position, Time.time)) return false;
            if (fresh) Debug.Log($"[Witness] {name}: calling the police about {robber.PlayerName.Value} ({crime})");
            if (Mood == PedestrianMood.Walking) StartCalling();
            return true;
        }

        /// <summary>Stand still with the phone to the ear, facing the robber.</summary>
        void StartCalling()
        {
            SetMood(PedestrianMood.Calling);
            if (!agent.enabled) return;
            agent.isStopped = true;
            agent.ResetPath();
            agent.updateRotation = false;
        }

        /// <summary>
        /// The call goes through after a while with the robber in sight all along; out of sight, it is dropped, and so it
        /// is once they are busted.
        /// </summary>
        void CheckCall(float now, Vector3 eye, Balance.Civilians c)
        {
            var robber = PlayerAvatar.Find(_witness.Robber);
            bool inSight = robber != null && robber.Match.Team == Team.Robbers && HeatSystem.LineOfSight(eye, robber, c.witnessRange);
            bool busted = robber != null && robber.Health.IsBusted;
            var outcome = _witness.Tick(inSight, busted, inSight ? robber.transform.position : _witness.LastSeen, now, c.callSeconds);
            if (outcome == Witness.Outcome.Calling) return;
            if (outcome == Witness.Outcome.Dropped)
            {
                Debug.Log($"[Witness] {name}: call dropped, the robber is " + (busted ? "busted" : "out of sight"));
                _witness.Clear();
                if (IsCalling) Calm();
                return;
            }
            var heat = HeatSystem.Instance;
            if (heat != null) heat.ServerWitnessCall(robber, _witness.Crimes, _witness.LastSeen, transform.position);
            Panic(robber.transform.position); // done: now get away from them
        }

        void Face(Vector3 point)
        {
            Vector3 look = point - transform.position;
            look.y = 0f;
            if (look.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), 360f * Time.deltaTime);
        }

        void OnShotFired(WeaponHandler shooter, WeaponDef weapon)
        {
            if (!IsServer || IsDown || IsFar || shooter == null || shooter.Avatar == null) return;
            var who = shooter.Avatar;
            if (_witness.Calling && _witness.Robber == who.OwnerClientId) return; // one more crime for the call
            Vector3 at = who.transform.position;
            Vector3 d = at - transform.position;
            d.y = 0f;
            if (d.magnitude > balance.civilians.hearGunfireRange) return;
            // A calm pedestrian who sees a robber fire phones it in instead: HeatSystem reports the shot as a crime.
            if (Witness.Enabled && !_witness.Calling && !IsPanicked && who.Match.Team == Team.Robbers
                && HeatSystem.LineOfSight(Eye, who, balance.civilians.witnessRange)) return;
            Panic(at);
        }

        /// <summary>
        /// Server: an AI officer fired a dart or a shot from <paramref name="at"/>, raised before its hit lands. Heard
        /// from here it panics this pedestrian, as a cop's shot does, and drops any call (GDD §9.1, §9.3). Remembered
        /// first either way: if the round hits this pedestrian, they run from where it came from.
        /// </summary>
        void OnOfficerFired(PoliceUnit officer, Vector3 at)
        {
            _aiShotFrom = at;
            _aiShotFrame = Time.frameCount;
            if (!IsServer || IsDown || IsFar) return;
            Vector3 d = at - transform.position;
            d.y = 0f;
            if (d.magnitude > balance.civilians.hearGunfireRange) return;
            Panic(at);
        }

        /// <summary>Server: run from <paramref name="danger"/> for the next few seconds.</summary>
        public void ServerPanic(Vector3 danger)
        {
            if (IsServer && !IsDown && !IsFar) Panic(danger);
        }

        void Panic(Vector3 danger)
        {
            _witness.Clear();
            _threat = danger;
            _calmAt = Time.time + balance.civilians.panicSeconds;
            if (Mood == PedestrianMood.Panicked || Mood == PedestrianMood.Dodging) return;
            SetMood(PedestrianMood.Panicked);
            Flee();
        }

        void Flee()
        {
            var c = balance.civilians;
            Vector3 me = transform.position;
            Vector3 away = PedestrianMath.FleeDirection(me, _threat, transform.forward);
            foreach (float angle in FleeAngles)
            {
                Vector3 direction = Quaternion.Euler(0f, angle, 0f) * away;
                if (NavMesh.SamplePosition(me + direction * c.fleeDistance, out var hit, 4f, NavMesh.AllAreas))
                {
                    Go(hit.position, balance.onFoot.runSpeed);
                    return;
                }
            }
            Go(me + away * 3f, balance.onFoot.runSpeed);
        }

        void Calm()
        {
            _witness.Clear();
            _calmAt = 0f;
            SetMood(PedestrianMood.Walking);
            if (_graph == null) return;
            _from = -1;
            _to = _graph.Nearest(transform.position);
            _target = TargetFor(_to, -1);
            Go(_target, balance.onFoot.walkSpeed);
        }

        void Dodge(Vehicle car, Vector3 velocity, float now, Balance.Civilians c)
        {
            Vector3 me = transform.position;
            Vector3 spot = me + PedestrianMath.DodgeDirection(me, car.Centre, velocity) * c.dodgeStep;
            if (NavMesh.SamplePosition(spot, out var hit, 2f, NavMesh.AllAreas)) spot = hit.position;
            SetMood(PedestrianMood.Dodging); // on the phone, the call goes on; panicking, they run on after
            _dodgeUntil = now + c.dodgeSeconds;
            Go(spot, balance.onFoot.runSpeed);
        }

        // ------------------------------------------------------------ server: hurt, down, back

        bool ServerHurt(float amount, ulong attacker, Vector3 from)
        {
            if (attacker != NoOne) Hurt?.Invoke(this, attacker);
            if (amount > 0f) _health.Value = Mathf.Max(0f, _health.Value - amount);
            if (_health.Value <= 0f)
            {
                GoDown();
                return true;
            }
            if (!IsFar) Panic(from);
            return false;
        }

        /// <summary>Server: a car ran into this pedestrian (GDD §6.3: the same knock-down speeds as for players).</summary>
        public void HitByCar(Vector3 carVelocity, ulong driverClientId)
        {
            if (!IsServer || IsDown || Time.time - _lastCarHit < 1f) return;
            var cb = balance.combat;
            var outcome = WeaponMath.CarHitOutcome(carVelocity.magnitude * 3.6f, cb.carHitMinKmh, cb.carHitDownKmh, cb.carHitMaxDamage, out float damage);
            if (outcome == WeaponMath.CarHit.None) return;
            _lastCarHit = Time.time;
            if (driverClientId != NoOne) RunOver?.Invoke(this, driverClientId);
            ServerHurt(outcome == WeaponMath.CarHit.Downed ? _health.Value : damage, driverClientId, transform.position - carVelocity);
        }

        void GoDown()
        {
            _witness.Clear();
            SetMood(PedestrianMood.Down);
            _downUntil = Time.time + balance.civilians.downSeconds;
            if (agent.enabled) agent.enabled = false;
        }

        /// <summary>Back on its feet somewhere no player is looking, as a fresh passer-by (the same object, reused).</summary>
        void ServerComeBack()
        {
            var c = balance.civilians;
            _health.Value = c.health;
            _witness.Clear();
            _calmAt = 0f;
            SetMood(PedestrianMood.Walking);
            ServerRedress();
            if (_graph != null)
            {
                s_players.Clear();
                foreach (var p in PlayerAvatar.All) s_players.Add(p.transform.position);
                int node = PedestrianMath.ReplacementNode(_graph.Points, s_players, c.replaceMinDistance, UnityEngine.Random.value);
                _from = node;
                _to = PedestrianMath.NextNode(_graph.Neighbours(node), -1, UnityEngine.Random.value);
                if (_to < 0) _to = node;
                transform.position = _graph.Point(node);
                _target = TargetFor(_to, _from);
            }
            unchecked { _life.Value++; }
            IsFar = true;
            _nextFarCheck = 0f;
            SendPose(Time.time, true);
        }

        void SetMood(PedestrianMood mood)
        {
            if (_mood.Value != (byte)mood) _mood.Value = (byte)mood;
        }

        void SendPose(float now, bool force)
        {
            if (!force && now < _nextSend) return;
            _nextSend = now + 1f / Mathf.Max(1f, balance.network.aiSendRate);
            var pose = PoseNow();
            if (force || (pose - _pose.Value).sqrMagnitude > 0.0001f) _pose.Value = pose;
        }

        Vector4 PoseNow()
        {
            Vector3 p = transform.position;
            return new Vector4(p.x, p.y, p.z, transform.eulerAngles.y);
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
            _poseSpan = Mathf.Clamp(now - _lastArrival, 0.05f, 0.3f) * 1.15f;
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

        void OnMoodChanged(byte previous, byte current) => ApplyMood();

        void OnOutfitChanged(byte previous, byte current) => ApplyOutfit();

        // Every machine: pedestrians wear their outfit to everyone (they have no team and no heat).
        void ApplyOutfit()
        {
            var def = outfits != null ? outfits.Get(Outfit) : null;
            outfitView.Show(def != null ? def.Look : Look.Plain(TeamColors.Unassigned));
        }

        /// <summary>Greybox: a pedestrian who is down lies on the ground, and nothing bumps into them.</summary>
        void ApplyMood()
        {
            bool down = IsDown;
            visual.localRotation = down ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            visual.localPosition = down ? new Vector3(0f, balance.onFoot.radius, 0f) : Vector3.zero;
            body.enabled = !down;
            if (phone != null) phone.SetActive(IsCalling);
        }

        // ------------------------------------------------------------ IDamageable (bullets)

        public bool CanBeHit => IsSpawned && !IsDown;

        public float Speed => IsServer && agent.enabled ? agent.velocity.magnitude : IsServer && IsFar ? balance.onFoot.walkSpeed : 0f;
        /// <summary>Server, near a player: where it is walking or running to (traffic looks ahead at it). Zero otherwise.</summary>
        public Vector3 Velocity => IsServer && agent.enabled ? agent.velocity : Vector3.zero;

        public Vector3 WorldToHitSpace(Vector3 worldPoint) => worldPoint - transform.position;

        public bool ResolveHit(Vector3 hitSpacePoint, out Vector3 worldPoint)
        {
            var f = balance.onFoot;
            worldPoint = transform.position + hitSpacePoint;
            if (hitSpacePoint.y < -0.3f || hitSpacePoint.y > f.standHeight + 0.4f) return false;
            return new Vector2(hitSpacePoint.x, hitSpacePoint.z).magnitude <= f.radius + 0.25f;
        }

        public bool TakeHit(float damage, ulong attackerClientId, Vector3 hitSpacePoint, out bool critical)
        {
            var cb = balance.combat;
            critical = hitSpacePoint.y >= balance.onFoot.standHeight - cb.headZone;
            if (!IsServer || IsDown) return false;
            Vector3 from;
            if (attackerClientId == NoOne && _aiShotFrame == Time.frameCount) from = _aiShotFrom; // an AI officer's round
            else
            {
                var attacker = PlayerAvatar.Find(attackerClientId);
                from = attacker != null ? attacker.transform.position : transform.position - transform.forward;
            }
            return ServerHurt(critical ? damage * cb.headshotMultiplier : damage, attackerClientId, from);
        }
    }
}

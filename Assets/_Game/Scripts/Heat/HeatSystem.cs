using System;
using System.Collections.Generic;
using StealAndRun.AI;
using StealAndRun.Combat;
using StealAndRun.Loot;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Heat
{
    /// <summary>A witness call on the cops' map (GDD §5, §9.1): somewhere within <see cref="Radius"/> of
    /// <see cref="At"/>, the worst crime reported, shown until the network time <see cref="Until"/>.</summary>
    public struct WitnessReport : INetworkSerializeByMemcpy, IEquatable<WitnessReport>
    {
        public Vector3 At;
        public float Radius;
        public double Until;
        public byte Crime;

        public bool Equals(WitnessReport o) => At == o.At && Radius == o.Radius && Until == o.Until && Crime == o.Crime;
    }

    /// <summary>
    /// The only thing that changes heat (TECH §4). Server: crimes are reported here, and count when a cop
    /// witnesses them, a civilian phones them in (<see cref="ServerWitnessCall"/>), or an alarm reports them; every robber with heat is
    /// checked against every cop (player cops and AI officers, GDD §9.3) for a clear line of sight (Spotted) and, when nobody sees them (Hunted), cools
    /// down one level every 12 s × level. A bust or a new match clears it. A car a robber is Spotted in turns hot,
    /// and getting into a hot car in a cop's sight spots you again. A clean robber is exposed by a cop who sees
    /// their weapon or bag for a second, or finds bags in the trunk of the car they sit in. Lives on the match object.
    /// </summary>
    public sealed class HeatSystem : NetworkBehaviour
    {
        [SerializeField] Balance balance;

        static readonly RaycastHit[] s_hits = new RaycastHit[16];
        float _nextHotCheck, _nextReportSweep;

        // Server: every crime gets a number, so one that several witnesses (or a cop and a witness) report counts once.
        int _lastCrimeId;
        readonly HashSet<int> _counted = new HashSet<int>();
        NetworkList<WitnessReport> _reports;

        public static HeatSystem Instance { get; private set; }

        /// <summary>
        /// Server: a robber committed a crime that needs a witness - (robber, crime, crime id). Raised for every such
        /// crime, seen by a cop or not, before it counts; pedestrians who see it phone it in (GDD §9.1).
        /// </summary>
        public static event Action<PlayerAvatar, Crime, int> CrimeCommitted;

        /// <summary>Witness calls on the cops' map, on every machine. Some may have run out: compare
        /// <see cref="WitnessReport.Until"/> with the network time.</summary>
        public NetworkList<WitnessReport> WitnessReports => _reports;

        void Awake()
        {
            _reports = new NetworkList<WitnessReport>(null, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        }

        /// <summary>A player's heat level; 0 for anyone without heat (or no heat on them at all).</summary>
        public static int LevelOf(PlayerAvatar who) => who != null && who.Heat != null ? who.Heat.Level : 0;

        /// <summary>A player a cop can see right now.</summary>
        public static bool IsSpotted(PlayerAvatar who) => who != null && who.Heat != null && who.Heat.Spotted;

        public override void OnNetworkSpawn()
        {
            Instance = this;
            if (!IsServer) return;
            RobberyTarget.RobberAlarmed += OnRobberAlarmed;
            MatchManager.Busted += OnBusted;
            MatchManager.PhaseChanged += OnPhaseChanged;
            WeaponHandler.ShotFired += OnShotFired;
            PlayerHealth.Shot += OnShot;
            PlayerHealth.WentDown += OnWentDown;
            PlayerHealth.RunOver += OnRunOver;
            Pedestrian.RunOver += OnCivilianRunOver;
            PoliceUnit.Shot += OnOfficerShot;
            PoliceUnit.WentDown += OnOfficerDown;
            PoliceUnit.RunOver += OnOfficerRunOver;
            Vehicle.Entered += OnEntered;
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this) Instance = null;
            RobberyTarget.RobberAlarmed -= OnRobberAlarmed;
            MatchManager.Busted -= OnBusted;
            MatchManager.PhaseChanged -= OnPhaseChanged;
            WeaponHandler.ShotFired -= OnShotFired;
            PlayerHealth.Shot -= OnShot;
            PlayerHealth.WentDown -= OnWentDown;
            PlayerHealth.RunOver -= OnRunOver;
            Pedestrian.RunOver -= OnCivilianRunOver;
            PoliceUnit.Shot -= OnOfficerShot;
            PoliceUnit.WentDown -= OnOfficerDown;
            PoliceUnit.RunOver -= OnOfficerRunOver;
            Vehicle.Entered -= OnEntered;
        }

        // ------------------------------------------------------------ crimes

        /// <summary>
        /// Server: <paramref name="robber"/> committed <paramref name="crime"/> at <paramref name="position"/>.
        /// <paramref name="witness"/> is a cop who saw it for themself (the officer who was shot, downed or run over);
        /// otherwise it counts only if some cop can see the robber now. Returns whether it counted.
        /// </summary>
        public bool ServerReportCrime(PlayerAvatar robber, Crime crime, Vector3 position, int tier = 1, PlayerAvatar witness = null)
        {
            int id = 0;
            return Report(robber, crime, position, tier, witness, false, ref id);
        }

        /// <summary>
        /// Server: <paramref name="robber"/> committed <paramref name="crime"/> at <paramref name="position"/> against an
        /// AI officer (shot, downed or ran it over). The officer saw it for itself, so it counts even with no player cop
        /// around (GDD §9.3). Returns whether it counted.
        /// </summary>
        public bool ServerReportCrimeOnOfficer(PlayerAvatar robber, Crime crime, Vector3 position)
        {
            int id = 0;
            return Report(robber, crime, position, 1, null, true, ref id);
        }

        /// <summary>
        /// Server: a crime that goes on while the robber stays at it (stealing a car while its alarm rings). Pass
        /// <paramref name="id"/> 0 the first time and the same number after: whoever sees it each time may report it
        /// (a cop at once, a civilian by phone), and it counts once. Returns whether it counted this time.
        /// </summary>
        public bool ServerReportOngoingCrime(PlayerAvatar robber, Crime crime, Vector3 position, ref int id) =>
            Report(robber, crime, position, 1, null, false, ref id);

        bool Report(PlayerAvatar robber, Crime crime, Vector3 position, int tier, PlayerAvatar witness, bool officerSaw, ref int id)
        {
            if (!IsServer || robber == null || robber.Heat == null || robber.Match.Team != Team.Robbers) return false;
            if (HeatMath.NeedsWitness(crime))
            {
                if (id == 0) id = ++_lastCrimeId;
                CrimeCommitted?.Invoke(robber, crime, id);
                if (!HeatMath.CountsOnce(id, _counted, Witnessed(robber, witness, officerSaw))) return false;
            }
            int before = robber.Heat.Level;
            int level = HeatMath.AfterCrime(before, crime, tier, balance.heat);
            if (level != before) Debug.Log($"[Heat] {robber.PlayerName.Value}: {crime} -> heat {level}");
            ServerSetLevel(robber, level, position);
            return true;
        }

        /// <summary>
        /// Server: a civilian's call about <paramref name="robber"/> went through (GDD §9.1). Its crimes count, except
        /// any already counted; the robber's last known position becomes <paramref name="lastSeen"/>, and the cops'
        /// map shows the call around <paramref name="witnessAt"/> for a while. Returns whether it was taken: never about a
        /// busted robber, who comes back with heat 0 (GDD §4.5; the witness drops such a call itself, this is a backstop).
        /// </summary>
        public bool ServerWitnessCall(PlayerAvatar robber, IReadOnlyList<ReportedCrime> crimes, Vector3 lastSeen, Vector3 witnessAt)
        {
            if (!IsServer || robber == null || robber.Heat == null || robber.Match.Team != Team.Robbers || crimes.Count == 0) return false;
            if (robber.Health != null && robber.Health.IsBusted)
            {
                Debug.Log($"[Heat] witness call about {robber.PlayerName.Value} not taken: busted");
                return false;
            }
            var c = balance.civilians;
            int before = robber.Heat.Level;
            int level = Witness.AfterCall(before, crimes, _counted, balance.heat, out var worst);
            Debug.Log($"[Heat] witness call: {robber.PlayerName.Value}, {worst} ({crimes.Count} seen) -> heat {level}");
            ServerSetLevel(robber, level, lastSeen);
            _reports.Add(new WitnessReport
            {
                At = witnessAt,
                Radius = c.witnessRange,
                Until = NetworkManager.ServerTime.Time + c.callMarkerSeconds,
                Crime = (byte)worst,
            });
            return true;
        }

        /// <summary>A cop saw it: an AI officer it was done to, the player cop it was done to, or any cop who sees the robber now.</summary>
        bool Witnessed(PlayerAvatar robber, PlayerAvatar witness, bool officerSaw) =>
            officerSaw || (witness != null && witness != robber && witness.Match.Team == Team.Cops) || AnyCopSees(robber, balance.heat.spotRange);

        static PlayerAvatar Robber(ulong clientId)
        {
            if (clientId == PlayerHealth.NoOne) return null;
            var avatar = PlayerAvatar.Find(clientId);
            return avatar != null && avatar.Match.Team == Team.Robbers ? avatar : null;
        }

        static bool IsCop(PlayerHealth victim) => victim != null && victim.Avatar.Match.Team == Team.Cops;

        void OnShotFired(WeaponHandler weapons, WeaponDef weapon)
        {
            var shooter = weapons.Avatar;
            if (shooter != null) ServerReportCrime(shooter, Crime.FiredGun, shooter.transform.position);
        }

        void OnShot(PlayerHealth victim, ulong shooterId)
        {
            var shooter = Robber(shooterId);
            if (shooter != null && IsCop(victim)) ServerReportCrime(shooter, Crime.ShotAtPolice, shooter.transform.position, witness: victim.Avatar);
        }

        void OnWentDown(PlayerHealth victim, ulong attackerId)
        {
            var attacker = Robber(attackerId);
            if (attacker != null && IsCop(victim)) ServerReportCrime(attacker, Crime.DownedOfficer, attacker.transform.position, witness: victim.Avatar);
        }

        void OnRunOver(PlayerHealth victim, ulong driverId)
        {
            var driver = Robber(driverId);
            if (driver != null && victim.Avatar != driver)
                ServerReportCrime(driver, Crime.HitAndRun, driver.transform.position, witness: IsCop(victim) ? victim.Avatar : null);
        }

        /// <summary>Running a civilian down is a hit-and-run too; a cop has to see it (GDD §4.3).</summary>
        void OnCivilianRunOver(Pedestrian civilian, ulong driverId)
        {
            var driver = Robber(driverId);
            if (driver != null) ServerReportCrime(driver, Crime.HitAndRun, driver.transform.position);
        }

        // An AI officer who is shot, downed or run over saw it happen, as a player cop would (GDD §9.3).

        void OnOfficerShot(PoliceUnit officer, ulong shooterId)
        {
            var shooter = Robber(shooterId);
            if (shooter != null) ServerReportCrimeOnOfficer(shooter, Crime.ShotAtPolice, shooter.transform.position);
        }

        void OnOfficerDown(PoliceUnit officer, ulong attackerId)
        {
            var attacker = Robber(attackerId);
            if (attacker != null) ServerReportCrimeOnOfficer(attacker, Crime.DownedOfficer, attacker.transform.position);
        }

        void OnOfficerRunOver(PoliceUnit officer, ulong driverId)
        {
            var driver = Robber(driverId);
            if (driver != null) ServerReportCrimeOnOfficer(driver, Crime.HitAndRun, driver.transform.position);
        }

        /// <summary>
        /// Server: set a robber's heat (crimes, and tests). Raising it restarts the current step down. If no cop sees
        /// them, the crime gives them away: the search circle moves to <paramref name="lastKnown"/> at full size.
        /// </summary>
        public void ServerSetLevel(PlayerAvatar robber, int level, Vector3 lastKnown)
        {
            if (!IsServer || robber == null || robber.Heat == null) return;
            var heat = robber.Heat;
            level = Mathf.Clamp(level, 0, balance.heat.maxHeat);
            bool raised = level > heat.Level;
            if (level == 0) { ServerClear(robber); return; }
            if (raised) heat.StepProgress = 0f;
            bool spotted = heat.Spotted;
            heat.ServerWrite(level, spotted, spotted ? robber.transform.position : lastKnown);
            if (!spotted) heat.ServerStartCooling(HeatMath.SecondsToCool(level, heat.StepProgress, balance.heat.stepSecondsPerLevel));
            heat.NextSpotCheck = 0f; // look straight away
        }

        /// <summary>
        /// Server: <paramref name="robber"/> changed clothes at the Safehouse (GDD §4.3, §8.3): all heat gone. Not while
        /// Spotted, nor with a cop looking on: then nothing changes and this returns false.
        /// </summary>
        public bool ServerChangeClothes(PlayerAvatar robber)
        {
            if (!IsServer || robber == null || robber.Heat == null || robber.Match.Team != Team.Robbers) return false;
            if (robber.Heat.Spotted || AnyCopSees(robber, balance.heat.spotRange)) return false;
            int was = robber.Heat.Level;
            ServerClear(robber);
            Debug.Log($"[Heat] {robber.PlayerName.Value} changed clothes at the Safehouse: heat {was} -> 0");
            return true;
        }

        /// <summary>
        /// Server: <paramref name="car"/> was resprayed at a garage (GDD §8.2): it is no longer hot, and everyone sitting
        /// in it, and <paramref name="payer"/>, loses <paramref name="drop"/> heat.
        /// </summary>
        public void ServerRespray(Vehicle car, PlayerAvatar payer, int drop)
        {
            if (!IsServer || car == null) return;
            car.ServerWriteHot(false, false);
            foreach (var robber in PlayerAvatar.All)
            {
                if (robber == null || robber.Heat == null || robber.Match.Team != Team.Robbers) continue;
                if (robber != payer && robber.CurrentVehicle != car) continue;
                int was = robber.Heat.Level;
                if (was <= 0) continue;
                ServerSetLevel(robber, was - drop, robber.Heat.LastKnown);
                Debug.Log($"[Heat] {robber.PlayerName.Value}: respray, heat {was} -> {robber.Heat.Level}");
            }
        }

        /// <summary>Server: clean again (busted, or a new match).</summary>
        public void ServerClear(PlayerAvatar who)
        {
            if (!IsServer || who == null || who.Heat == null) return;
            who.Heat.StepProgress = 0f;
            who.Heat.EvidenceSince = -1f;
            who.Heat.ServerWrite(0, false, who.Heat.LastKnown);
            who.Heat.ServerStartCooling(0f);
        }

        void OnRobberAlarmed(RobberyTarget target, PlayerAvatar robber) =>
            ServerReportCrime(robber, Crime.RobberyAlarm, target.transform.position, target.Def.tier);

        void OnBusted(MatchPlayer robber, MatchPlayer cop) => ServerClear(robber.Avatar);

        void OnPhaseChanged(MatchPhase phase)
        {
            if (phase != MatchPhase.Prep && phase != MatchPhase.Lobby) return;
            _reports.Clear();
            _counted.Clear();
            foreach (var avatar in PlayerAvatar.All) ServerClear(avatar);
            foreach (var car in Vehicle.All) car.ServerWriteHot(false, false);
        }

        // ------------------------------------------------------------ hot cars

        /// <summary>Server: <paramref name="car"/> is hot from now on (a robber was Spotted in it).</summary>
        public void ServerMakeHot(Vehicle car)
        {
            if (!IsServer || car == null || car.Hot) return;
            car.ServerWriteHot(true, AnyCopSees(car, balance.heat.spotRange));
            Debug.Log($"[Heat] {car.Def.displayName} is hot");
        }

        /// <summary>Getting back into a hot car while a cop sees it spots you again (heat at least 1).</summary>
        void OnEntered(Vehicle car, PlayerAvatar who)
        {
            if (!car.Hot || who.Match.Team != Team.Robbers || who.Heat == null) return;
            if (!AnyCopSees(car, balance.heat.spotRange)) return;
            Expose(who, balance.heat.hotVehicleHeat, $"got into the hot {car.Def.displayName} in sight of a cop");
        }

        /// <summary>A cop has found out who this robber is: heat at least <paramref name="atLeast"/>, and Spotted.</summary>
        void Expose(PlayerAvatar robber, int atLeast, string how)
        {
            var rules = balance.heat;
            var heat = robber.Heat;
            int level = HeatMath.AtLeast(heat.Level, atLeast, rules.maxHeat);
            heat.StepProgress = 0f;
            heat.EvidenceSince = -1f;
            heat.ServerWrite(level, true, robber.transform.position);
            heat.NextSpotCheck = Time.time + rules.spotCheckSeconds;
            Debug.Log($"[Heat] {robber.PlayerName.Value} {how} -> heat {level}, Spotted");
        }

        // ------------------------------------------------------------ exposing clean robbers

        /// <summary>A weapon out or a bag on the back gives a robber away (GDD §5: see the evidence).</summary>
        public static bool ShowsEvidence(PlayerAvatar who) =>
            who.Carry.IsCarrying || (who.Weapons != null && who.Weapons.Equipped != null);

        /// <summary>Server: a clean robber a cop has seen with the evidence for long enough is spotted.</summary>
        void CheckEvidence(PlayerAvatar robber, Balance.HeatRules rules)
        {
            var heat = robber.Heat;
            if (Time.time < heat.NextSpotCheck) return;
            heat.NextSpotCheck = Time.time + rules.spotCheckSeconds;
            if (!ShowsEvidence(robber) || !AnyCopSees(robber, rules.spotRange)) { heat.EvidenceSince = -1f; return; }
            if (heat.EvidenceSince < 0f) heat.EvidenceSince = Time.time;
            else if (Time.time - heat.EvidenceSince >= rules.evidenceSeconds)
                Expose(robber, rules.evidenceHeat, robber.Carry.IsCarrying ? "was seen by a cop with a bag on their back" : "was seen by a cop with a weapon out");
        }

        /// <summary>
        /// Server: <paramref name="cop"/> searched <paramref name="car"/>'s trunk and found <paramref name="bags"/> bags.
        /// Any at all, and every robber in the car gets heat at least 3 (GDD §5: search a trunk).
        /// </summary>
        public void ServerTrunkSearched(Vehicle car, PlayerAvatar cop, int bags)
        {
            if (!IsServer || car == null) return;
            Debug.Log($"[Heat] {cop.PlayerName.Value} searched the {car.Def.displayName}'s trunk: {bags} bag(s)");
            if (bags <= 0) return;
            for (int seat = 0; seat < car.SeatCount; seat++)
            {
                ulong id = car.Occupant(seat);
                if (id == Vehicle.EmptySeat) continue;
                var occupant = PlayerAvatar.Find(id);
                if (occupant != null && occupant.Heat != null && occupant.Match.Team == Team.Robbers)
                    Expose(occupant, balance.heat.searchHeat, $"was in the {car.Def.displayName} with bags in the trunk");
            }
        }

        /// <summary>Whether a cop sees each hot car, and where they last did.</summary>
        void CheckHotCars(float range)
        {
            foreach (var car in Vehicle.All)
                if (car.Hot) car.ServerWriteHot(true, AnyCopSees(car, range));
        }

        // ------------------------------------------------------------ seen or hidden

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            var rules = balance.heat;
            if (Time.time >= _nextHotCheck)
            {
                _nextHotCheck = Time.time + rules.spotCheckSeconds;
                CheckHotCars(rules.spotRange);
            }
            if (Time.time >= _nextReportSweep)
            {
                _nextReportSweep = Time.time + 1f;
                double now = NetworkManager.ServerTime.Time;
                for (int i = _reports.Count - 1; i >= 0; i--)
                    if (_reports[i].Until <= now) _reports.RemoveAt(i);
            }
            foreach (var robber in PlayerAvatar.All)
            {
                var heat = robber.Heat;
                if (heat == null) continue;
                if (heat.Level <= 0)
                {
                    if (robber.Match.Team == Team.Robbers) CheckEvidence(robber, rules);
                    continue;
                }

                bool spotted = heat.Spotted;
                if (Time.time >= heat.NextSpotCheck)
                {
                    heat.NextSpotCheck = Time.time + rules.spotCheckSeconds;
                    spotted = AnyCopSees(robber, rules.spotRange);
                }

                int level = heat.Level;
                if (spotted)
                {
                    heat.StepProgress = 0f; // being seen resets the current step
                    heat.ServerWrite(level, true, robber.transform.position);
                    if (robber.CurrentVehicle != null) ServerMakeHot(robber.CurrentVehicle);
                    continue;
                }
                if (heat.Spotted) // lost them just now: the trail starts going cold from here
                {
                    heat.ServerWrite(level, false, heat.LastKnown);
                    heat.ServerStartCooling(HeatMath.SecondsToCool(level, 0f, rules.stepSecondsPerLevel));
                }

                float progress = heat.StepProgress;
                HeatMath.Cool(ref level, ref progress, Time.deltaTime, rules.stepSecondsPerLevel);
                heat.StepProgress = progress;
                if (level != heat.Level)
                {
                    Debug.Log($"[Heat] {robber.PlayerName.Value} cooled to heat {level}");
                    if (level == 0) ServerClear(robber);
                    else heat.ServerWrite(level, false, heat.LastKnown);
                }
            }
        }

        /// <summary>
        /// Any cop who is up, within range, with nothing solid between their eyes and the robber's. AI officers who are
        /// not down count as cops (GDD §9.3).
        /// </summary>
        static bool AnyCopSees(PlayerAvatar robber, float range)
        {
            foreach (var cop in PlayerAvatar.All)
            {
                if (cop == robber || cop.Match.Team != Team.Cops) continue;
                if (cop.Health.IsDowned || cop.Health.IsBusted) continue;
                if (LineOfSight(cop, robber, range)) return true;
            }
            foreach (var officer in PoliceUnit.All)
                if (officer != null && officer.CanSee && LineOfSight(officer.EyePosition, robber, range)) return true;
            return false;
        }

        /// <summary>
        /// Any cop who is up, within range, with nothing solid between their eyes and the middle of the car. AI officers
        /// who are not down count as cops (GDD §9.3).
        /// </summary>
        static bool AnyCopSees(Vehicle car, float range)
        {
            foreach (var cop in PlayerAvatar.All)
            {
                if (cop.Match.Team != Team.Cops || cop.Health.IsDowned || cop.Health.IsBusted) continue;
                if (ClearLine(cop.EyePosition, car.Centre, range, cop.CurrentVehicle, car)) return true;
            }
            foreach (var officer in PoliceUnit.All)
                if (officer != null && officer.CanSee && ClearLine(officer.EyePosition, car.Centre, range, null, car)) return true;
            return false;
        }

        /// <summary>Nothing solid between <paramref name="from"/> and <paramref name="to"/>, which are within <paramref name="range"/> (a bag in plain view, say).</summary>
        public static bool ClearView(Vector3 from, Vector3 to, float range) => ClearLine(from, to, range, null, null);

        /// <summary>From <paramref name="eye"/> (an AI officer's, say), nothing solid but the car itself before the middle of <paramref name="car"/>, within <paramref name="range"/>.</summary>
        public static bool CanSeeCar(Vector3 eye, Vehicle car, float range) => ClearLine(eye, car.Centre, range, null, car);

        /// <summary>A clear line from <paramref name="from"/>'s eyes to <paramref name="to"/>'s within <paramref name="range"/>.
        /// The cars the two of them sit in do not block it (you can see out of your car and into theirs).</summary>
        public static bool LineOfSight(PlayerAvatar from, PlayerAvatar to, float range) =>
            ClearLine(from.EyePosition, to.EyePosition, range, from.CurrentVehicle, to.CurrentVehicle);

        /// <summary>A clear line from <paramref name="eye"/> (a civilian's, say) to <paramref name="to"/>'s eyes within
        /// <paramref name="range"/>. The car they sit in does not block it.</summary>
        public static bool LineOfSight(Vector3 eye, PlayerAvatar to, float range) =>
            ClearLine(eye, to.EyePosition, range, null, to.CurrentVehicle);

        /// <summary>Nothing solid between <paramref name="a"/> and <paramref name="b"/> but the two cars named.</summary>
        static bool ClearLine(Vector3 a, Vector3 b, float range, Vehicle ignoreA, Vehicle ignoreB)
        {
            Vector3 delta = b - a;
            float distance = delta.magnitude;
            if (distance > range) return false;
            if (distance < 0.01f) return true;
            int count = Physics.RaycastNonAlloc(a, delta / distance, s_hits, distance, Layers.SolidMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var vehicle = s_hits[i].collider.GetComponentInParent<Vehicle>();
                if (vehicle != null && (vehicle == ignoreA || vehicle == ignoreB)) continue;
                return false;
            }
            return true;
        }
    }
}

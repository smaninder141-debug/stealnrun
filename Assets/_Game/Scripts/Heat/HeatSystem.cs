using StealAndRun.Combat;
using StealAndRun.Loot;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Heat
{
    /// <summary>
    /// The only thing that changes heat (TECH §4). Server: crimes are reported here, and count only when a cop
    /// witnesses them (civilian witnesses arrive in M7) or an alarm reports them; every robber with heat is
    /// checked against every cop for a clear line of sight (Spotted) and, when nobody sees them (Hunted), cools
    /// down one level every 12 s × level. A bust or a new match clears it. A car a robber is Spotted in turns hot,
    /// and getting into a hot car in a cop's sight spots you again. Lives on the match object.
    /// </summary>
    public sealed class HeatSystem : NetworkBehaviour
    {
        [SerializeField] Balance balance;

        static readonly RaycastHit[] s_hits = new RaycastHit[16];
        float _nextHotCheck;

        public static HeatSystem Instance { get; private set; }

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
            if (!IsServer || robber == null || robber.Heat == null || robber.Match.Team != Team.Robbers) return false;
            if (HeatMath.NeedsWitness(crime) && !Witnessed(robber, witness)) return false;
            int before = robber.Heat.Level;
            int level = HeatMath.AfterCrime(before, crime, tier, balance.heat);
            if (level != before) Debug.Log($"[Heat] {robber.PlayerName.Value}: {crime} -> heat {level}");
            ServerSetLevel(robber, level, position);
            return true;
        }

        bool Witnessed(PlayerAvatar robber, PlayerAvatar witness) =>
            (witness != null && witness != robber && witness.Match.Team == Team.Cops) || AnyCopSees(robber, balance.heat.spotRange);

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

        /// <summary>Server: clean again (busted, or a new match).</summary>
        public void ServerClear(PlayerAvatar who)
        {
            if (!IsServer || who == null || who.Heat == null) return;
            who.Heat.StepProgress = 0f;
            who.Heat.ServerWrite(0, false, who.Heat.LastKnown);
            who.Heat.ServerStartCooling(0f);
        }

        void OnRobberAlarmed(RobberyTarget target, PlayerAvatar robber) =>
            ServerReportCrime(robber, Crime.RobberyAlarm, target.transform.position, target.Def.tier);

        void OnBusted(MatchPlayer robber, MatchPlayer cop) => ServerClear(robber.Avatar);

        void OnPhaseChanged(MatchPhase phase)
        {
            if (phase != MatchPhase.Prep && phase != MatchPhase.Lobby) return;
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
            var rules = balance.heat;
            if (!AnyCopSees(car, rules.spotRange)) return;
            var heat = who.Heat;
            int level = HeatMath.AtLeast(heat.Level, rules.hotVehicleHeat, rules.maxHeat);
            heat.StepProgress = 0f;
            heat.ServerWrite(level, true, who.transform.position);
            heat.NextSpotCheck = Time.time + rules.spotCheckSeconds;
            Debug.Log($"[Heat] {who.PlayerName.Value} got into the hot {car.Def.displayName} in sight of a cop -> heat {level}, Spotted");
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
            foreach (var robber in PlayerAvatar.All)
            {
                var heat = robber.Heat;
                if (heat == null || heat.Level <= 0) continue;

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

        /// <summary>Any cop who is up, within range, with nothing solid between their eyes and the robber's.</summary>
        static bool AnyCopSees(PlayerAvatar robber, float range)
        {
            foreach (var cop in PlayerAvatar.All)
            {
                if (cop == robber || cop.Match.Team != Team.Cops) continue;
                if (cop.Health.IsDowned || cop.Health.IsBusted) continue;
                if (LineOfSight(cop, robber, range)) return true;
            }
            return false;
        }

        /// <summary>Any cop who is up, within range, with nothing solid between their eyes and the middle of the car.</summary>
        static bool AnyCopSees(Vehicle car, float range)
        {
            foreach (var cop in PlayerAvatar.All)
            {
                if (cop.Match.Team != Team.Cops || cop.Health.IsDowned || cop.Health.IsBusted) continue;
                if (ClearLine(cop.EyePosition, car.Centre, range, cop.CurrentVehicle, car)) return true;
            }
            return false;
        }

        /// <summary>A clear line from <paramref name="from"/>'s eyes to <paramref name="to"/>'s within <paramref name="range"/>.
        /// The cars the two of them sit in do not block it (you can see out of your car and into theirs).</summary>
        public static bool LineOfSight(PlayerAvatar from, PlayerAvatar to, float range) =>
            ClearLine(from.EyePosition, to.EyePosition, range, from.CurrentVehicle, to.CurrentVehicle);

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

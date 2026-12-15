using StealAndRun.Loot;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Heat
{
    /// <summary>What a robber did that the city noticed (GDD §4.3). The rest of the table arrives in M6.1.</summary>
    public enum Crime : byte
    {
        /// <summary>A robbery alarm tripped on a target this robber worked.</summary>
        RobberyAlarm,
    }

    /// <summary>
    /// The only thing that changes heat (TECH §4). Server: crimes are reported here; every robber with heat is
    /// checked against every cop for a clear line of sight (Spotted) and, when nobody sees them (Hunted), cools
    /// down one level every 12 s × level. A bust or a new match clears it. Lives on the match object.
    /// </summary>
    public sealed class HeatSystem : NetworkBehaviour
    {
        [SerializeField] Balance balance;

        static readonly RaycastHit[] s_hits = new RaycastHit[16];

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
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this) Instance = null;
            RobberyTarget.RobberAlarmed -= OnRobberAlarmed;
            MatchManager.Busted -= OnBusted;
            MatchManager.PhaseChanged -= OnPhaseChanged;
        }

        // ------------------------------------------------------------ crimes

        /// <summary>Server: <paramref name="robber"/> committed <paramref name="crime"/> at <paramref name="position"/>.</summary>
        public void ServerReportCrime(PlayerAvatar robber, Crime crime, Vector3 position, int tier = 1)
        {
            if (!IsServer || robber == null || robber.Heat == null || robber.Match.Team != Team.Robbers) return;
            var rules = balance.heat;
            int level = robber.Heat.Level;
            switch (crime)
            {
                case Crime.RobberyAlarm:
                    level = HeatMath.AtLeast(level, HeatMath.AlarmHeat(tier, rules.alarmHeatByTier), rules.maxHeat);
                    break;
            }
            Debug.Log($"[Heat] {robber.PlayerName.Value}: {crime} (tier {tier}) -> heat {level}");
            ServerSetLevel(robber, level, position);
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
        }

        // ------------------------------------------------------------ seen or hidden

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            var rules = balance.heat;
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

        /// <summary>A clear line from <paramref name="from"/>'s eyes to <paramref name="to"/>'s within <paramref name="range"/>.
        /// The cars the two of them sit in do not block it (you can see out of your car and into theirs).</summary>
        public static bool LineOfSight(PlayerAvatar from, PlayerAvatar to, float range)
        {
            Vector3 a = from.EyePosition, b = to.EyePosition;
            Vector3 delta = b - a;
            float distance = delta.magnitude;
            if (distance > range) return false;
            if (distance < 0.01f) return true;
            int count = Physics.RaycastNonAlloc(a, delta / distance, s_hits, distance, Layers.SolidMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var vehicle = s_hits[i].collider.GetComponentInParent<Vehicle>();
                if (vehicle != null && (vehicle == from.CurrentVehicle || vehicle == to.CurrentVehicle)) continue;
                return false;
            }
            return true;
        }
    }
}

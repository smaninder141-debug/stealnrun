using System;
using StealAndRun.AI;
using StealAndRun.Heat;
using StealAndRun.Loot;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Match
{
    /// <summary>
    /// The only owner of match state (TECH §6.1): phase, clock, Crew Take, wallets and winner. Runs on the server; everyone
    /// else reads. One exists per session, spawned by the ConnectionManager when hosting starts.
    ///
    /// Lobby → Prep → Play → Results → Lobby (GDD §3.1). Until the real menu arrives (milestone 12) the
    /// lobby doubles as a warm-up: players can already move around the scene.
    /// </summary>
    public sealed class MatchManager : NetworkBehaviour
    {
        [SerializeField] Balance balance;

        readonly NetworkVariable<MatchPhase> _phase = new NetworkVariable<MatchPhase>(MatchPhase.Lobby);
        readonly NetworkVariable<double> _phaseEndsAt = new NetworkVariable<double>(0);
        readonly NetworkVariable<Team> _winner = new NetworkVariable<Team>(Team.None);
        readonly NetworkVariable<int> _matchNumber = new NetworkVariable<int>(0);
        readonly NetworkVariable<TimeOfDay> _timeOfDay = new NetworkVariable<TimeOfDay>(TimeOfDay.Day);
        readonly NetworkVariable<int> _crewTake = new NetworkVariable<int>(0);
        readonly NetworkVariable<int> _takeTarget = new NetworkVariable<int>(0);
        readonly NetworkVariable<int> _budget = new NetworkVariable<int>(0);

        bool _rosterDirty;

        public static MatchManager Instance { get; private set; }
        /// <summary>Every machine: the phase just changed.</summary>
        public static event Action<MatchPhase> PhaseChanged;
        /// <summary>Server: (robber, arresting cop, or null when they simply ran out of time or an AI officer cuffed them).</summary>
        public static event Action<MatchPlayer, MatchPlayer> Busted;

        public MatchPhase Phase => _phase.Value;
        public Balance Balance => balance;
        public Team Winner => _winner.Value;
        /// <summary>What the robbers have fenced this match, less bail (GDD §3.3).</summary>
        public int CrewTake => _crewTake.Value;
        /// <summary>The Crew Take that wins it for the robbers; set when the match starts.</summary>
        public int TakeTarget => _takeTarget.Value;
        /// <summary>The cops' shared money from arrests and recovered loot (GDD §3.4, §5).</summary>
        public int DepartmentBudget => _budget.Value;
        /// <summary>Fences deal only while the match is being played.</summary>
        public static bool FencesOpenNow => PlayingNow;
        /// <summary>A match is being played (or there is no match object: plain test scenes). Money counts only now.</summary>
        public static bool PlayingNow => Instance == null || Instance.Phase == MatchPhase.Play;
        /// <summary>How many matches have started in this session.</summary>
        public int MatchNumber => _matchNumber.Value;
        /// <summary>This match's light (GDD §12): picked by the server at Prep, the same for everyone; no change of rules.</summary>
        public TimeOfDay TimeOfDay => _timeOfDay.Value;

        /// <summary>Server, tests and dev tools: set this match's light.</summary>
        public void ServerSetTimeOfDay(TimeOfDay time)
        {
            if (IsServer) _timeOfDay.Value = time;
        }
        public float SecondsLeft => Phase == MatchPhase.Lobby || !IsSpawned ? 0f
            : Mathf.Max(0f, (float)(_phaseEndsAt.Value - NetworkManager.ServerTime.Time));
        /// <summary>Guns, tasers and cuffs work in the warm-up and during play, not in Prep or Results.</summary>
        public bool CombatAllowed => Phase == MatchPhase.Lobby || Phase == MatchPhase.Play;
        public bool CanStart => Phase == MatchPhase.Lobby
            && TeamMath.CanStart(MatchPlayer.All.Count, TeamManager.ReadyCount(), balance.match.minPlayers);

        /// <summary>True when there is no match object (plain test scenes) or combat is currently allowed.</summary>
        public static bool CombatAllowedNow => Instance == null || Instance.CombatAllowed;

        public override void OnNetworkSpawn()
        {
            Instance = this;
            _phase.OnValueChanged += OnPhaseChanged;
            if (!IsServer) return;
            MatchPlayer.RosterChanged += OnRosterChanged;
            PlayerHealth.WentDown += OnWentDown;
            PlayerHealth.Damaged += OnDamaged;
            PlayerHealth.Stunned += OnHarmed;
            Pedestrian.Hurt += OnCivilianHurt;
            PoliceUnit.WentDown += OnOfficerDown;
            _rosterDirty = true;
        }

        public override void OnNetworkDespawn()
        {
            _phase.OnValueChanged -= OnPhaseChanged;
            MatchPlayer.RosterChanged -= OnRosterChanged;
            PlayerHealth.WentDown -= OnWentDown;
            PlayerHealth.Damaged -= OnDamaged;
            PlayerHealth.Stunned -= OnHarmed;
            Pedestrian.Hurt -= OnCivilianHurt;
            PoliceUnit.WentDown -= OnOfficerDown;
            if (Instance == this) Instance = null;
        }

        void OnPhaseChanged(MatchPhase previous, MatchPhase current)
        {
            Debug.Log($"[Match] {previous} -> {current}");
            PhaseChanged?.Invoke(current);
        }

        void OnRosterChanged() => _rosterDirty = true;

        /// <summary>Server: a player's wish changed.</summary>
        public void ServerRosterChanged() => _rosterDirty = true;

        void Update()
        {
            if (!IsSpawned || !IsServer) return;

            if (_rosterDirty)
            {
                _rosterDirty = false;
                // Teams follow the line-up while people can still come and go; a running match keeps its teams.
                if (Phase == MatchPhase.Lobby) TeamManager.AssignTeams(MatchPlayer.All, balance.match.copsByPlayerCount);
            }

            if (Phase != MatchPhase.Lobby && NetworkManager.ServerTime.Time >= _phaseEndsAt.Value)
                ServerEnter(TeamMath.Next(Phase));
        }

        // ------------------------------------------------------------ requests

        /// <summary>The host starts the match once everyone is ready.</summary>
        [Rpc(SendTo.Server)]
        public void RequestStartRpc(RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != NetworkManager.ServerClientId) return;
            if (!CanStart) return;
            ServerEnter(MatchPhase.Prep);
        }

        // ------------------------------------------------------------ server

        /// <summary>Server, development and tests: end the current phase now.</summary>
        public void ServerSkipPhase()
        {
            if (!IsServer || Phase == MatchPhase.Lobby) return;
            ServerEnter(TeamMath.Next(Phase));
        }

        void ServerEnter(MatchPhase phase)
        {
            var m = balance.match;
            float seconds = phase == MatchPhase.Prep ? m.prepSeconds
                : phase == MatchPhase.Play ? m.playSeconds
                : phase == MatchPhase.Results ? m.resultsSeconds : 0f;
            _phaseEndsAt.Value = NetworkManager.ServerTime.Time + seconds;
            _phase.Value = phase;

            switch (phase)
            {
                case MatchPhase.Prep:
                    _matchNumber.Value++;
                    _timeOfDay.Value = (TimeOfDay)UnityEngine.Random.Range(0, 3);
                    _winner.Value = Team.None;
                    TeamManager.AssignTeams(MatchPlayer.All, m.copsByPlayerCount);
                    ServerDealOutfits();
                    foreach (var player in MatchPlayer.All) player.ServerResetScore();
                    _crewTake.Value = 0;
                    _budget.Value = 0;
                    _takeTarget.Value = MoneyMath.TakeTarget(CountRobbers(), balance.economy.takeTargetPerRobber);
                    ServerResetWorld();
                    break;

                case MatchPhase.Results:
                    if (_winner.Value == Team.None) _winner.Value = TeamMath.WinnerAtTimeUp();
                    break;

                case MatchPhase.Lobby:
                    foreach (var player in MatchPlayer.All) player.ServerSetReady(false);
                    ServerResetWorld();
                    _rosterDirty = true;
                    break;
            }
        }

        static int CountRobbers()
        {
            int robbers = 0;
            foreach (var player in MatchPlayer.All) if (player.Team == Team.Robbers) robbers++;
            return robbers;
        }

        /// <summary>
        /// Server, from a shop or garage: <paramref name="buyer"/> pays <paramref name="cost"/> from their wallet. False
        /// (and nothing changes) outside play or when they have less than that. The Crew Take is not touched: it counts
        /// what was fenced, not what is left (GDD §3.4).
        /// </summary>
        public bool ServerSpend(MatchPlayer buyer, int cost)
        {
            if (!IsServer || Phase != MatchPhase.Play || buyer == null || cost < 0 || buyer.Wallet < cost) return false;
            buyer.ServerSetWallet(buyer.Wallet - cost);
            return true;
        }

        /// <summary>Server, from the Station armory: the department pays <paramref name="cost"/> from its budget. False (and nothing changes) outside play or when the budget is less than that.</summary>
        public bool ServerSpendBudget(int cost)
        {
            if (!IsServer || Phase != MatchPhase.Play || cost < 0 || _budget.Value < cost) return false;
            _budget.Value -= cost;
            return true;
        }

        /// <summary>
        /// Server, from a fence: <paramref name="seller"/> sold a bag for <paramref name="payout"/>. It goes into
        /// their wallet and onto the Crew Take (GDD §3.4); reaching the target ends the match, robbers win.
        /// </summary>
        public void ServerFenced(MatchPlayer seller, int payout)
        {
            if (!IsServer || Phase != MatchPhase.Play || seller == null || payout <= 0) return;
            seller.ServerSetWallet(seller.Wallet + payout);
            seller.ServerAddFenced(payout);
            _crewTake.Value += payout;
            Debug.Log($"[Match] {seller.Avatar.PlayerName.Value} fenced ${payout:N0}: Crew Take ${CrewTake:N0} / ${TakeTarget:N0}");
            if (MoneyMath.RobbersWin(CrewTake, TakeTarget))
            {
                _winner.Value = Team.Robbers;
                ServerEnter(MatchPhase.Results);
            }
        }

        /// <summary>
        /// Server, from a bag: <paramref name="cop"/> recovered a bag worth <paramref name="value"/>. The department
        /// earns its share (GDD §4.2, §5).
        /// </summary>
        public void ServerRecovered(MatchPlayer cop, int value)
        {
            if (!IsServer || Phase != MatchPhase.Play || cop == null) return;
            int pay = MoneyMath.RecoverPay(value, balance.economy.recoverShare);
            _budget.Value += pay;
            cop.ServerAddRecovered();
            Debug.Log($"[Match] {cop.Avatar.PlayerName.Value} recovered a ${value:N0} bag: +${pay:N0}, budget ${DepartmentBudget:N0}");
        }

        /// <summary>
        /// Server, from a bag: AI <paramref name="officer"/> recovered a bag worth <paramref name="value"/>. The bag is
        /// gone, and nobody is paid: the department budget is the human cops' own (GDD §9.3).
        /// </summary>
        public void ServerRecoveredByOfficer(PoliceUnit officer, int value)
        {
            if (!IsServer || Phase != MatchPhase.Play || officer == null) return;
            Debug.Log($"[Match] {officer.OfficerName} recovered a ${value:N0} bag (AI: no pay)");
        }

        /// <summary>
        /// GDD §3.1, §9.2: every robber starts the match in an outfit from the civilians' pool, dealt so that as few
        /// robbers as possible share one. Nobody could see it in the Lobby (nobody is disguised there).
        /// </summary>
        void ServerDealOutfits()
        {
            var counts = new int[MatchPlayer.CountOutfits(null).Length];
            foreach (var player in MatchPlayer.All)
            {
                if (player.Team != Team.Robbers) continue;
                int outfit = OutfitMath.LeastWorn(counts, -1, UnityEngine.Random.value);
                if (outfit < 0) continue;
                player.ServerSetOutfit(outfit);
                counts[outfit]++;
            }
        }

        /// <summary>Cars back where they were parked, AI officers whole at the Station, every player whole and at their spawn point.</summary>
        void ServerResetWorld()
        {
            if (VehicleSpawner.Instance != null) VehicleSpawner.Instance.ServerRespawnAll();
            if (StealAndRun.AI.TrafficSpawner.Instance != null) StealAndRun.AI.TrafficSpawner.Instance.ServerRespawnAll();
            if (PoliceSpawner.Instance != null) PoliceSpawner.Instance.ServerRespawnAll();
            if (LootSpawner.Instance != null) LootSpawner.Instance.ServerRespawnAll();
            RobberyTarget.ServerRearmAll();
            Fence.ServerResetAll();
            foreach (var player in MatchPlayer.All)
            {
                player.Avatar.Health.ServerRespawn();
                player.Avatar.Weapons.ServerResetLoadout();
                player.Avatar.Weapons.ServerRefill();
            }
        }

        /// <summary>
        /// Where a player appears now: the shared ring in the lobby, otherwise their team's base
        /// (Safehouse or Station, GDD §8.3).
        /// </summary>
        public void SpawnFor(MatchPlayer player, out Vector3 position, out Quaternion rotation)
        {
            var points = SpawnPoints.Instance;
            if (points == null)
            {
                position = player.transform.position;
                rotation = player.transform.rotation;
                return;
            }
            if (Phase == MatchPhase.Lobby || player.Team == Team.None)
                points.Get(Team.None, (int)player.OwnerClientId, out position, out rotation);
            else
                points.Get(player.Team, player.IndexInTeam(), out position, out rotation);
        }

        /// <summary>
        /// Server: a downed player was cuffed by <paramref name="copClientId"/>, or by AI <paramref name="officer"/>, or
        /// nobody came in time (<see cref="PlayerHealth.NoOne"/> and no officer). Robbers are busted; cops go back to the
        /// Station (GDD §4.5, §5). An AI arrest busts a robber like any other, but no player is credited and the
        /// department earns no arrest pay (GDD §9.3).
        /// </summary>
        public void ServerPlayerOut(PlayerHealth victim, ulong copClientId, PoliceUnit officer = null)
        {
            if (!IsServer) return;
            var player = victim.Avatar.Match;
            if (player.Team != Team.Robbers)
            {
                victim.ServerRespawn();
                return;
            }

            MatchPlayer cop = null;
            if (officer == null && copClientId != PlayerHealth.NoOne)
            {
                var copAvatar = PlayerAvatar.Find(copClientId);
                if (copAvatar != null) cop = copAvatar.Match;
            }
            player.ServerAddBusted();
            if (cop != null) cop.ServerAddArrest();
            // Bail off the Crew Take, 30 % of the wallet, and arrest pay to the department (GDD §3.3, §4.5, §5).
            int heat = HeatSystem.LevelOf(victim.Avatar); // cleared by HeatSystem when Busted is raised below
            var e = balance.economy;
            if (Phase == MatchPhase.Play)
            {
                _crewTake.Value = MoneyMath.TakeAfterBail(CrewTake, MoneyMath.Bail(heat, e.bailPerHeat));
                if (cop != null) _budget.Value += MoneyMath.ArrestPay(heat, e.arrestPayBase, e.arrestPayPerHeat);
            }
            player.ServerSetWallet(MoneyMath.WalletAfterBust(player.Wallet, e.bustWalletLoss));
            // GDD §4.5, §9.2: they come back in other clothes, the outfit the fewest other robbers wear. Nobody sees it
            // before then: a busted robber lies in robber colours and only gets up at the Safehouse (PlayerHealth).
            player.ServerSetOutfit(OutfitMath.LeastWorn(MatchPlayer.CountOutfits(player, Team.Robbers), player.Outfit, UnityEngine.Random.value));
            victim.ServerBust(balance.match.robberRespawnSeconds);
            string by = cop != null ? $" by {cop.Avatar.PlayerName.Value}" : officer != null ? $" by {officer.OfficerName}" : " (time ran out)";
            Debug.Log($"[Match] {player.Avatar.PlayerName.Value} busted" + by);
            Busted?.Invoke(player, cop);
        }

        // ------------------------------------------------------------ rules of engagement (GDD §5)

        void OnDamaged(PlayerHealth victim, ulong attackerClientId, float damage) => OnHarmed(victim, attackerClientId);

        /// <summary>
        /// Server: a cop who hurts someone who looks clean - a bullet, a taser dart or a car - costs the department
        /// the fine and has their weapons locked. One fine per lock: the pellets of one shotgun blast, or a second
        /// hit while locked, are not fined again.
        /// </summary>
        void OnHarmed(PlayerHealth victim, ulong attackerClientId)
        {
            if (Phase != MatchPhase.Play || attackerClientId == PlayerHealth.NoOne) return;
            var cop = PlayerAvatar.Find(attackerClientId);
            if (cop == null || cop == victim.Avatar || cop.Weapons == null || cop.Weapons.IsLocked) return;
            var target = victim.Avatar.Match;
            if (!TeamMath.LooksClean(cop.Match.Team, target.Team, HeatSystem.LevelOf(victim.Avatar))) return;
            FineCop(cop, $"{victim.Avatar.PlayerName.Value}, who was clean");
        }

        /// <summary>Server: any cop who hurts a civilian, by bullet, dart or car, breaks the rules of engagement.</summary>
        void OnCivilianHurt(Pedestrian civilian, ulong attackerClientId)
        {
            if (Phase != MatchPhase.Play || attackerClientId == PlayerHealth.NoOne) return;
            var cop = PlayerAvatar.Find(attackerClientId);
            if (cop == null || cop.Match.Team != Team.Cops || cop.Weapons == null || cop.Weapons.IsLocked) return;
            FineCop(cop, "a civilian");
        }

        void FineCop(PlayerAvatar cop, string whom)
        {
            var rules = balance.match;
            _budget.Value -= rules.roeFine;
            cop.Weapons.ServerLock(rules.roeWeaponLockSeconds);
            Debug.Log($"[Match] rules of engagement: {cop.PlayerName.Value} hurt {whom}: "
                + $"-${rules.roeFine:N0} (budget {MoneyMath.Dollars(DepartmentBudget)}), weapons locked {rules.roeWeaponLockSeconds:0} s");
        }

        void OnWentDown(PlayerHealth victim, ulong attackerClientId)
        {
            if (attackerClientId == PlayerHealth.NoOne || attackerClientId == victim.OwnerClientId) return;
            var attacker = PlayerAvatar.Find(attackerClientId);
            if (attacker != null) attacker.Match.ServerAddDown();
        }

        /// <summary>Server: downing an AI officer counts as a Down for the robber who did it; nobody else is credited (GDD §9.3).</summary>
        void OnOfficerDown(PoliceUnit officer, ulong attackerClientId)
        {
            if (attackerClientId == PlayerHealth.NoOne) return;
            var attacker = PlayerAvatar.Find(attackerClientId);
            if (attacker != null && attacker.Match != null && attacker.Match.Team == Team.Robbers) attacker.Match.ServerAddDown();
        }
    }
}

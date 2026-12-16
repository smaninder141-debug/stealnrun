using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using StealAndRun.AI;
using StealAndRun.Heat;
using StealAndRun.Loot;
using StealAndRun.Match;
using StealAndRun.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>
    /// AI police officers on foot (GDD §9.3) on the host, the lone robber's side: where they start and how they patrol,
    /// their eyes counting as a cop's (GDD §4.3), force by heat (watch, taser and tackle, guns), cuffing and what an AI
    /// arrest costs and pays (GDD §4.5), recovering loose bags, searching a Hunted robber's circle, being shot and downed,
    /// no force at the robbers' base (GDD §8.3) and holding fire while a bystander is in the way. Past the first test, each
    /// keeps Officer 1 alone in the world (the others leave it), puts it next to the robber in open ground with
    /// <see cref="PoliceUnit.ServerTeleport"/> and sends the pedestrians far away, so nothing else can see, act or stand
    /// in a line of fire. What a non-host client sees is checked with the bot client (`dev.bot = police` with
    /// `dev.host = police`).
    /// </summary>
    public class PoliceTests : SandboxTestBase
    {
        protected override bool WithPolice => true;

        // Open ground south of the 40 m tower (x 24..40, z -16..0), north of the dev lot and east of the low block: no
        // building, sidewalk or parked car within 10 m, and no sidewalk in the 60 m a stray round flies on west from an
        // officer standing east of the robber.
        static readonly Vector3 Open = new Vector3(34f, 0.1f, -26f);
        // North of the tower: an officer here cannot see Open.
        static readonly Vector3 BehindTower = new Vector3(32f, 0f, 8f);
        // Beyond an officer's sight (60 m) of Open and of the ground east of it, but within farRange: officers stay near.
        static readonly Vector3 FarAway = new Vector3(-40f, 0.1f, 10f);
        // Where a robber walking west from Open stops: a straight line clear of the buildings either side.
        static readonly Vector3 WalkTo = new Vector3(4f, 0.1f, -26f);
        // The Station points the officers start from and come back to (AISetup.AddSandboxPolice): officer i at point i.
        static readonly Vector3[] StationPoints =
        {
            new Vector3(49.5f, 0f, 8f), new Vector3(49.5f, 0f, 11f), new Vector3(49.5f, 0f, 14f), new Vector3(49.5f, 0f, 17f),
        };
        static readonly Quaternion West = Quaternion.Euler(0f, 270f, 0f), East = Quaternion.Euler(0f, 90f, 0f);

        static Balance Rules => MatchManager.Instance.Balance;

        Balance _rules;
        float _savedCopDownedSeconds = -1f;
        readonly List<Crime> _crimes = new List<Crime>();
        readonly List<MatchPlayer> _bustedBy = new List<MatchPlayer>();
        bool _sawTaser, _sawPistol, _cuffedByOfficer;

        /// <summary>
        /// Puts back the rules a test changed and stops listening. A finally in the test would be skipped when an assert
        /// fails in a coroutine it yields.
        /// </summary>
        [TearDown]
        public void RestoreRules()
        {
            HeatSystem.CrimeCommitted -= OnCrime;
            MatchManager.Busted -= OnBusted;
            if (_rules != null && _savedCopDownedSeconds >= 0f) _rules.match.copDownedSeconds = _savedCopDownedSeconds;
            _rules = null;
            _savedCopDownedSeconds = -1f;
        }

        /// <summary>How long a downed officer lies, for this test only; <see cref="RestoreRules"/> puts it back.</summary>
        void SetCopDownedSeconds(float seconds)
        {
            if (_rules == null)
            {
                _rules = Rules;
                _savedCopDownedSeconds = _rules.match.copDownedSeconds;
            }
            _rules.match.copDownedSeconds = seconds;
        }

        void OnCrime(PlayerAvatar robber, Crime crime, int id) => _crimes.Add(crime);

        /// <summary>From now on, note every crime handed out for witnesses (<see cref="HeatSystem.CrimeCommitted"/>).</summary>
        void ListenForCrimes()
        {
            _crimes.Clear();
            HeatSystem.CrimeCommitted -= OnCrime;
            HeatSystem.CrimeCommitted += OnCrime;
        }

        void OnBusted(MatchPlayer robber, MatchPlayer cop) => _bustedBy.Add(cop);

        /// <summary>From now on, note the cop credited with each bust (<see cref="MatchManager.Busted"/>; null: nobody).</summary>
        void ListenForBusts()
        {
            _bustedBy.Clear();
            MatchManager.Busted -= OnBusted;
            MatchManager.Busted += OnBusted;
        }

        // ------------------------------------------------------------ setting the scene

        /// <summary>The match objects, every officer on foot and every pedestrian, in the warm-up.</summary>
        IEnumerator WaitForOfficers()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && HeatSystem.Instance != null
                && PlayerAvatar.Local.Match.Team != Team.None
                && PoliceUnit.All.Count >= MatchManager.Instance.Balance.police.footUnits
                && Pedestrian.All.Count >= MatchManager.Instance.Balance.civilians.pedestrianCount, 10f);
            Assert.IsNotNull(MatchManager.Instance);
            Assert.AreEqual(Rules.police.footUnits, PoliceUnit.All.Count,
                "the spawner puts police.footUnits officers on foot at the Station");
        }

        /// <summary>Alone in the lobby you are a robber: ready, start, skip Prep.</summary>
        IEnumerator StartPlay()
        {
            _sawTaser = _sawPistol = _cuffedByOfficer = false;
            yield return WaitForOfficers();
            var match = MatchManager.Instance;
            PlayerAvatar.Local.Match.RequestReadyRpc(true);
            yield return null;
            match.RequestStartRpc();
            yield return WaitUntil(() => match.Phase == MatchPhase.Prep);
            yield return new WaitForSeconds(0.5f);
            match.ServerSkipPhase();
            yield return WaitUntil(() => match.Phase == MatchPhase.Play);
            Assert.AreEqual(MatchPhase.Play, match.Phase);
            Assert.AreEqual(Team.Robbers, PlayerAvatar.Local.Match.Team);
            yield return new WaitForSeconds(0.5f);
        }

        /// <summary>
        /// Officer 1, alone: every other officer leaves the world for this test, so only the one a test places can see the
        /// robber or act (any officer's eyes count as a cop's).
        /// </summary>
        static PoliceUnit Alone()
        {
            PoliceUnit keep = null;
            foreach (var officer in PoliceUnit.All)
                if (officer.Index == 0) keep = officer;
            Assert.IsNotNull(keep, "Officer 1 is on duty");
            foreach (var officer in new List<PoliceUnit>(PoliceUnit.All))
                if (officer != keep) officer.NetworkObject.Despawn(true);
            Assert.AreEqual(1, PoliceUnit.All.Count, "the others have left");
            return keep;
        }

        /// <summary>Every pedestrian but <paramref name="keep"/> to a sidewalk point at least 70 m from <paramref name="centre"/>.</summary>
        static void ClearAround(Vector3 centre, params Pedestrian[] keep)
        {
            var graph = SidewalkGraph.Instance;
            int next = 0;
            foreach (var p in Pedestrian.All)
            {
                if (System.Array.IndexOf(keep, p) >= 0) continue;
                for (int tries = 0; tries < graph.Count; tries++)
                {
                    Vector3 point = graph.Point(next);
                    next = (next + 7) % graph.Count;
                    if (Flat(point, centre) < 70f) continue;
                    p.ServerTeleport(point);
                    break;
                }
            }
        }

        /// <summary>
        /// The local robber at <paramref name="robberAt"/>, weapon away, and <paramref name="officer"/> at
        /// <paramref name="officerAt"/>, each facing the other. The robber first, so the officer is near a player and walks
        /// on its NavMesh agent at once.
        /// </summary>
        IEnumerator Place(PoliceUnit officer, Vector3 robberAt, Vector3 officerAt)
        {
            var avatar = PlayerAvatar.Local;
            avatar.Weapons.Equip(-1);
            avatar.Motor.Teleport(robberAt, Facing(robberAt, officerAt));
            officer.ServerTeleport(officerAt, Facing(officerAt, robberAt));
            yield return null;
            Assert.IsFalse(officer.IsFar, $"{officer.OfficerName} is near the robber");
        }

        /// <summary>The local robber at <paramref name="at"/>, and the officer <paramref name="gap"/> m east of them.</summary>
        IEnumerator Stage(PoliceUnit officer, Vector3 at, float gap) => Place(officer, at, new Vector3(at.x + gap, 0f, at.z));

        /// <summary>What the officer has done so far in this test: drawn the taser or the pistol, held the robber's cuffs.</summary>
        void Note(PoliceUnit officer)
        {
            _sawTaser |= officer.Weapon == PoliceWeapon.Taser;
            _sawPistol |= officer.Weapon == PoliceWeapon.Pistol;
            var health = PlayerAvatar.Local.Health;
            _cuffedByOfficer |= health.BeingCuffed && health.CuffingOfficer == officer;
        }

        /// <summary>Frame by frame until <paramref name="done"/> or <paramref name="timeout"/> seconds, noting what the officer does.</summary>
        IEnumerator Watch(PoliceUnit officer, System.Func<bool> done, float timeout)
        {
            float deadline = Time.time + timeout;
            Note(officer);
            while (!done() && Time.time < deadline)
            {
                yield return null;
                Note(officer);
            }
        }

        static string Describe(PoliceUnit officer)
        {
            var avatar = PlayerAvatar.Local;
            var health = avatar.Health;
            return $"{officer.OfficerName}: {officer.State}, {officer.Weapon} out, {Flat(officer.transform.position, avatar.transform.position):0.0} m "
                + $"from the robber, {officer.ShotsSeen} dart(s) or shot(s); the robber at heat {avatar.Heat.Level}, health {health.Current:0}"
                + (health.IsStunned ? ", knocked over" : "") + (health.IsDowned ? ", down" : "") + (health.BeingCuffed ? ", being cuffed" : "");
        }

        static void NoPlayerCops()
        {
            foreach (var player in PlayerAvatar.All)
                Assert.AreNotEqual(Team.Cops, player.Match.Team, $"{player.PlayerName.Value} is no cop: only an officer's eyes count here");
        }

        static int Arrests()
        {
            int n = 0;
            foreach (var player in MatchPlayer.All) n += player.Arrests;
            return n;
        }

        /// <summary>The Sandbox's practice bags (taken from no target).</summary>
        static List<LootBag> PracticeBags()
        {
            var bags = new List<LootBag>();
            foreach (var bag in LootBag.All)
                if (bag.Source == null) bags.Add(bag);
            return bags;
        }

        static bool AllMoved(Dictionary<PoliceUnit, Vector3> from, float metres)
        {
            foreach (var pair in from)
                if (Flat(pair.Value, pair.Key.transform.position) <= metres) return false;
            return true;
        }

        static Vector3 StationPoint(PoliceUnit officer) => StationPoints[officer.Index % StationPoints.Length];

        static Vector3 ChestOf(PoliceUnit officer) => officer.transform.position + Vector3.up * (Rules.onFoot.standHeight * 0.6f);

        static Quaternion Facing(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            d.y = 0f;
            return d.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(d) : Quaternion.identity;
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        // ------------------------------------------------------------ on duty

        [UnityTest]
        public IEnumerator Officers_start_at_the_Station_in_police_blue_and_walk_off_on_patrol()
        {
            yield return WaitForOfficers();
            var p = Rules.police;
            var spawner = PoliceSpawner.Instance;
            Assert.IsNotNull(spawner, "the Sandbox has a police spawner");
            Assert.AreEqual(p.footUnits, spawner.Units.Count);
            var indices = new HashSet<int>();
            foreach (var officer in PoliceUnit.All)
            {
                Assert.IsTrue(indices.Add(officer.Index), $"{officer.OfficerName} has a number of its own");
                Assert.AreEqual(Look.Plain(TeamColors.Cops), officer.Look, $"{officer.OfficerName} wears plain police blue");
                Assert.AreEqual(PoliceState.Patrol, officer.State, "nothing to do in the warm-up but walk");
                Assert.AreEqual(PoliceWeapon.None, officer.Weapon, "weapons away");
                Assert.AreEqual(p.health, officer.Health);
                Assert.IsTrue(officer.CanSee && officer.CanAct);
            }

            // Prep puts everyone back where they start: the officers at their Station points.
            var match = MatchManager.Instance;
            var lives = new Dictionary<PoliceUnit, byte>();
            foreach (var officer in PoliceUnit.All) lives[officer] = officer.Life;
            PlayerAvatar.Local.Match.RequestReadyRpc(true);
            yield return null;
            match.RequestStartRpc();
            yield return WaitUntil(() => match.Phase == MatchPhase.Prep);
            Assert.AreEqual(MatchPhase.Prep, match.Phase);
            foreach (var officer in PoliceUnit.All)
            {
                Assert.AreNotEqual(lives[officer], officer.Life, $"{officer.OfficerName} is put back for the match");
                Assert.Less(Flat(officer.transform.position, StationPoint(officer)), 0.5f,
                    $"{officer.OfficerName} at its Station point, not {officer.transform.position}");
                Assert.AreEqual(PoliceState.Patrol, officer.State);
            }
            yield return new WaitForSeconds(0.5f);
            match.ServerSkipPhase();
            yield return WaitUntil(() => match.Phase == MatchPhase.Play);

            // On patrol: walking (not running) off from the Station, weapons away.
            var start = new Dictionary<PoliceUnit, Vector3>();
            foreach (var officer in PoliceUnit.All) start[officer] = officer.transform.position;
            float t0 = Time.time;
            yield return WaitUntil(() => AllMoved(start, 3f), 10f);
            float took = Time.time - t0;
            foreach (var officer in PoliceUnit.All)
            {
                float moved = Flat(start[officer], officer.transform.position);
                Assert.Greater(moved, 3f, $"{officer.OfficerName} walks off on patrol");
                Assert.Less(moved, Rules.onFoot.walkSpeed * took + 1f, $"{officer.OfficerName} walks, {moved:0.0} m in {took:0.0} s");
                Assert.AreEqual(PoliceState.Patrol, officer.State, "no robber with heat: nothing else to do");
                Assert.AreEqual(PoliceWeapon.None, officer.Weapon);
            }
        }

        [UnityTest]
        public IEnumerator An_officer_spots_a_robber_with_heat_and_witnesses_crimes_and_out_of_its_sight_the_robber_is_hunted()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var heat = HeatSystem.Instance;
            float range = Rules.heat.spotRange;
            var officer = Alone();
            ClearAround(Open);
            NoPlayerCops();
            Vector3 reported = Open + new Vector3(-10f, -0.1f, 6f);

            // Heat 1 reported nearby, the officer behind the tower: nobody sees the robber, and an unseen crime is no crime.
            yield return Place(officer, Open, BehindTower);
            Assert.IsFalse(HeatSystem.LineOfSight(officer.EyePosition, avatar, range), "the tower is between them");
            heat.ServerSetLevel(avatar, 1, reported);
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(avatar.Heat.Hunted, "no officer sees them: hunted");
            Assert.Less(Flat(avatar.Heat.LastKnown, reported), 0.5f, "last known: where it was reported");
            Assert.IsFalse(heat.ServerReportCrime(avatar, Crime.FiredGun, avatar.transform.position), "no officer saw it");
            Assert.AreEqual(1, avatar.Heat.Level);

            // In plain sight of the officer: Spotted where they stand, and it goes after them, weapon away at heat 1.
            officer.ServerTeleport(Open + new Vector3(8f, -0.1f, 0f), West);
            yield return WaitUntil(() => avatar.Heat.Spotted, 1f);
            Assert.IsTrue(avatar.Heat.Spotted, "no player is a cop: the officer's eyes spotted them");
            Assert.IsTrue(HeatSystem.LineOfSight(officer.EyePosition, avatar, range));
            Assert.Less(Flat(avatar.Heat.LastKnown, Open), 0.5f, "last known: where the officer sees them");
            yield return WaitUntil(() => officer.State == PoliceState.Pursue, 1f);
            Assert.AreEqual(PoliceState.Pursue, officer.State, Describe(officer));
            Assert.AreSame(avatar, officer.Target);
            Assert.AreEqual(PoliceWeapon.None, officer.Weapon, "heat 1: watch, weapon away");

            // The officer goes behind the tower: out of every officer's sight, hunted from where they were last seen.
            officer.ServerTeleport(BehindTower, East);
            yield return WaitUntil(() => !avatar.Heat.Spotted, 1f);
            Assert.IsTrue(avatar.Heat.Hunted, "out of sight: hunted");
            Assert.Less(Flat(avatar.Heat.LastKnown, Open), 0.5f, "last known: where the officer last saw them");
            Assert.Greater(avatar.Heat.SearchRadius, 0f, "a search circle on the map");
            Assert.AreEqual(1, avatar.Heat.Level);

            // Back in its sight: the same crime counts now.
            officer.ServerTeleport(Open + new Vector3(8f, -0.1f, 0f), West);
            yield return WaitUntil(() => avatar.Heat.Spotted, 1f);
            Assert.IsTrue(avatar.Heat.Spotted);
            Assert.IsTrue(heat.ServerReportCrime(avatar, Crime.FiredGun, avatar.transform.position), "an officer saw it: it counts");
            Assert.AreEqual(Rules.heat.firedGunHeat, avatar.Heat.Level);
        }

        // ------------------------------------------------------------ force by heat

        [UnityTest]
        public IEnumerator At_heat_2_an_officer_tases_and_cuffs_the_robber_and_the_bust_costs_bail_but_credits_and_pays_nobody()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var health = avatar.Health;
            var match = MatchManager.Instance;
            var mine = avatar.Match;
            var officer = Alone();
            ClearAround(Open);
            NoPlayerCops();
            ListenForBusts();
            match.ServerFenced(mine, 10000); // a Crew Take to pay bail from
            int take = match.CrewTake, wallet = mine.Wallet, budget = match.DepartmentBudget, busts = mine.TimesBusted, arrests = Arrests();
            Assert.AreEqual(10000, take);

            yield return Stage(officer, Open, 8f);
            HeatSystem.Instance.ServerSetLevel(avatar, 2, Open);
            yield return Watch(officer, () => health.IsStunned, 6f);
            Assert.IsTrue(health.IsStunned, $"tased: {Describe(officer)}");
            yield return WaitUntil(() => officer.ShotsSeen >= 1, 1f);
            Assert.IsTrue(_sawTaser, "the taser drawn");
            Assert.IsFalse(_sawPistol, "never the pistol at heat 2");
            Assert.GreaterOrEqual(officer.ShotsSeen, 1, "a dart fired");
            Assert.AreEqual(health.Max, health.Current, "a dart does not hurt");

            int heatAtBust = 0;
            float deadline = Time.time + 10f;
            while (!health.IsBusted && Time.time < deadline)
            {
                heatAtBust = avatar.Heat.Level;
                Note(officer);
                yield return null;
            }
            Assert.IsTrue(health.IsBusted, $"cuffed and busted: {Describe(officer)}");
            Assert.IsTrue(_cuffedByOfficer, "the officer held the cuffs");
            Assert.AreEqual(2, heatAtBust, "busted at heat 2");
            Assert.AreEqual(busts + 1, mine.TimesBusted, "the robber's Busted +1");
            Assert.AreEqual(arrests, Arrests(), "no player is credited with the arrest");
            Assert.AreEqual(1, _bustedBy.Count, "one bust");
            Assert.IsNull(_bustedBy[0], "and no cop credited for it");
            Assert.AreEqual(budget, match.DepartmentBudget, "an AI arrest pays the department nothing");
            var e = Rules.economy;
            Assert.AreEqual(MoneyMath.TakeAfterBail(take, MoneyMath.Bail(heatAtBust, e.bailPerHeat)), match.CrewTake, "bail $1,500 x heat 2 off the Crew Take");
            Assert.AreEqual(MoneyMath.WalletAfterBust(wallet, e.bustWalletLoss), mine.Wallet, "30 % of the wallet");
            Assert.AreEqual(0, avatar.Heat.Level, "heat 0 once busted");
        }

        [UnityTest]
        public IEnumerator At_heat_3_an_officer_shoots_the_robber_down_and_cuffs_them()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var health = avatar.Health;
            var officer = Alone();
            ClearAround(Open);
            int busts = avatar.Match.TimesBusted;
            yield return Stage(officer, Open, 8f);

            HeatSystem.Instance.ServerSetLevel(avatar, 3, Open);
            yield return Watch(officer, () => health.Current < health.Max, 5f);
            Assert.Less(health.Current, health.Max, $"shot: {Describe(officer)}");
            yield return WaitUntil(() => officer.ShotsSeen >= 1, 1f);
            Assert.GreaterOrEqual(officer.ShotsSeen, 1, "everyone sees the tracer");
            Assert.IsTrue(_sawPistol, "the pistol drawn");
            Assert.IsFalse(_sawTaser, "heat 3: guns, not the taser");
            Assert.LessOrEqual(Flat(officer.transform.position, avatar.transform.position), Rules.police.holdRange + 0.5f,
                "within holdRange it stands and shoots");

            // Each shot timed as everyone sees it (GDD §9.3: a shot every 0.7 s, not at the next think after the pistol is ready).
            var shots = new List<float>();
            int counted = officer.ShotsSeen;
            float deadline = Time.time + 15f;
            while (!health.IsDowned && Time.time < deadline)
            {
                yield return null;
                Note(officer);
                for (; counted < officer.ShotsSeen; counted++) shots.Add(Time.time);
            }
            Assert.IsTrue(health.IsDowned, $"shot down: {Describe(officer)}");
            Assert.GreaterOrEqual(shots.Count, 2, "shots to time");
            float shotSeconds = Rules.police.shotSeconds, shortest = float.MaxValue;
            var gaps = new List<string>();
            for (int i = 1; i < shots.Count; i++)
            {
                float gap = shots[i] - shots[i - 1];
                gaps.Add(gap.ToString("0.000"));
                shortest = Mathf.Min(shortest, gap);
                Assert.GreaterOrEqual(gap, shotSeconds - 0.02f, $"never faster than one shot every {shotSeconds} s (gaps {string.Join(", ", gaps)})");
            }
            Assert.LessOrEqual(shortest, shotSeconds + 0.05f, $"one shot every {shotSeconds} s (gaps {string.Join(", ", gaps)})");

            yield return Watch(officer, () => health.IsBusted, 10f);
            Assert.IsTrue(health.IsBusted, $"then cuffed: {Describe(officer)}");
            Assert.IsTrue(_cuffedByOfficer, "by the officer, not the downed timer");
            Assert.AreEqual(busts + 1, avatar.Match.TimesBusted);
        }

        [UnityTest]
        public IEnumerator An_officer_lets_go_of_the_cuffs_the_moment_the_robber_is_inside_the_robbers_base()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var health = avatar.Health;
            var p = Rules.police;
            var officer = Alone();
            var spawns = SpawnPoints.Instance;
            Assert.IsNotNull(spawns);
            spawns.Get(Team.Robbers, 0, out Vector3 spawn, out _);
            // The edge of the base zone east of the spawn point: the robber is cuffed just outside it, then crosses it by a
            // step that keeps them well within the hold's reach (cuffRange plus the slack), so only the base can end it.
            float edge = spawn.x;
            while (edge < spawn.x + p.baseNoForceRadius + 30f && spawns.NearBase(Team.Robbers, new Vector3(edge, 0.1f, spawn.z), p.baseNoForceRadius))
                edge += 0.05f;
            Vector3 outside = new Vector3(edge + 0.4f, 0.1f, spawn.z);
            Vector3 inside = new Vector3(edge - 0.4f, 0.1f, spawn.z);
            Assert.IsFalse(spawns.NearBase(Team.Robbers, outside, p.baseNoForceRadius), "just out of the base zone");
            Assert.IsTrue(spawns.NearBase(Team.Robbers, inside, p.baseNoForceRadius), "just inside it");
            ClearAround(outside);
            yield return Stage(officer, outside, 6f);
            HeatSystem.Instance.ServerSetLevel(avatar, 2, outside);

            // Across the line (as if they crawled): let go in the next frame by the hold's own check, not at the officer's
            // next think. A cross where the officer happened to think in that very frame (no longer cuffing) proves nothing
            // either way, so the robber is put back outside and cuffed again.
            bool proven = false;
            for (int attempt = 0; attempt < 4 && !proven; attempt++)
            {
                if (attempt > 0) avatar.Motor.Teleport(outside, Facing(outside, officer.transform.position));
                health.ServerStun(10f); // knocked over: cuffable at heat 2
                yield return Watch(officer, () => health.BeingCuffed && health.CuffingOfficer == officer, 8f);
                Assert.IsTrue(health.BeingCuffed && health.CuffingOfficer == officer, $"cuffs on outside the base: {Describe(officer)}");
                Assert.LessOrEqual(Vector3.Distance(officer.transform.position, inside), Rules.match.cuffRange + Rules.network.interactRangeSlack - 0.3f,
                    "the step keeps the robber within the hold's reach");
                avatar.Motor.Teleport(inside, Facing(inside, officer.transform.position));
                yield return null;
                proven = officer.State == PoliceState.Cuff;
                if (proven) Assert.IsFalse(health.BeingCuffed, $"let go at once inside the base, before the officer's think: {Describe(officer)}");
            }
            Assert.IsTrue(proven, "the officer thought in the very frame after every cross");
            float until = Time.time + 3f;
            while (Time.time < until)
            {
                yield return null;
                Assert.IsFalse(health.BeingCuffed, $"no cuffs inside the base: {Describe(officer)}");
                Assert.IsFalse(health.IsBusted, "not busted inside the base");
            }
            Assert.AreEqual(2, avatar.Heat.Level, "still heat 2: nothing happened to them");
        }

        [UnityTest]
        public IEnumerator At_heat_1_an_officer_follows_the_robber_at_a_distance_and_uses_no_force()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var health = avatar.Health;
            var p = Rules.police;
            var officer = Alone();
            ClearAround(Open);
            yield return Stage(officer, Open, p.followDistance + p.followSlack + 4f); // inside the inner sidewalk
            HeatSystem.Instance.ServerSetLevel(avatar, 1, Open);

            // The robber stands still: the officer comes up to followDistance and stops there.
            yield return Watch(officer, () => Flat(officer.transform.position, avatar.transform.position) <= p.followDistance + 0.5f, 10f);
            yield return new WaitForSeconds(1.5f);
            float gap = Flat(officer.transform.position, avatar.transform.position);
            Assert.That(gap, Is.InRange(p.followDistance - 1.5f, p.followDistance + 1f), $"stopped {gap:0.0} m away: {Describe(officer)}");
            Assert.AreEqual(PoliceState.Pursue, officer.State);
            Assert.AreSame(avatar, officer.Target);

            // The robber walks off west, faster than an officer walks and slower than it runs: it keeps up, at a distance.
            float minGap = float.MaxValue, maxGap = 0f;
            Vector3 at = Open;
            while (at.x > WalkTo.x)
            {
                at.x = Mathf.Max(WalkTo.x, at.x - 3.5f * Time.deltaTime);
                avatar.Motor.Teleport(at, West);
                yield return null;
                Note(officer);
                gap = Flat(officer.transform.position, avatar.transform.position);
                minGap = Mathf.Min(minGap, gap);
                maxGap = Mathf.Max(maxGap, gap);
                Assert.AreEqual(1, avatar.Heat.Level, "seen all along: heat 1 stays");
                Assert.IsFalse(health.IsStunned, $"no tackle or dart: {Describe(officer)}");
                Assert.AreEqual(health.Max, health.Current, "no shot");
            }
            Debug.Log($"[Test] followed {minGap:0.0}..{maxGap:0.0} m behind");
            Assert.GreaterOrEqual(minGap, p.followDistance - 1.5f, "never closer than followDistance");
            Assert.LessOrEqual(maxGap, p.followDistance + p.followSlack + 3f, "never far behind");

            // Stopped again: it closes back in to followDistance.
            yield return new WaitForSeconds(4f);
            Note(officer);
            gap = Flat(officer.transform.position, avatar.transform.position);
            Assert.That(gap, Is.InRange(p.followDistance - 1.5f, p.followDistance + 1f), $"back to {gap:0.0} m: {Describe(officer)}");
            Assert.AreEqual(0, officer.ShotsSeen, "not one dart or shot");
            Assert.IsFalse(_sawTaser || _sawPistol, "weapon away all along");
            Assert.IsFalse(health.IsStunned);
            Assert.AreEqual(health.Max, health.Current);
        }

        [UnityTest]
        public IEnumerator At_heat_2_an_officer_whose_taser_is_not_ready_tackles_a_robber_within_reach()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var health = avatar.Health;
            var p = Rules.police;
            var officer = Alone();
            ClearAround(Open);
            yield return Stage(officer, Open, p.tackleRange - 0.3f);
            officer.ServerDelayTaser(30f);

            HeatSystem.Instance.ServerSetLevel(avatar, 2, Open);
            yield return Watch(officer, () => health.IsStunned, 3f);
            Assert.IsTrue(health.IsStunned, $"tackled: {Describe(officer)}");
            Assert.AreEqual(0, officer.ShotsSeen, "no dart: the taser was not ready");
            Assert.That(health.StunSecondsLeft, Is.InRange(0.1f, p.tackleStunSeconds + 0.05f), "knocked over for a tackle's time");
            Assert.AreEqual(health.Max, health.Current, "a tackle does not hurt");

            yield return Watch(officer, () => health.IsBusted, 8f);
            Assert.IsTrue(health.IsBusted, $"then cuffed: {Describe(officer)}");
            Assert.IsTrue(_cuffedByOfficer, "by the officer");
            Assert.AreEqual(0, officer.ShotsSeen);
        }

        [UnityTest]
        public IEnumerator At_the_Safehouse_an_officer_only_follows_a_robber_with_heat_3_and_uses_force_once_they_leave_it()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var health = avatar.Health;
            var p = Rules.police;
            var officer = Alone();
            var spawns = SpawnPoints.Instance;
            Assert.IsNotNull(spawns);
            spawns.Get(Team.Robbers, 0, out Vector3 spawn, out _);
            Vector3 atBase = new Vector3(spawn.x + 3f, 0.1f, spawn.z);
            Vector3 outside = new Vector3(spawn.x + p.baseNoForceRadius + 6f, 0.1f, spawn.z);
            Assert.IsTrue(spawns.NearBase(Team.Robbers, atBase, p.baseNoForceRadius), "at the Safehouse");
            Assert.IsFalse(spawns.NearBase(Team.Robbers, outside, p.baseNoForceRadius), "out of the base zone");
            ClearAround(atBase);
            yield return Stage(officer, atBase, 9f);
            HeatSystem.Instance.ServerSetLevel(avatar, 3, atBase);

            // Five seconds at the base: after them, keeping them in sight, but no weapon drawn and no force.
            bool pursued = false;
            float until = Time.time + 5f;
            while (Time.time < until)
            {
                yield return null;
                pursued |= officer.State == PoliceState.Pursue && officer.Target == avatar;
                Assert.AreEqual(PoliceWeapon.None, officer.Weapon, $"no weapon drawn at the base: {Describe(officer)}");
                Assert.AreEqual(0, officer.ShotsSeen, "no dart or shot");
                Assert.IsFalse(health.IsStunned, "no tackle");
                Assert.AreEqual(health.Max, health.Current);
            }
            Assert.IsTrue(pursued, "the officer is after them");
            Assert.IsTrue(avatar.Heat.Spotted, "and has them in sight");
            Assert.LessOrEqual(Flat(officer.transform.position, avatar.transform.position), p.followDistance + p.followSlack, Describe(officer));
            Assert.AreEqual(3, avatar.Heat.Level);

            // Out of the zone: guns.
            avatar.Motor.Teleport(outside, East);
            yield return Watch(officer, () => health.Current < health.Max, 6f);
            Assert.Less(health.Current, health.Max, $"shot once out of the base: {Describe(officer)}");
            Assert.IsTrue(_sawPistol, "the pistol drawn");
        }

        [UnityTest]
        public IEnumerator An_officer_holds_fire_while_a_pedestrian_stands_in_the_line_of_fire()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var health = avatar.Health;
            var officer = Alone();
            var bystander = Pedestrian.All[0];
            ClearAround(Open, bystander);
            yield return Stage(officer, Open, 8f);
            Vector3 between = new Vector3(Open.x + 4f, 0f, Open.z);
            bystander.ServerTeleport(between);
            yield return null;
            HeatSystem.Instance.ServerSetLevel(avatar, 3, Open);

            // Three seconds with the pedestrian kept in the way (left alone they would walk on, or run from the gun).
            float until = Time.time + 3f;
            while (Time.time < until)
            {
                bystander.ServerTeleport(between);
                yield return null;
                Note(officer);
                Assert.AreEqual(0, officer.ShotsSeen, $"no shot with someone in the way: {Describe(officer)}");
                Assert.AreEqual(health.Max, health.Current);
            }
            Assert.IsTrue(_sawPistol, "the pistol is out: it would shoot");
            Assert.AreEqual(PoliceState.Pursue, officer.State);
            Assert.AreEqual(Rules.civilians.health, bystander.Health, "the pedestrian is unhurt");

            // Out of the way: it opens fire.
            ClearAround(Open);
            yield return Watch(officer, () => health.Current < health.Max, 5f);
            Assert.Less(health.Current, health.Max, $"the line is clear: it shoots ({Describe(officer)})");
            Assert.AreEqual(Rules.civilians.health, bystander.Health);
        }

        // ------------------------------------------------------------ bags and searches

        [UnityTest]
        public IEnumerator An_officer_recovers_a_loose_bag_it_sees_for_no_pay_but_leaves_a_practice_bag_at_home()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var match = MatchManager.Instance;
            var officer = Alone();
            ClearAround(Open);
            var bags = PracticeBags();
            Assert.GreaterOrEqual(bags.Count, 2, "the Sandbox's practice bags");
            foreach (var b in bags) Assert.IsTrue(b.IsPracticeAtHome, "lying where they were put");
            int budget = match.DepartmentBudget, take = match.CrewTake, recovered = avatar.Match.Recovered;

            // One dropped out on open ground, an officer 10 m from it.
            var loose = bags[0];
            var recovery = loose.GetComponent<BagRecovery>();
            loose.ServerRelease(Open + Vector3.up * 0.3f, Vector3.zero);
            Assert.IsTrue(loose.IsLoose);
            Assert.IsFalse(loose.IsPracticeAtHome, "away from its spot");
            officer.ServerTeleport(Open + new Vector3(10f, -0.1f, 0f), West);
            bool went = false, held = false;
            float deadline = Time.time + 12f;
            while (loose != null && Time.time < deadline)
            {
                went |= officer.State == PoliceState.Recover && officer.BagTarget == loose;
                held |= recovery.Held && recovery.Officer == officer;
                yield return null;
            }
            Assert.IsTrue(loose == null, $"recovered: the bag is gone ({officer.OfficerName} {officer.State})");
            Assert.IsTrue(went, "the officer went for it");
            Assert.IsTrue(held, "and held on it as a cop does");
            Assert.AreEqual(budget, match.DepartmentBudget, "an AI recovery pays the department nothing");
            Assert.AreEqual(take, match.CrewTake);
            Assert.AreEqual(recovered, avatar.Match.Recovered, "no player is credited");

            // The others lie at home: an officer right beside one leaves them all alone.
            var atHome = new List<LootBag>();
            for (int i = 1; i < bags.Count; i++) atHome.Add(bags[i]);
            Vector3 beside = atHome[0].transform.position + new Vector3(0f, 0f, 3f);
            officer.ServerTeleport(new Vector3(beside.x, 0f, beside.z), Quaternion.Euler(0f, 180f, 0f));
            float until = Time.time + Rules.economy.recoverSeconds * 2f + 1f;
            while (Time.time < until)
            {
                Assert.AreNotEqual(PoliceState.Recover, officer.State, "a practice bag at home is not recovered");
                yield return null;
            }
            foreach (var b in atHome)
            {
                Assert.IsTrue(b != null, "still there");
                Assert.IsTrue(b.IsPracticeAtHome);
                Assert.IsFalse(b.GetComponent<BagRecovery>().Held);
            }
        }

        [UnityTest]
        public IEnumerator A_hunted_robbers_search_circle_draws_an_officer_who_runs_to_the_last_known_position_and_searches_inside_it()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var officer = Alone();
            ClearAround(Open);
            yield return Place(officer, FarAway, Open + new Vector3(15f, -0.1f, 0f));
            Assert.IsFalse(HeatSystem.LineOfSight(officer.EyePosition, avatar, Rules.heat.spotRange), "the robber is nowhere near");

            // A report puts the robber at Open: a search circle there on the cops' map.
            HeatSystem.Instance.ServerSetLevel(avatar, 2, Open);
            yield return null;
            Assert.IsTrue(avatar.Heat.Hunted);
            Assert.Less(Flat(avatar.Heat.LastKnown, Open), 0.5f);
            float start = Time.time;
            yield return WaitUntil(() => officer.State == PoliceState.Search, 1f);
            Assert.AreEqual(PoliceState.Search, officer.State, $"a circle on the map: it goes to search it ({Describe(officer)})");
            Assert.AreSame(avatar, officer.Target);

            yield return Watch(officer, () => Flat(officer.transform.position, Open) < 2f, 10f);
            float took = Time.time - start;
            Assert.Less(Flat(officer.transform.position, Open), 2f, $"at the last known position: {Describe(officer)}");
            Assert.Less(took, 15f / Rules.onFoot.walkSpeed, $"it ran there ({took:0.0} s for 15 m)");

            // Then on from spot to spot inside the circle, weapon away.
            yield return Watch(officer, () => Flat(officer.transform.position, Open) > 4f, 8f);
            Assert.Greater(Flat(officer.transform.position, Open), 4f, $"it searches on: {Describe(officer)}");
            Assert.AreEqual(PoliceState.Search, officer.State);
            Assert.LessOrEqual(Flat(officer.transform.position, Open), avatar.Heat.SearchRadius + 2f, "inside the circle");
            Assert.IsFalse(_sawTaser || _sawPistol, "weapon away while searching");
            Assert.IsTrue(avatar.Heat.Hunted, "still nobody sees the robber");
        }

        // ------------------------------------------------------------ officers hurt

        [UnityTest]
        public IEnumerator Shooting_an_officer_is_shooting_at_police_and_downing_it_adds_heat_and_a_Down_and_it_is_back_at_the_Station_later()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var weapons = avatar.Weapons;
            var officer = Alone();
            ClearAround(Open);
            NoPlayerCops();
            SetCopDownedSeconds(3f);
            float downedSeconds = _rules.match.copDownedSeconds;
            ListenForCrimes();
            int downs = avatar.Match.Downs;
            float full = Rules.police.health;
            yield return Stage(officer, Open, 8f);

            // A clean robber puts a round into the officer: shooting at police, seen by the officer itself.
            weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);
            float deadline = Time.time + 3f;
            while (officer.Health >= full && Time.time < deadline)
            {
                weapons.TryFire(ChestOf(officer), true);
                yield return null;
            }
            Assert.Less(officer.Health, full, $"the round hit the officer ({weapons.ServerShotsAccepted} accepted, {weapons.ServerShotsRejected} rejected)");
            yield return WaitUntil(() => avatar.Heat.Level >= Rules.heat.shotAtPoliceHeat, 1f);
            Assert.AreEqual(Rules.heat.shotAtPoliceHeat, avatar.Heat.Level, "shooting at police: heat 3, with no player cop anywhere");
            CollectionAssert.Contains(_crimes, Crime.ShotAtPolice);
            Assert.IsFalse(officer.IsDown);

            // Down it: one more level of heat and a Down for the robber.
            int heatBefore = avatar.Heat.Level;
            deadline = Time.time + 5f;
            while (!officer.IsDown && Time.time < deadline)
            {
                heatBefore = avatar.Heat.Level;
                weapons.TryFire(ChestOf(officer), true);
                yield return null;
            }
            Assert.IsTrue(officer.IsDown, $"downed (health {officer.Health:0}; the robber's {avatar.Health.Current:0})");
            float downAt = Time.time;
            Assert.AreEqual(Rules.heat.shotAtPoliceHeat, heatBefore);
            Assert.AreEqual(heatBefore + Rules.heat.downedOfficerAdd, avatar.Heat.Level, "downing an officer: +1 heat");
            CollectionAssert.Contains(_crimes, Crime.DownedOfficer);
            Assert.AreEqual(downs + 1, avatar.Match.Downs, "a Down for the robber who did it");
            Assert.AreEqual(PoliceState.Down, officer.State);
            Assert.AreEqual(PoliceWeapon.None, officer.Weapon);
            Assert.IsFalse(officer.CanSee, "a downed officer sees nothing");
            Assert.IsFalse(officer.CanBeHit, "nor can it be hit");
            weapons.Equip(-1);
            yield return WaitUntil(() => !avatar.Heat.Spotted, 1f);
            Assert.IsTrue(avatar.Heat.Hunted, "with the only officer down, nobody sees the robber");

            // It lies there, then is back at its Station point, whole.
            yield return WaitUntil(() => !officer.IsDown, downedSeconds + 3f);
            float lay = Time.time - downAt;
            Assert.IsFalse(officer.IsDown, "back up");
            Assert.That(lay, Is.InRange(downedSeconds - 0.2f, downedSeconds + 1f), $"down for copDownedSeconds, not {lay:0.0} s");
            Assert.Less(Flat(officer.transform.position, StationPoint(officer)), 1f, $"at its Station point, not {officer.transform.position}");
            Assert.AreEqual(full, officer.Health, "whole again");
            Assert.IsTrue(officer.CanSee && officer.CanBeHit);
        }
    }
}

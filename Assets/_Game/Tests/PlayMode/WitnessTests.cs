using System.Collections;
using NUnit.Framework;
using StealAndRun.AI;
using StealAndRun.Heat;
using StealAndRun.Match;
using StealAndRun.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>
    /// Civilian witnesses (GDD §9.1) on the host: seeing a robber's crime, the 4 s phone call, what stops it, and
    /// what reaches the cops. The rest of the pedestrians are sent far away first, so only the ones a test places
    /// can see anything. What a non-host client sees is checked with the bot client (`dev.bot = witness`).
    /// </summary>
    public class WitnessTests : SandboxTestBase
    {
        protected override bool WithWitnesses => true;

        // The south sidewalk of the road loop, west of the junction.
        static readonly Vector3 Here = new Vector3(-30f, 0.1f, -53.5f);
        static readonly Quaternion West = Quaternion.Euler(0f, 270f, 0f), East = Quaternion.Euler(0f, 90f, 0f);

        static Balance Rules => MatchManager.Instance.Balance;

        IEnumerator StartPlay()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && HeatSystem.Instance != null
                && PlayerAvatar.Local.Match.Team != Team.None
                && Pedestrian.All.Count >= MatchManager.Instance.Balance.civilians.pedestrianCount, 10f);
            var match = MatchManager.Instance;
            PlayerAvatar.Local.Match.RequestReadyRpc(true);
            yield return null;
            match.RequestStartRpc();
            yield return WaitUntil(() => match.Phase == MatchPhase.Prep);
            yield return new WaitForSeconds(0.5f);
            match.ServerSkipPhase();
            yield return WaitUntil(() => match.Phase == MatchPhase.Play);
            Assert.AreEqual(Team.Robbers, PlayerAvatar.Local.Match.Team);
            yield return new WaitForSeconds(0.5f);
        }

        /// <summary>Everyone but <paramref name="keep"/> to a sidewalk point at least 70 m from <see cref="Here"/>.</summary>
        static void ClearTheArea(params Pedestrian[] keep)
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
                    if (Flat(point, Here) < 70f) continue;
                    p.ServerTeleport(point);
                    break;
                }
            }
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        static Vector3 EyeOf(Pedestrian p) =>
            p.transform.position + Vector3.up * (Rules.onFoot.standHeight * Rules.combat.eyeHeightFraction);

        /// <summary>The local robber at <paramref name="at"/>, and <paramref name="witness"/> calm, in plain sight of them.</summary>
        IEnumerator Place(Vector3 at, Quaternion facing, Pedestrian witness, Vector3 witnessAt)
        {
            var avatar = PlayerAvatar.Local;
            avatar.Weapons.Equip(-1);
            avatar.Motor.Teleport(at, facing);
            witness.ServerTeleport(witnessAt);
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(PedestrianMood.Walking, witness.Mood);
            Assert.IsFalse(witness.IsFar);
            Assert.IsTrue(HeatSystem.LineOfSight(EyeOf(witness), avatar, Rules.civilians.witnessRange),
                $"nothing between the witness at {witness.transform.position} and the robber at {avatar.transform.position}");
        }

        [UnityTest]
        public IEnumerator A_robber_with_a_gun_out_is_phoned_in_after_4_seconds_and_the_cops_see_the_call()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var heat = HeatSystem.Instance;
            var c = Rules.civilians;
            var witness = Pedestrian.All[0];
            ClearTheArea(witness);
            yield return Place(Here, West, witness, Here + new Vector3(15f, -0.1f, 0f));
            Assert.AreEqual(0, avatar.Heat.Level);
            Assert.AreEqual(0, heat.WitnessReports.Count);

            avatar.Weapons.Equip(0); // facing away: not pointed at them
            yield return WaitUntil(() => witness.IsCalling, 1f);
            Assert.IsTrue(witness.IsCalling, "a gun out 15 m away: they phone it in");
            Assert.AreEqual(avatar.OwnerClientId, witness.CallingAbout);
            float started = Time.time;
            Vector3 standing = witness.transform.position;
            Assert.IsTrue(witness.transform.Find("Visual/Phone").gameObject.activeSelf, "the phone at their ear");

            yield return new WaitForSeconds(2f);
            Assert.IsTrue(witness.IsCalling);
            Assert.Less(Flat(witness.transform.position, standing), 0.4f, "standing still on the phone");
            Vector3 toRobber = avatar.transform.position - witness.transform.position;
            toRobber.y = 0f;
            Assert.Less(Vector3.Angle(witness.transform.forward, toRobber), 20f, "looking at the robber");
            Assert.AreEqual(0, avatar.Heat.Level, "not through yet");

            yield return WaitUntil(() => avatar.Heat.Level > 0, c.callSeconds);
            float took = Time.time - started;
            Assert.AreEqual(1, avatar.Heat.Level, "a weapon seen and phoned in: heat at least 1");
            Assert.That(took > c.callSeconds - 0.1f && took < c.callSeconds + 0.5f, $"through {took:0.00} s after the call started");
            Assert.IsTrue(avatar.Heat.Hunted, "no cop saw it: hunted, not spotted");
            Assert.Less(Flat(avatar.Heat.LastKnown, avatar.transform.position), 1f, "last known: where the witness saw them");

            Assert.AreEqual(1, heat.WitnessReports.Count, "a witness call on the cops' map");
            var report = heat.WitnessReports[0];
            Assert.Less(Flat(report.At, standing), 0.5f, "around the witness");
            Assert.AreEqual(c.witnessRange, report.Radius, "the area within 25 m of them");
            Assert.AreEqual((byte)Crime.WeaponSeen, report.Crime);
            Assert.AreEqual(c.callMarkerSeconds, report.Until - avatar.NetworkManager.ServerTime.Time, 0.5, "for 30 s");

            yield return null;
            Assert.IsFalse(witness.IsCalling);
            Assert.IsFalse(witness.transform.Find("Visual/Phone").gameObject.activeSelf);
            Assert.IsTrue(witness.IsPanicked, "then they get away from the robber");
            float before = Flat(witness.transform.position, avatar.transform.position);
            yield return new WaitForSeconds(1.5f);
            Assert.Greater(Flat(witness.transform.position, avatar.transform.position), before + 3f, "running");
            avatar.Weapons.Equip(-1);
        }

        [UnityTest]
        public IEnumerator Getting_out_of_range_or_out_of_sight_before_the_call_ends_stops_it()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var heat = HeatSystem.Instance;
            var c = Rules.civilians;
            var witness = Pedestrian.All[0];
            ClearTheArea(witness);

            // Walk away: 35 m is out of range.
            yield return Place(Here, West, witness, Here + new Vector3(15f, -0.1f, 0f));
            avatar.Weapons.Equip(0);
            yield return WaitUntil(() => witness.IsCalling, 1f);
            Assert.IsTrue(witness.IsCalling);
            yield return new WaitForSeconds(2f);
            avatar.Motor.Teleport(Here + new Vector3(-20f, 0f, 0f), West);
            yield return WaitUntil(() => !witness.IsCalling, 0.6f);
            Assert.AreEqual(PedestrianMood.Walking, witness.Mood, "the call is dropped and they walk on");
            Assert.AreEqual(Witness.NoOne, witness.CallingAbout);

            // Hide: the gun goes away (the call goes on), then a wall comes between them.
            ClearTheArea(witness);
            yield return Place(Here, West, witness, Here + new Vector3(15f, -0.1f, 0f));
            avatar.Weapons.Equip(0);
            yield return WaitUntil(() => witness.IsCalling, 1f);
            Assert.IsTrue(witness.IsCalling);
            avatar.Weapons.Equip(-1);
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(witness.IsCalling, "putting the gun away does not stop a call already made");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = Layers.World;
            wall.transform.position = Here + new Vector3(7.5f, 1.5f, 0f);
            wall.transform.localScale = new Vector3(0.5f, 4f, 4f);
            try
            {
                yield return WaitUntil(() => !witness.IsCalling, 0.6f);
                Assert.AreEqual(PedestrianMood.Walking, witness.Mood, "out of sight: the call is dropped");
                yield return new WaitForSeconds(c.callSeconds);
                Assert.AreEqual(0, avatar.Heat.Level, "nothing reached the police");
                Assert.AreEqual(0, heat.WitnessReports.Count);
            }
            finally
            {
                Object.Destroy(wall);
            }
        }

        [UnityTest]
        public IEnumerator Pointing_the_gun_at_a_witness_within_8_m_scares_them_off()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var heat = HeatSystem.Instance;
            var c = Rules.civilians;
            var witness = Pedestrian.All[0];
            var close = Pedestrian.All[1];
            ClearTheArea(witness, close);
            yield return Place(Here, East, witness, Here + new Vector3(15f, -0.1f, 0f));
            close.ServerTeleport(Here + new Vector3(5f, -0.1f, 0f));
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(PedestrianMood.Walking, close.Mood);

            avatar.Weapons.Equip(0); // pointed at both: the one 5 m away panics, the one 15 m away is too far to scare
            yield return WaitUntil(() => witness.IsCalling && close.IsPanicked, 1f);
            Assert.IsTrue(close.IsPanicked, "a gun pointed at them from 5 m: they run, and make no call");
            Assert.AreEqual(Witness.NoOne, close.CallingAbout);
            Assert.IsTrue(witness.IsCalling, "15 m away it is no threat: they phone it in");

            yield return new WaitForSeconds(1f);
            Vector3 standing = witness.transform.position;
            Vector3 toWitness = standing - avatar.transform.position;
            toWitness.y = 0f;
            toWitness.Normalize();
            avatar.Motor.Teleport(standing - toWitness * 6f + Vector3.up * 0.1f, Quaternion.LookRotation(toWitness)); // gun on them from 6 m
            yield return WaitUntil(() => !witness.IsCalling, 0.6f);
            Assert.IsTrue(witness.IsPanicked, $"scared off ({witness.Mood}, {Flat(avatar.transform.position, witness.transform.position):0.0} m, "
                + $"{Vector3.Angle(avatar.transform.forward, witness.transform.position - avatar.transform.position):0} degrees)");
            Assert.AreEqual(Witness.NoOne, witness.CallingAbout);
            yield return new WaitForSeconds(c.callSeconds);
            Assert.AreEqual(0, avatar.Heat.Level, "the call never went through");
            Assert.AreEqual(0, heat.WitnessReports.Count);
            avatar.Weapons.Equip(-1);
        }

        [UnityTest]
        public IEnumerator Two_witnesses_phoning_in_one_hit_and_run_count_it_once()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var heat = HeatSystem.Instance;
            var c = Rules.civilians;
            var a = Pedestrian.All[0];
            var b = Pedestrian.All[1];
            ClearTheArea(a, b);
            yield return Place(Here, West, a, Here + new Vector3(10f, -0.1f, 0f));
            b.ServerTeleport(Here + new Vector3(-12f, -0.1f, 0f));
            yield return new WaitForSeconds(0.6f);
            Assert.IsTrue(HeatSystem.LineOfSight(EyeOf(b), avatar, c.witnessRange));

            Assert.IsFalse(heat.ServerReportCrime(avatar, Crime.HitAndRun, avatar.transform.position), "no cop saw it");
            yield return null;
            Assert.IsTrue(a.IsCalling && b.IsCalling, "but both of them did");
            Assert.AreEqual(0, avatar.Heat.Level);

            yield return WaitUntil(() => heat.WitnessReports.Count == 2, c.callSeconds + 1f);
            yield return null;
            Assert.AreEqual(2, heat.WitnessReports.Count, "two calls on the map");
            Assert.AreEqual(1, avatar.Heat.Level, "hit-and-run: +1, once");
            Assert.AreEqual((byte)Crime.HitAndRun, heat.WitnessReports[0].Crime);

            // Both are running from the robber now: someone panicking makes no call.
            Assert.IsTrue(a.IsPanicked && b.IsPanicked);
            Assert.IsFalse(heat.ServerReportCrime(avatar, Crime.HitAndRun, avatar.transform.position));
            yield return null;
            foreach (var p in Pedestrian.All)
                Assert.AreEqual(Witness.NoOne, p.CallingAbout, $"{p.name} makes no call");
            yield return new WaitForSeconds(c.callSeconds + 0.5f);
            Assert.AreEqual(1, avatar.Heat.Level);
        }

        [UnityTest]
        public IEnumerator A_call_about_a_robber_who_is_busted_is_dropped_and_they_come_back_with_heat_0()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var health = avatar.Health;
            var heat = HeatSystem.Instance;
            var rules = Rules;
            var c = rules.civilians;
            var witness = Pedestrian.All[0];
            ClearTheArea(witness);
            yield return Place(Here, West, witness, Here + new Vector3(15f, -0.1f, 0f));
            // The bust outlasts the call by 2 s: without the rule, the call would go through while they lie cuffed.
            float savedRespawn = rules.match.robberRespawnSeconds;
            rules.match.robberRespawnSeconds = c.callSeconds + 2f;
            try
            {
                Assert.IsFalse(heat.ServerReportCrime(avatar, Crime.FiredGun, avatar.transform.position), "no cop saw the shot");
                yield return null;
                Assert.IsTrue(witness.IsCalling, "but the passer-by did, and phones it in");
                Assert.AreEqual(avatar.OwnerClientId, witness.CallingAbout);
                float callEnds = witness.CallStarted + c.callSeconds;

                yield return new WaitForSeconds(1f);
                Assert.IsTrue(witness.IsCalling);
                MatchManager.Instance.ServerPlayerOut(health, PlayerHealth.NoOne);
                yield return null;
                Assert.IsTrue(health.IsBusted);
                Assert.AreEqual(0, avatar.Heat.Level, "heat 0 once busted");

                yield return WaitUntil(() => !witness.IsCalling, c.senseInterval + 0.2f);
                Assert.AreEqual(PedestrianMood.Walking, witness.Mood, "the call about a busted robber is dropped");
                Assert.AreEqual(Witness.NoOne, witness.CallingAbout);

                int highest = 0;
                float deadline = Time.time + rules.match.robberRespawnSeconds + 5f;
                while (health.IsBusted && Time.time < deadline)
                {
                    highest = Mathf.Max(highest, avatar.Heat.Level);
                    yield return null;
                }
                Assert.IsFalse(health.IsBusted, "back up at the Safehouse");
                Assert.Greater(Time.time, callEnds + 1f, "the bust lasted past when the call would have gone through");
                Assert.AreEqual(0, highest, "heat 0 all through the bust");
                Assert.AreEqual(0, heat.WitnessReports.Count, "no witness call reached the cops");

                yield return new WaitForSeconds(c.senseInterval * 2f);
                Assert.AreEqual(0, avatar.Heat.Level, "back with heat 0 (GDD §4.5)");
                foreach (var p in Pedestrian.All)
                    Assert.AreEqual(Witness.NoOne, p.CallingAbout, $"{p.name} is not phoning them in");
            }
            finally
            {
                rules.match.robberRespawnSeconds = savedRespawn;
            }
        }

        [UnityTest]
        public IEnumerator A_cops_drawn_gun_only_panics_pedestrians()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var heat = HeatSystem.Instance;
            var near = Pedestrian.All[0];
            var further = Pedestrian.All[1];
            ClearTheArea(near, further);
            avatar.Match.ServerSetTeam(Team.Cops);
            yield return new WaitForSeconds(0.3f);
            try
            {
                yield return Place(Here, West, near, Here + new Vector3(15f, -0.1f, 0f));
                further.ServerTeleport(Here + new Vector3(-24f, -0.1f, 0f));
                yield return new WaitForSeconds(0.6f);
                avatar.Weapons.Equip(0);
                yield return WaitUntil(() => near.IsPanicked, 1f);
                Assert.IsTrue(near.IsPanicked, "a cop's gun 15 m away panics them, as before");
                Assert.AreEqual(Witness.NoOne, near.CallingAbout);
                yield return new WaitForSeconds(0.5f); // two more looks; they walk, so not much longer
                float d = Vector3.Distance(EyeOf(further), avatar.EyePosition);
                Assert.IsFalse(further.IsCalling, "a cop's gun is no crime");
                Assert.IsFalse(further.IsPanicked, $"and {d:0.0} m is beyond 20 m");
                Assert.AreEqual(0, heat.WitnessReports.Count);
            }
            finally
            {
                avatar.Weapons.Equip(-1);
                avatar.Match.ServerSetTeam(Team.Robbers);
            }
        }
    }
}

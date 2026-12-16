using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using StealAndRun.AI;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using UnityEngine;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>
    /// Pedestrians on the host (GDD §9.1, TECH §2): walking the sidewalks, panic, dodging cars, far mode, and the
    /// rules of engagement for civilians. What a non-host client sees is checked with the bot client.
    /// </summary>
    public class PedestrianTests : SandboxTestBase
    {
        // Panic and witnessing go together (GDD §9.1): a gun pointed at a pedestrian from close by scares them.
        protected override bool WithWitnesses => true;

        static Balance Rules => MatchManager.Instance.Balance;

        IEnumerator WaitForPedestrians()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && Pedestrian.All.Count >= Rules.civilians.pedestrianCount, 10f);
            Assert.AreEqual(Rules.civilians.pedestrianCount, Pedestrian.All.Count, "the spawner fills the sidewalks");
            yield return new WaitForSeconds(0.6f);
        }

        static Vehicle FindCar(string id)
        {
            foreach (var v in Vehicle.All)
                if (v.Def.id == id) return v;
            return null;
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        static float DistanceToSidewalk(Vector3 p)
        {
            var graph = SidewalkGraph.Instance;
            float best = float.MaxValue;
            for (int i = 0; i < graph.LinkCount; i++)
            {
                var link = graph.Link(i);
                Vector3 a = graph.Point(link.x), b = graph.Point(link.y);
                Vector3 ab = b - a, ap = p - a;
                ab.y = ap.y = 0f;
                float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, (ap - ab * t).magnitude);
            }
            return best;
        }

        /// <summary>Two pedestrians, picked so a test does not depend on where the rest are walking.</summary>
        static Pedestrian Pick(int index) => Pedestrian.All[index];

        /// <summary>Everyone but <paramref name="keep"/> within 20 m of <paramref name="here"/> to a sidewalk point 60 m away
        /// or more, so nobody walks into a shot meant for someone else.</summary>
        static void ClearAround(Vector3 here, Pedestrian keep)
        {
            var graph = SidewalkGraph.Instance;
            int next = 0;
            foreach (var p in Pedestrian.All)
            {
                if (p == keep || p.IsDown || Flat(p.transform.position, here) >= 20f) continue;
                for (int tries = 0; tries < graph.Count; tries++)
                {
                    Vector3 point = graph.Point(next);
                    next = (next + 5) % graph.Count;
                    if (Flat(point, here) < 60f) continue;
                    p.ServerTeleport(point);
                    break;
                }
            }
        }

        static string HurtBystanders(Pedestrian keep)
        {
            string names = "";
            foreach (var p in Pedestrian.All)
                if (p != keep && p.Health < Rules.civilians.health) names += $" {p.name} ({p.Health:0}, {Flat(p.transform.position, keep.transform.position):0.0} m from the target)";
            return names.Length > 0 ? names : " none";
        }

        [UnityTest]
        public IEnumerator Forty_pedestrians_walk_the_sidewalks_dressed_like_clean_robbers()
        {
            yield return WaitForPedestrians();
            var start = new Dictionary<Pedestrian, Vector3>();
            foreach (var p in Pedestrian.All)
            {
                start[p] = p.transform.position;
                Assert.AreEqual(PedestrianMood.Walking, p.Mood);
                Assert.AreEqual(Rules.civilians.health, p.Health);
                Assert.AreEqual(p.Outfits.Get(p.Outfit).Look, p.Look, "in an outfit from the pool, the look of a clean robber to a cop");
            }

            yield return new WaitForSeconds(3f);
            int walked = 0;
            foreach (var p in Pedestrian.All)
            {
                float moved = Flat(start[p], p.transform.position);
                if (moved > 3f) walked++;
                Assert.Less(moved, 3f * Rules.onFoot.walkSpeed + 1f, "at walking pace, not running");
                Assert.Less(DistanceToSidewalk(p.transform.position), 3f, $"{p.name} keeps to the sidewalk");
            }
            Assert.GreaterOrEqual(walked, Pedestrian.All.Count - 4, "they walk, a few may be held up at a corner");
        }

        [UnityTest]
        public IEnumerator A_drawn_gun_or_a_shot_within_earshot_makes_pedestrians_panic_and_run()
        {
            yield return WaitForPedestrians();
            var avatar = PlayerAvatar.Local;
            var weapons = avatar.Weapons;
            var c = Rules.civilians;
            Vector3 here = new Vector3(-20f, 0.1f, -53.5f);
            avatar.Motor.Teleport(here, Quaternion.Euler(0f, 90f, 0f));
            var near = Pick(0);
            near.ServerTeleport(here + new Vector3(6f, -0.1f, 0f));
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(PedestrianMood.Walking, near.Mood);
            Assert.IsFalse(near.IsFar);

            weapons.Equip(0);
            yield return WaitUntil(() => near.IsPanicked, 1f);
            Assert.IsTrue(near.IsPanicked, "a gun in plain sight 6 m away");
            float before = Flat(near.transform.position, here);
            yield return new WaitForSeconds(1.5f);
            Assert.Greater(Flat(near.transform.position, here), before + 4f, "and they run from it");

            weapons.Equip(-1);
            var earshot = Pick(1);
            var beyond = Pick(2);
            earshot.ServerTeleport(here + new Vector3(c.seeWeaponRange + 10f, -0.1f, 0f));
            beyond.ServerTeleport(here + new Vector3(c.hearGunfireRange + 15f, -0.1f, 0f));
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(PedestrianMood.Walking, earshot.Mood);
            Assert.AreEqual(PedestrianMood.Walking, beyond.Mood);

            weapons.Equip(0);
            yield return null;
            Assert.IsTrue(weapons.TryFire(avatar.EyePosition + Vector3.up * 30f + Vector3.left * 5f, true), "a shot into the air");
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(earshot.IsPanicked, "the shot is heard 30 m away");
            Assert.AreEqual(PedestrianMood.Walking, beyond.Mood, "but not 55 m away");
            weapons.Equip(-1);
        }

        [UnityTest]
        public IEnumerator Far_from_every_player_pedestrians_slide_along_the_sidewalk_without_the_NavMesh()
        {
            yield return WaitForPedestrians();
            var avatar = PlayerAvatar.Local;
            float range = Rules.civilians.farRange;
            avatar.Motor.Teleport(new Vector3(-95f, 0.1f, -95f), Quaternion.identity);
            yield return new WaitForSeconds(1.2f);

            var farOnes = new Dictionary<Pedestrian, Vector3>();
            int near = 0;
            foreach (var p in Pedestrian.All)
            {
                float d = Flat(p.transform.position, avatar.transform.position);
                if (d > range + 5f) { Assert.IsTrue(p.IsFar, $"{d:0} m away"); farOnes[p] = p.transform.position; }
                else if (d < range - 5f) { Assert.IsFalse(p.IsFar, $"{d:0} m away"); near++; }
            }
            Assert.Greater(farOnes.Count, 3, "the far side of the loop is far");
            Assert.Greater(near, 3, "the near side is not");

            yield return new WaitForSeconds(1f);
            foreach (var pair in farOnes)
            {
                if (!pair.Key.IsFar) continue;
                float moved = Flat(pair.Value, pair.Key.transform.position);
                Assert.That(moved > 0.5f * Rules.onFoot.walkSpeed && moved < 1.5f * Rules.onFoot.walkSpeed, $"still walking far away: {moved:0.0} m in 1 s");
                Assert.Less(DistanceToSidewalk(pair.Key.transform.position), 1.5f, "right along the sidewalk");
            }
        }

        [UnityTest]
        public IEnumerator A_cop_who_shoots_a_civilian_is_fined_and_locked_out_and_a_robber_is_not()
        {
            yield return WaitForPedestrians();
            var match = MatchManager.Instance;
            var avatar = PlayerAvatar.Local;
            var weapons = avatar.Weapons;
            avatar.Match.RequestReadyRpc(true);
            yield return null;
            match.RequestStartRpc();
            yield return WaitUntil(() => match.Phase == MatchPhase.Prep);
            match.ServerSkipPhase();
            yield return WaitUntil(() => match.Phase == MatchPhase.Play);

            Vector3 here = new Vector3(-20f, 0.1f, -53.5f);
            var civilian = Pick(0);
            for (int round = 0; round < 2; round++)
            {
                bool cop = round == 1;
                avatar.Match.ServerSetTeam(cop ? Team.Cops : Team.Robbers);
                yield return new WaitForSeconds(0.3f);
                avatar.Motor.Teleport(here, Quaternion.Euler(0f, 90f, 0f));
                civilian.ServerTeleport(here + new Vector3(5f, -0.1f, 0f));
                ClearAround(here, civilian);
                yield return new WaitForSeconds(0.6f);
                int budget = match.DepartmentBudget;
                float health = civilian.Health;

                weapons.Equip(0);
                yield return null;
                Vector3 aim = civilian.transform.position + Vector3.up * 1.2f;
                Assert.IsTrue(weapons.TryFire(aim, true));
                yield return WaitUntil(() => civilian.Health < health, 1f);
                Assert.Less(civilian.Health, health, $"the shot hits (round {round}: me {avatar.transform.position}, aim {aim}, "
                    + $"accepted {weapons.ServerShotsAccepted}, rejected {weapons.ServerShotsRejected}, {civilian.Mood}; hurt bystanders:{HurtBystanders(civilian)})");
                yield return null;
                if (!cop)
                {
                    Assert.AreEqual(budget, match.DepartmentBudget, "a robber pays no fine");
                    Assert.IsFalse(weapons.IsLocked);
                    weapons.Equip(-1);
                    continue;
                }
                Assert.AreEqual(budget - match.Balance.match.roeFine, match.DepartmentBudget, "a civilian is never a target");
                Assert.IsTrue(weapons.IsLocked, "and the cop's weapons are locked");
            }
            avatar.Match.ServerSetTeam(Team.Robbers);
        }

        [UnityTest]
        public IEnumerator A_car_coming_makes_a_pedestrian_step_aside_and_a_fast_one_knocks_them_down_for_a_while()
        {
            yield return WaitForPedestrians();
            yield return WaitUntil(() => Vehicle.All.Count >= 4);
            var avatar = PlayerAvatar.Local;
            var c = Rules.civilians;
            var sedan = FindCar("vehicle.sedan");
            Vector3 beside = sedan.transform.position - sedan.transform.right * 8f;
            avatar.Motor.Teleport(new Vector3(beside.x, 0.1f, beside.z), Quaternion.identity);

            // 36 km/h at a pedestrian 12 m ahead: they get out of the way.
            var walker = Pick(0);
            Vector3 ahead = sedan.transform.position + sedan.transform.forward * 12f;
            walker.ServerTeleport(new Vector3(ahead.x, 0f, ahead.z));
            yield return new WaitForSeconds(0.6f);
            Assert.IsFalse(walker.IsFar);
            sedan.Motor.Body.linearVelocity = sedan.transform.forward * 10f;
            yield return WaitUntil(() => walker.IsDodging, 1f);
            Assert.IsTrue(walker.IsDodging, "a car coming");
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(c.health, walker.Health, "stepped out of its way in time");
            sedan.Motor.Body.linearVelocity = Vector3.zero;

            // 80 km/h from a metre away: no time. Down, then back up somewhere out of sight.
            float savedDown = c.downSeconds;
            c.downSeconds = 1f;
            var van = FindCar("vehicle.van");
            var victim = Pick(1);
            Vector3 bumper = van.transform.position + van.transform.forward * (van.Def.size.z * 0.5f + 1.2f);
            victim.ServerTeleport(new Vector3(bumper.x, 0f, bumper.z));
            int life = victim.Life;
            yield return null;
            van.Motor.Body.linearVelocity = van.transform.forward * 22.5f;
            yield return WaitUntil(() => victim.IsDown, 1f);
            bool wentDown = victim.IsDown, couldBeHit = victim.CanBeHit;
            float vanSpeed = van.Motor.ForwardSpeed;
            yield return WaitUntil(() => victim.Life != life, 3f);
            c.downSeconds = savedDown;
            van.Motor.Body.linearVelocity = Vector3.zero;

            Assert.IsTrue(wentDown, "80 km/h knocks a pedestrian down");
            Assert.IsFalse(couldBeHit, "nothing more to hit while down");
            Assert.Greater(vanSpeed, 10f, "the car is not stopped dead by a person");
            Assert.AreNotEqual(life, victim.Life, "back after the down time");
            Assert.IsFalse(victim.IsDown);
            Assert.AreEqual(c.health, victim.Health);
            Assert.GreaterOrEqual(Flat(victim.transform.position, avatar.transform.position), c.replaceMinDistance - 2f, "somewhere no player is");
        }
    }
}

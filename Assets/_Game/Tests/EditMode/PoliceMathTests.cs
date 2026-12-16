using System.Collections.Generic;
using NUnit.Framework;
using StealAndRun.AI;
using UnityEngine;

namespace StealAndRun.Tests
{
    /// <summary>AI officers' rules (GDD §9.3): force by heat, which robber to go after, following, searching, holding fire, weapon timing.</summary>
    public class PoliceMathTests
    {
        const int Taser = 2, Guns = 3;
        static readonly Vector3 Me = Vector3.zero;

        static Suspect S(int heat, bool spotted = true, bool ownSight = false, bool claimed = false, bool current = false, float x = 10f) =>
            new Suspect(heat, spotted, ownSight, claimed, current, new Vector3(x, 0f, 0f));

        static int Pick(params Suspect[] suspects) => PoliceMath.PickSuspect(suspects, Me, Taser, Guns);

        [Test]
        public void Heat_decides_the_force_watch_then_taser_then_guns()
        {
            Assert.AreEqual(PoliceForce.Watch, PoliceMath.ForceFor(0, Taser, Guns));
            Assert.AreEqual(PoliceForce.Watch, PoliceMath.ForceFor(-1, Taser, Guns));
            Assert.AreEqual(PoliceForce.Watch, PoliceMath.ForceFor(1, Taser, Guns));
            Assert.AreEqual(PoliceForce.Taser, PoliceMath.ForceFor(2, Taser, Guns));
            Assert.AreEqual(PoliceForce.Guns, PoliceMath.ForceFor(3, Taser, Guns));
            Assert.AreEqual(PoliceForce.Guns, PoliceMath.ForceFor(5, Taser, Guns));
        }

        [Test]
        public void Nobody_without_heat_is_a_suspect()
        {
            Assert.AreEqual(-1, PoliceMath.PickSuspect(new List<Suspect>(), Me, Taser, Guns));
            Assert.AreEqual(-1, PoliceMath.PickSuspect(null, Me, Taser, Guns));
            Assert.AreEqual(-1, Pick(S(0), S(0, ownSight: true)));
            Assert.AreEqual(1, Pick(S(0, ownSight: true), S(1, spotted: false)));
        }

        [Test]
        public void A_robber_the_officer_sees_beats_more_heat_far_away()
        {
            Assert.AreEqual(1, Pick(S(5, x: 300f), S(1, ownSight: true, x: 5f)), "own sight over a heat-5 Spotted elsewhere");
            Assert.AreEqual(1, Pick(S(5, spotted: false, x: 10f), S(2, ownSight: true, x: 50f)), "own sight over a near search circle");
        }

        [Test]
        public void Among_robbers_in_sight_more_force_first_then_the_current_one_then_the_nearer()
        {
            Assert.AreEqual(1, Pick(S(2, ownSight: true, x: 5f), S(3, ownSight: true, x: 40f)), "guns over taser");
            Assert.AreEqual(1, Pick(S(2, ownSight: true, current: true, x: 5f), S(5, ownSight: true, x: 40f)), "more force beats the current one");
            Assert.AreEqual(1, Pick(S(3, ownSight: true, x: 5f), S(4, ownSight: true, current: true, x: 40f)), "same force: the current one");
            Assert.AreEqual(1, Pick(S(3, ownSight: true, x: 40f), S(4, ownSight: true, x: 5f)), "same force, neither current: nearer");
        }

        [Test]
        public void The_current_target_is_kept_over_a_new_spotted_robber_elsewhere()
        {
            Assert.AreEqual(0, Pick(S(2, current: true, x: 30f), S(3, x: 5f)), "a new heat-3 Spotted robber does not steal the officer");
            Assert.AreEqual(0, Pick(S(1, spotted: false, current: true, x: 30f), S(5, spotted: false, x: 5f)), "nor a hotter search circle");
        }

        [Test]
        public void Spotted_robbers_before_search_circles_more_heat_first_then_nearer()
        {
            Assert.AreEqual(1, Pick(S(5, spotted: false, x: 5f), S(1, x: 50f)), "Spotted beats Hunted with more heat");
            Assert.AreEqual(1, Pick(S(2, x: 5f), S(3, x: 50f)), "more heat first");
            Assert.AreEqual(1, Pick(S(3, x: 50f), S(3, x: 5f)), "then nearer");
            Assert.AreEqual(0, Pick(S(4, spotted: false, x: 50f), S(2, spotted: false, x: 5f)), "circles: more heat first");
            Assert.AreEqual(1, Pick(S(2, spotted: false, x: 50f), S(2, spotted: false, x: 5f)), "circles: then nearer");
        }

        [Test]
        public void At_heat_1_one_officer_goes_to_look_from_heat_2_any_number()
        {
            Assert.AreEqual(-1, Pick(S(1, claimed: true)), "a heat-1 robber another officer is after is left to it");
            Assert.AreEqual(0, Pick(S(2, claimed: true)), "heat 2: any number");
            Assert.AreEqual(1, Pick(S(1, claimed: true, ownSight: true, x: 5f), S(1, x: 50f)), "the other heat-1 robber instead");
        }

        [Test]
        public void A_watching_officer_keeps_the_follow_distance_behind()
        {
            var point = PoliceMath.FollowPoint(Me, new Vector3(30f, 1f, 0f), 12f);
            Assert.AreEqual(18f, point.x, 1e-4f);
            Assert.AreEqual(0f, point.z, 1e-4f);
            Assert.AreEqual(1f, point.y, 1e-4f, "at the robber's height");
            Assert.AreEqual(12f, PoliceMath.Flat(point, new Vector3(30f, 0f, 0f)), 1e-4f);
            var close = new Vector3(3f, 0f, 4f);
            Assert.AreEqual(close, PoliceMath.FollowPoint(close, new Vector3(10f, 0f, 4f), 12f), "already close: stay put");
            Assert.AreEqual(5f, PoliceMath.Flat(Vector3.zero, new Vector3(3f, 9f, 4f)), 1e-4f, "measured flat");
        }

        [Test]
        public void Search_spots_cover_the_whole_circle_and_stay_inside_it()
        {
            var centre = new Vector3(10f, 2f, -5f);
            const float radius = 50f;
            float total = 0f;
            int n = 0;
            for (float a = 0f; a <= 1f; a += 0.05f)
                for (float b = 0f; b <= 1f; b += 0.05f)
                {
                    var p = PoliceMath.SearchPoint(centre, radius, a, b);
                    float r = PoliceMath.Flat(p, centre);
                    Assert.LessOrEqual(r, radius + 1e-3f);
                    Assert.AreEqual(centre.y, p.y, 1e-4f);
                    total += r;
                    n++;
                }
            Assert.AreEqual(radius * 2f / 3f, total / n, radius * 0.05f, "even over the disc: mean distance 2/3 of the radius");
            Assert.AreEqual(centre, PoliceMath.SearchPoint(centre, 0f, 0.7f, 0.3f));
        }

        [Test]
        public void Officers_hold_fire_while_a_bystander_is_near_the_line_of_fire()
        {
            Vector3 origin = Vector3.zero, dir = Vector3.forward;
            const float range = 60f, spread = 2.5f, body = 0.9f;
            Assert.IsTrue(PoliceMath.InDangerCone(origin, dir, new Vector3(0f, 0f, 30f), body, range, spread), "on the line, beyond the robber");
            Assert.IsTrue(PoliceMath.InDangerCone(origin, dir, new Vector3(1.5f, 0f, 20f), body, range, spread), "a step off the line");
            Assert.IsFalse(PoliceMath.InDangerCone(origin, dir, new Vector3(6f, 0f, 20f), body, range, spread), "well to the side");
            Assert.IsFalse(PoliceMath.InDangerCone(origin, dir, new Vector3(0f, 0f, -5f), body, range, spread), "behind the officer");
            Assert.IsFalse(PoliceMath.InDangerCone(origin, dir, new Vector3(0f, 0f, 61f), body, range, spread), "beyond the weapon's reach");
            Assert.IsTrue(PoliceMath.InDangerCone(origin, dir, new Vector3(0.6f, 0f, 1f), body, range, spread), "a wide body right in front");
            Assert.IsTrue(PoliceMath.InDangerCone(origin, dir, origin, body, range, spread), "at the muzzle");
        }

        [Test]
        public void A_car_blocks_fire_only_where_its_body_could_be_hit()
        {
            // An officer's eye at 1.6 m aiming at a robber's chest 10 m away; a car 1.8 m wide and 4.6 m long, its middle at 0.7 m.
            Vector3 origin = new Vector3(0f, 1.6f, 0f);
            Vector3 dir = (new Vector3(0f, 1.08f, 10f) - origin).normalized;
            // A car counts out to the robber's distance (LineOfFire): its body beside or behind them only stops stray rounds.
            const float spread = 2.5f, half = 2.3f, side = 0.9f, reach = 10f;
            Assert.IsFalse(PoliceMath.InDangerConeAlong(origin, dir, new Vector3(2f, 0.7f, 6f), Vector3.forward, half, side, reach, spread),
                "parked beside the line of fire: no stray round can reach it");
            Assert.IsTrue(PoliceMath.InDangerConeAlong(origin, dir, new Vector3(0f, 0.7f, 6f), Vector3.right, half, side, reach, spread),
                "across the line of fire");
            Assert.IsTrue(PoliceMath.InDangerConeAlong(origin, dir, new Vector3(2.2f, 0.7f, 6f), Vector3.right, half, side, reach, spread),
                "across, its front end just at the line");
            Assert.IsFalse(PoliceMath.InDangerConeAlong(origin, dir, new Vector3(2.5f, 0.7f, 6f), Vector3.right, half, side, reach, spread),
                "across, its front end short of where a stray round goes");
            Assert.IsTrue(PoliceMath.InDangerConeAlong(origin, dir, new Vector3(0f, 0.7f, 6f), Vector3.forward, half, side, reach, spread),
                "on the line, lengthways");
            Assert.IsFalse(PoliceMath.InDangerConeAlong(origin, dir, new Vector3(0f, 0.7f, 15f), Vector3.right, half, side, reach, spread),
                "across the line, but beyond the robber");
            Assert.IsTrue(PoliceMath.InDangerConeAlong(origin, dir, new Vector3(0f, 0.7f, 8.8f), Vector3.right, half, side, reach, spread),
                "across, just in front of the robber: between them");
            Assert.IsFalse(PoliceMath.InDangerConeAlong(origin, dir, new Vector3(0f, 0.7f, 11.3f), Vector3.right, half, side, reach, spread),
                "across, just behind the robber (they lean on it): a stray round ends in its body");
            Assert.IsFalse(PoliceMath.InDangerConeAlong(origin, dir, new Vector3(0f, 0.7f, 12.5f), Vector3.forward, half, side, reach, spread),
                "lengthways behind the robber, its near end at them");
        }

        [Test]
        public void A_weapon_is_ready_again_after_the_shot_time_or_the_reload()
        {
            Assert.AreEqual(10.7f, PoliceMath.NextReady(10f, 11, 0.2f, 0.7f, 1.4f), 1e-4f, "pistol, rounds left: the officer's shot time");
            Assert.AreEqual(11.4f, PoliceMath.NextReady(10f, 0, 0.2f, 0.7f, 1.4f), 1e-4f, "pistol, empty: the reload");
            Assert.AreEqual(13f, PoliceMath.NextReady(10f, 0, 1f, 0.7f, 3f), 1e-4f, "taser: one dart, ready 3 s later like a player's");
            Assert.AreEqual(11f, PoliceMath.NextReady(10f, 3, 1f, 0.7f, 3f), 1e-4f, "the weapon's own interval when longer");
        }

        [Test]
        public void An_officer_reacts_only_after_seeing_the_robber_for_the_reaction_time()
        {
            Assert.IsFalse(PoliceMath.Reacted(10f, -1f, 0.5f), "not in sight");
            Assert.IsFalse(PoliceMath.Reacted(10f, 9.7f, 0.5f), "just seen");
            Assert.IsTrue(PoliceMath.Reacted(10f, 9.5f, 0.5f));
            Assert.IsTrue(PoliceMath.Reacted(10f, 2f, 0.5f));
        }
    }
}

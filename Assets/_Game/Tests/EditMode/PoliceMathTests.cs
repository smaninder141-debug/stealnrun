using System.Collections.Generic;
using NUnit.Framework;
using StealAndRun.AI;
using UnityEngine;

namespace StealAndRun.Tests
{
    /// <summary>AI officers' rules (GDD §9.3): force by heat, which robber to go after, following, searching, holding fire,
    /// weapon timing, and officers in cruisers (PIT or ram, getting out, back to the car).</summary>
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

        // ------------------------------------------------------------ cruisers

        [Test]
        public void A_cruiser_PITs_from_beside_the_rear_quarter_only()
        {
            // A 4.5 m long, 1.9 m wide car; the cruiser's bumper, in that car's frame (x right, z forward, from its middle).
            const float half = 2.25f, side = 0.95f, mine = 0.975f;
            Assert.IsTrue(PoliceMath.InPitWindow(2.2f, -1.5f, half, side, mine), "beside the right rear quarter");
            Assert.IsTrue(PoliceMath.InPitWindow(-2.2f, -1.5f, half, side, mine), "beside the left rear quarter");
            Assert.IsTrue(PoliceMath.InPitWindow(2.2f, -1.7f, half, side, mine), "level with the rear wheel");
            Assert.IsFalse(PoliceMath.InPitWindow(2.2f, -2.6f, half, side, mine), "level with the tail: it would turn in behind the car");
            Assert.IsFalse(PoliceMath.InPitWindow(2.2f, 0.5f, half, side, mine), "past its middle: a shove, not a PIT");
            Assert.IsFalse(PoliceMath.InPitWindow(2.2f, -3.5f, half, side, mine), "still behind it");
            Assert.IsFalse(PoliceMath.InPitWindow(1.0f, -1.5f, half, side, mine), "overlapping it");
            Assert.IsFalse(PoliceMath.InPitWindow(5f, -1.5f, half, side, mine), "a lane away");
        }

        [Test]
        public void A_cruiser_PITs_a_fast_car_and_rams_a_slow_one()
        {
            Assert.IsTrue(PoliceMath.Pits(30f, 30f), "at 30 km/h");
            Assert.IsTrue(PoliceMath.Pits(80f, 30f));
            Assert.IsFalse(PoliceMath.Pits(29.9f, 30f), "slower: head on");
            Assert.IsFalse(PoliceMath.Pits(0f, 30f), "standing still: head on");
        }

        [Test]
        public void A_ram_is_the_blow_between_two_free_cars()
        {
            // Equal 1500 kg cars at 4 m/s, no bounce: the hit one takes 3000 N s and ends at 2 m/s, the hitter at 2 m/s too.
            Assert.AreEqual(3000f, PoliceMath.RamImpulse(1500f, 1500f, 4f, 0f), 1e-2f);
            Assert.AreEqual(3600f, PoliceMath.RamImpulse(1500f, 1500f, 4f, 0.2f), 1e-2f, "a little bounce");
            Assert.AreEqual(1.2f * 1500f * 1300f / 2800f * 10f, PoliceMath.RamImpulse(1500f, 1300f, 10f, 0.2f), 1e-1f, "a cruiser into a sedan");
            Assert.AreEqual(0f, PoliceMath.RamImpulse(1500f, 1300f, -2f, 0.2f), "drawing apart: no blow");
            Assert.AreEqual(0f, PoliceMath.RamImpulse(1500f, 0f, 5f, 0.2f), "no mass: no blow");
        }

        [Test]
        public void A_PIT_is_a_touch_on_the_side_of_the_rear_quarter()
        {
            // A sedan 4.4 m long and 1.8 m wide: half 2.2 by 0.9.
            Assert.IsTrue(PoliceMath.IsPitTouch(-0.9f, -1.5f, 2.2f, 0.9f), "left side, by the rear wheel");
            Assert.IsTrue(PoliceMath.IsPitTouch(0.85f, -2.2f, 2.2f, 0.9f), "right rear corner");
            Assert.IsFalse(PoliceMath.IsPitTouch(0.2f, -2.2f, 2.2f, 0.9f), "the back bumper: a shove from behind");
            Assert.IsFalse(PoliceMath.IsPitTouch(0.9f, 1.2f, 2.2f, 0.9f), "the front half");
        }

        [Test]
        public void A_PIT_push_is_the_one_that_gives_the_turn()
        {
            // 2500 kg m² turning at 2 rad/s from 2 m out: 2500 N s.
            Assert.AreEqual(2500f, PoliceMath.PitImpulse(2f, 2500f, 2f), 1e-2f);
            Assert.AreEqual(5000f, PoliceMath.PitImpulse(2f, 2500f, 1f), 1e-2f, "closer in takes more");
            Assert.AreEqual(0f, PoliceMath.PitImpulse(2f, 2500f, 0.2f), "at the middle it would only shove the car");
            Assert.AreEqual(0f, PoliceMath.PitImpulse(0f, 2500f, 2f));
        }

        [Test]
        public void A_pressed_car_takes_its_share_of_the_push_by_mass()
        {
            Assert.AreEqual(0.5f, PoliceMath.PressShare(1500f, 1500f), 1e-4f, "equal cars share it");
            Assert.AreEqual(1300f / 2800f, PoliceMath.PressShare(1500f, 1300f), 1e-4f, "a lighter car than the cruiser");
            Assert.Greater(PoliceMath.PressShare(1500f, 2100f), 0.5f, "a heavier car takes more of it");
            Assert.AreEqual(0f, PoliceMath.PressShare(0f, 0f), "no mass: no push");
        }

        [Test]
        public void An_officer_in_a_cruiser_gets_out_for_jobs_on_foot()
        {
            Assert.IsFalse(PoliceMath.GetsOutFor(PoliceState.Patrol, false, false), "patrol is driven");
            Assert.IsTrue(PoliceMath.GetsOutFor(PoliceState.Pursue, false, false), "a robber on foot");
            Assert.IsFalse(PoliceMath.GetsOutFor(PoliceState.Pursue, true, false), "a robber in a moving car is chased by car");
            Assert.IsTrue(PoliceMath.GetsOutFor(PoliceState.Pursue, true, true), "a robber's car that stood still");
            Assert.IsTrue(PoliceMath.GetsOutFor(PoliceState.Cuff, false, false));
            Assert.IsTrue(PoliceMath.GetsOutFor(PoliceState.Recover, false, false));
            Assert.IsTrue(PoliceMath.GetsOutFor(PoliceState.Search, false, false));
            Assert.IsFalse(PoliceMath.GetsOutFor(PoliceState.Down, false, false));
        }

        [Test]
        public void An_officer_on_foot_goes_back_to_its_cruiser_when_the_job_is_better_done_by_car()
        {
            const float range = 40f;
            Assert.IsTrue(PoliceMath.BackToCar(PoliceState.Patrol, 0f, false, range), "nothing to do on foot");
            Assert.IsFalse(PoliceMath.BackToCar(PoliceState.Pursue, 20f, false, range), "a robber close by on foot");
            Assert.IsTrue(PoliceMath.BackToCar(PoliceState.Pursue, 41f, false, range), "the robber got away on foot");
            Assert.IsTrue(PoliceMath.BackToCar(PoliceState.Pursue, 10f, true, range), "the robber drives off");
            Assert.IsFalse(PoliceMath.BackToCar(PoliceState.Search, 30f, false, range), "the search circle is near");
            Assert.IsTrue(PoliceMath.BackToCar(PoliceState.Search, 45f, false, range), "the search circle is far");
            Assert.IsFalse(PoliceMath.BackToCar(PoliceState.Cuff, 100f, true, range), "a cuff is finished on foot");
            Assert.IsFalse(PoliceMath.BackToCar(PoliceState.Recover, 100f, false, range), "so is a recovery");
        }
    }
}

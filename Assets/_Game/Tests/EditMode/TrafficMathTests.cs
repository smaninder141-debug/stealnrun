using System.Collections.Generic;
using NUnit.Framework;
using StealAndRun.AI;
using UnityEngine;

namespace StealAndRun.Tests
{
    /// <summary>Traffic rules (GDD §9.1): the light cycle, stopping, bends, turns, giving way, sirens, the pose sent to clients.</summary>
    public class TrafficMathTests
    {
        static readonly int[] TwoPhases = { 0b011, 0b100 }; // groups 0 and 1 together, then group 2

        static TrafficLight At(double t, int group) => TrafficMath.Signal(t, TwoPhases, group, 14f, 8f, 3f, 1.5f);

        [Test]
        public void Lights_run_green_amber_red_by_phase_and_go_round()
        {
            // Phase 0: green 0-14, amber 14-17, all red 17-18.5. Phase 1: green 18.5-26.5, amber -29.5, all red -31.
            Assert.AreEqual(TrafficLight.Green, At(0.0, 0));
            Assert.AreEqual(TrafficLight.Green, At(13.9, 1));
            Assert.AreEqual(TrafficLight.Red, At(5.0, 2), "the side road waits while the main road goes");
            Assert.AreEqual(TrafficLight.Amber, At(15.0, 0));
            Assert.AreEqual(TrafficLight.Red, At(17.5, 0), "all red between phases");
            Assert.AreEqual(TrafficLight.Red, At(17.5, 2));
            Assert.AreEqual(TrafficLight.Green, At(20.0, 2));
            Assert.AreEqual(TrafficLight.Red, At(20.0, 0));
            Assert.AreEqual(TrafficLight.Amber, At(28.0, 2));
            Assert.AreEqual(TrafficLight.Green, At(31.0 + 2.0, 0), "the cycle repeats every 31 s");
            Assert.AreEqual(TrafficLight.Green, At(-29.0, 0), "and runs back before zero too");
        }

        [Test]
        public void On_amber_a_driver_stops_if_they_comfortably_can()
        {
            // 50 km/h at 4 m/s²: 24 m to stop.
            Assert.IsTrue(TrafficMath.GoesOnAmber(10f, 13.9f, 4f), "too close to stop: go");
            Assert.IsFalse(TrafficMath.GoesOnAmber(40f, 13.9f, 4f), "room to stop: stop");
            Assert.IsFalse(TrafficMath.GoesOnAmber(1f, 0f, 4f), "standing at the line: stay");
        }

        [Test]
        public void Speed_falls_away_to_stop_on_the_mark()
        {
            Assert.AreEqual(0f, TrafficMath.SpeedToStopIn(0f, 4f), 1e-4f);
            Assert.AreEqual(0f, TrafficMath.SpeedToStopIn(-3f, 4f), 1e-4f, "past the mark: stop now");
            Assert.AreEqual(Mathf.Sqrt(2f * 4f * 24f), TrafficMath.SpeedToStopIn(24f, 4f), 1e-3f);
            Assert.AreEqual(5f, TrafficMath.SpeedToStopIn(0f, 4f, 5f), 1e-4f, "following a car doing 5 m/s");
        }

        [Test]
        public void Bends_are_taken_at_the_speed_the_grip_allows()
        {
            // Points on a 6 m circle, 15° apart.
            Vector3 P(float deg) => new Vector3(Mathf.Cos(deg * Mathf.Deg2Rad), 0f, Mathf.Sin(deg * Mathf.Deg2Rad)) * 6f;
            Assert.AreEqual(Mathf.Sqrt(3.5f * 6f), TrafficMath.CornerSpeed(P(0f), P(15f), P(30f), 3.5f), 0.05f);
            Assert.IsTrue(float.IsPositiveInfinity(TrafficMath.CornerSpeed(Vector3.zero, Vector3.forward, Vector3.forward * 2f, 3.5f)), "straight on");
        }

        [Test]
        public void Turns_are_named_from_the_drivers_seat_traffic_keeping_right()
        {
            Assert.AreEqual(0, TrafficMath.TurnRank(Vector3.forward, Vector3.forward));
            Assert.AreEqual(1, TrafficMath.TurnRank(Vector3.forward, Vector3.right), "north then east: right");
            Assert.AreEqual(2, TrafficMath.TurnRank(Vector3.forward, Vector3.left), "north then west: left");
            Assert.AreEqual(2, TrafficMath.TurnRank(Vector3.left, Vector3.back), "west then south: left");
        }

        [Test]
        public void Steering_turns_towards_the_point_ahead()
        {
            Assert.Greater(TrafficMath.PursuitSteer(Vector3.zero, Vector3.forward, new Vector3(2f, 0f, 8f), 2.8f, 30f), 0f);
            Assert.Less(TrafficMath.PursuitSteer(Vector3.zero, Vector3.forward, new Vector3(-2f, 0f, 8f), 2.8f, 30f), 0f);
            Assert.AreEqual(0f, TrafficMath.PursuitSteer(Vector3.zero, Vector3.forward, new Vector3(0f, 0f, 8f), 2.8f, 30f), 1e-4f);
            Assert.AreEqual(1f, TrafficMath.PursuitSteer(Vector3.zero, Vector3.forward, new Vector3(5f, 0f, 0.5f), 2.8f, 30f), 1e-4f, "full lock");
        }

        [Test]
        public void A_siren_closing_in_asks_for_the_road_and_one_going_away_does_not()
        {
            Vector3 me = Vector3.zero, forward = Vector3.forward;
            Assert.IsTrue(TrafficMath.SirenWantsWay(me, forward, new Vector3(0f, 0f, -30f), new Vector3(0f, 0f, 20f), 40f), "coming up behind");
            Assert.IsTrue(TrafficMath.SirenWantsWay(me, forward, new Vector3(-5f, 0f, 35f), new Vector3(0f, 0f, -20f), 40f), "coming the other way");
            Assert.IsTrue(TrafficMath.SirenWantsWay(me, forward, new Vector3(0f, 0f, -10f), Vector3.zero, 40f), "standing close behind");
            Assert.IsFalse(TrafficMath.SirenWantsWay(me, forward, new Vector3(0f, 0f, 20f), new Vector3(0f, 0f, 20f), 40f), "gone by");
            Assert.IsFalse(TrafficMath.SirenWantsWay(me, forward, new Vector3(0f, 0f, -50f), new Vector3(0f, 0f, 30f), 40f), "out of range");
        }

        [Test]
        public void Paths_that_cross_or_touch_only_at_the_shared_start_are_told_apart()
        {
            var straight = new List<Vector3> { new Vector3(0f, 0f, 0f), new Vector3(10f, 0f, 0f) };
            var across = new List<Vector3> { new Vector3(5f, 0f, -5f), new Vector3(5f, 0f, 5f) };
            var fromSameLine = new List<Vector3> { new Vector3(0f, 0f, 0f), new Vector3(3f, 0f, -4f) };
            var beside = new List<Vector3> { new Vector3(0f, 0f, 5f), new Vector3(10f, 0f, 5f) };
            Assert.IsTrue(TrafficMath.PathsCross(straight, across));
            Assert.IsFalse(TrafficMath.PathsCross(straight, fromSameLine), "two ways out of one lane do not cross");
            Assert.IsFalse(TrafficMath.PathsCross(straight, beside));
        }

        [Test]
        public void A_point_is_placed_along_and_off_a_path()
        {
            var path = new List<Vector3> { Vector3.zero, new Vector3(0f, 0f, 10f), new Vector3(10f, 0f, 10f) };
            var along = new List<float> { 100f, 110f, 120f };
            Assert.IsTrue(TrafficMath.ProjectOnPath(new Vector3(1f, 0f, 4f), path, along, out float s, out float off));
            Assert.AreEqual(104f, s, 1e-3f);
            Assert.AreEqual(1f, off, 1e-3f);
            Assert.IsTrue(TrafficMath.ProjectOnPath(new Vector3(6f, 0f, 12f), path, along, out s, out off));
            Assert.AreEqual(116f, s, 1e-3f);
            Assert.AreEqual(2f, off, 1e-3f);
            Assert.IsFalse(TrafficMath.ProjectOnPath(new Vector3(0f, 0f, -3f), path, along, out _, out _), "behind the start");
        }

        [Test]
        public void A_car_pose_packs_into_twenty_bytes_and_comes_back_close()
        {
            Assert.AreEqual(20, System.Runtime.InteropServices.Marshal.SizeOf<CarPose>());
            var go = new GameObject("pose");
            try
            {
                go.transform.SetPositionAndRotation(new Vector3(12.3f, 0.4f, -56.7f), Quaternion.Euler(3f, 250f, -2f));
                var pose = CarPose.From(go.transform, 1234.5678);
                Assert.Less(Quaternion.Angle(go.transform.rotation, pose.Rotation), 0.02f);
                Assert.AreEqual(1234.567, pose.TimeFrom(1234.6), 0.0015, "taken a moment before now");
                Assert.AreEqual(1234.567, pose.TimeFrom(1234.5), 0.0015, "a clock a little behind still reads it");
                Assert.AreEqual(1234.567 + 65.536, pose.TimeFrom(1234.6 + 65.536), 0.0015, "the clock wraps every 65.5 s");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}

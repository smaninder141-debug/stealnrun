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
    /// Traffic on the host (GDD §9.1, TECH §2): 25 cars keep to their lanes, stop at red lights and for whatever is in
    /// the road, give way when turning across traffic, pull over for a siren, slide along in far mode, cannot be got
    /// into while an AI drives, and are cleared away when wrecked. What a client sees is checked with the bot client.
    /// </summary>
    public class TrafficTests : SandboxTestBase
    {
        protected override bool WithTraffic => true;

        static Balance Rules => MatchManager.Instance.Balance;
        static LaneGraph Graph => LaneGraph.Instance;

        static int Driving()
        {
            int n = 0;
            foreach (var c in TrafficCar.All)
                if (c.Mode == TrafficMode.Driving) n++;
            return n;
        }

        IEnumerator WaitForTraffic()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && Driving() >= Rules.traffic.carCount, 20f);
            Assert.AreEqual(Rules.traffic.carCount, Driving(), "the spawner fills the roads");
        }

        /// <summary>
        /// For a test that sets its own scene: every traffic car and pedestrian taken away and the spawner told to
        /// keep the roads empty (the caller puts the car count back).
        /// </summary>
        IEnumerator EmptyStreets()
        {
            yield return WaitForTraffic();
            Rules.traffic.carCount = 0;
            foreach (var c in new List<TrafficCar>(TrafficCar.All))
                if (c.Mode != TrafficMode.None) c.NetworkObject.Despawn(true);
            foreach (var p in new List<Pedestrian>(Pedestrian.All)) p.NetworkObject.Despawn(true);
            yield return null;
        }

        static int LinkInto(int stop)
        {
            int node = Graph.Stop(stop).node;
            for (int l = 0; l < Graph.LinkCount; l++)
                if (Graph.Link(l).y == node) return l;
            return -1;
        }

        static LaneGraph.Movement MovementOf(int stop, int rank)
        {
            foreach (var m in Graph.Movements)
                if (m.stop == stop && m.rank == rank) return m;
            return null;
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
        static float Kmh(TrafficCar c) => c.Vehicle.Motor.GroundSpeedKmh;

        [UnityTest]
        public IEnumerator Twenty_five_cars_drive_their_lanes_without_hitting_anything()
        {
            yield return WaitForTraffic();
            yield return new WaitForSeconds(2f);
            var start = new Dictionary<TrafficCar, float>();
            foreach (var c in TrafficCar.All)
                if (c.Mode == TrafficMode.Driving) start[c] = c.Odometer;

            float maxOff = 0f;
            string worst = "", knockedDown = null;
            int wrongWay = 0, far = 0;
            float t0 = Time.time;
            while (Time.time - t0 < 10f)
            {
                foreach (var c in start.Keys)
                {
                    if (c.OffLane > maxOff)
                    {
                        maxOff = c.OffLane;
                        var p = c.transform.position;
                        worst = $"{c.name} at ({p.x:0.0}, {p.z:0.0}) link {c.CurrentLink} inside {c.InsideMovement} hold {c.Hold} {Kmh(c):0} km/h";
                    }
                    if (c.IsFar) far++;
                    var link = Graph.Link(c.CurrentLink);
                    Vector3 lane = Graph.Point(link.y) - Graph.Point(link.x);
                    if (Kmh(c) > 8f && Vector3.Dot(c.transform.forward, lane.normalized) < 0f) wrongWay++;
                }
                foreach (var p in Pedestrian.All)
                {
                    if (!p.IsDown || knockedDown != null) continue;
                    var at = p.transform.position;
                    knockedDown = $"someone went down at ({at.x:0.0}, {at.z:0.0})";
                    foreach (var c in TrafficCar.All)
                        if (Flat(c.transform.position, at) < 8f)
                            knockedDown += $"; {c.name} {Flat(c.transform.position, at):0.0} m away, {Kmh(c):0} km/h, hold {c.Hold}";
                }
                yield return new WaitForSeconds(0.25f);
            }

            float progress = 0f;
            int moved = 0;
            foreach (var pair in start)
            {
                float d = pair.Key.Odometer - pair.Value;
                progress += d;
                if (d > 10f) moved++;
                Assert.AreEqual(pair.Key.Vehicle.Health.Max, pair.Key.Vehicle.Health.Current, 0.01f, $"{pair.Key.name} has not hit anything");
            }
            float averageKmh = progress / start.Count / 10f * 3.6f;
            Debug.Log($"[Test] traffic: {start.Count} cars, {moved} moved > 10 m in 10 s, average {averageKmh:0.0} km/h, max off lane {maxOff:0.00} m ({worst})");
            Assert.AreEqual(Rules.traffic.carCount, start.Count);
            Assert.Less(maxOff, 2.0f, "every car stays in its own lane (traffic keeps right: the lanes are the right-hand ones)");
            Assert.AreEqual(0, wrongWay, "nobody drives against their lane");
            Assert.AreEqual(0, far, "the whole Sandbox is within far range of the middle");
            Assert.GreaterOrEqual(moved, start.Count - 6, "only cars waiting at a red light stand for long");
            Assert.Greater(averageKmh, 15f);
            Assert.IsNull(knockedDown, "nobody on foot was run over");
        }

        [UnityTest]
        public IEnumerator A_car_stops_at_a_red_light_and_goes_on_green()
        {
            int saved = Rules.traffic.carCount;
            try
            {
                yield return EmptyStreets();
                Graph.ForceLight(0, 0, TrafficLight.Red);
                int link = LinkInto(0);
                var car = TrafficSpawner.Instance.ServerSpawn(link, Graph.Length(link) - 40f);
                yield return WaitUntil(() => car.ToStopLine < 6f && Kmh(car) < 0.5f, 15f);
                yield return new WaitForSeconds(1.5f);
                Debug.Log($"[Test] red light: stopped {car.ToStopLine:0.00} m before the line, {Kmh(car):0.0} km/h, hold {car.Hold}");
                Assert.AreEqual(TrafficHold.Light, car.Hold);
                Assert.That(car.ToStopLine, Is.InRange(-0.3f, 2f), "front bumper at the stop line");
                Assert.Less(Kmh(car), 0.5f);

                Graph.ForceLight(0, 0, TrafficLight.Green);
                yield return WaitUntil(() => car.InsideMovement >= 0, 5f);
                Assert.GreaterOrEqual(car.InsideMovement, 0, "on green it drives into the junction");
                yield return new WaitForSeconds(1f);
                Assert.Greater(Kmh(car), 8f);
            }
            finally
            {
                Rules.traffic.carCount = saved;
                Graph.ForceLight(0, 0, null);
            }
        }

        [UnityTest]
        public IEnumerator Cars_queue_with_a_gap_and_stop_for_a_person_in_the_road()
        {
            int saved = Rules.traffic.carCount;
            try
            {
                yield return EmptyStreets();
                Graph.ForceLight(0, 0, TrafficLight.Red);
                int link = LinkInto(0);
                float length = Graph.Length(link);
                var first = TrafficSpawner.Instance.ServerSpawn(link, length - 12f);
                yield return WaitUntil(() => Kmh(first) < 0.3f && first.ToStopLine < 3f, 10f);
                var second = TrafficSpawner.Instance.ServerSpawn(link, length - 45f);
                float from = second.Odometer;
                yield return WaitUntil(() => second.Odometer - from > 5f && Kmh(second) < 0.3f, 15f);
                yield return new WaitForSeconds(1f);
                float gap = Flat(first.transform.position, second.transform.position) -
                            (first.Vehicle.Def.size.z + second.Vehicle.Def.size.z) * 0.5f;
                Debug.Log($"[Test] queue: bumper gap {gap:0.00} m, hold {second.Hold}, first car {first.ToStopLine:0.00} m short of the line");
                Assert.That(first.ToStopLine, Is.InRange(0f, 2f), "the first car waits at the red light, short of the line");
                Assert.AreEqual(TrafficHold.Vehicle, second.Hold);
                Assert.That(gap, Is.InRange(1f, Rules.traffic.followGap + 2f), "it waits a car's gap behind");

                // Someone standing in the north road: a car coming along stops short of them.
                var avatar = PlayerAvatar.Local;
                Graph.NearestOnRoad(new Vector3(20f, 0f, 57.5f), out int northLink, out float along, out _);
                Vector3 spot = Graph.PointOn(northLink, along);
                avatar.Motor.Teleport(spot + Vector3.up * 0.1f, Quaternion.identity);
                var third = TrafficSpawner.Instance.ServerSpawn(northLink, along - 45f);
                from = third.Odometer;
                yield return WaitUntil(() => third.Odometer - from > 5f && Kmh(third) < 0.3f, 15f);
                yield return new WaitForSeconds(0.5f);
                float clear = Flat(third.transform.position, avatar.transform.position) - third.Vehicle.Def.size.z * 0.5f;
                Debug.Log($"[Test] person in the road: car stopped {clear:0.00} m short, hold {third.Hold}");
                Assert.AreEqual(TrafficHold.Person, third.Hold);
                Assert.That(clear, Is.InRange(1f, Rules.traffic.followGap + 3f));
                Assert.AreEqual(avatar.Health.Max, avatar.Health.Current, 0.01f, "not hit");
            }
            finally
            {
                Rules.traffic.carCount = saved;
                Graph.ForceLight(0, 0, null);
            }
        }

        [UnityTest]
        public IEnumerator A_car_turning_left_gives_way_to_oncoming_traffic()
        {
            int saved = Rules.traffic.carCount;
            try
            {
                yield return EmptyStreets();
                Graph.ForceLight(0, 0, TrafficLight.Green);
                Graph.ForceLight(0, 1, TrafficLight.Green);
                Graph.ForceLight(0, 2, TrafficLight.Red);
                var straight = MovementOf(0, 0); // from the west, straight on
                var left = MovementOf(1, 2);     // from the east, left into the loop: across the straight one
                Assert.IsTrue(Graph.Yields(Graph.MovementFrom(1, left.firstLink), Graph.MovementFrom(0, straight.firstLink)));

                int west = LinkInto(0), east = LinkInto(1);
                var oncoming = TrafficSpawner.Instance.ServerSpawn(west, Graph.Length(west) - 50f);
                oncoming.ServerRouteVia(straight.firstLink);
                yield return WaitUntil(() => oncoming.ToStopLine < 30f, 10f);
                var turner = TrafficSpawner.Instance.ServerSpawn(east, Graph.Length(east) - 10f);
                turner.ServerRouteVia(left.firstLink);

                bool gaveWay = false;
                float oncomingIn = -1f, turnerIn = -1f, t0 = Time.time;
                while (Time.time - t0 < 15f && (oncomingIn < 0f || turnerIn < 0f))
                {
                    if (turner.Hold == TrafficHold.Yield) gaveWay = true;
                    if (oncomingIn < 0f && oncoming.InsideMovement >= 0) oncomingIn = Time.time - t0;
                    if (turnerIn < 0f && turner.InsideMovement >= 0) turnerIn = Time.time - t0;
                    yield return null;
                }
                Debug.Log($"[Test] left turn: gave way {gaveWay}, oncoming in at {oncomingIn:0.00} s, turner in at {turnerIn:0.00} s");
                Assert.IsTrue(gaveWay, "the turner waits at its line");
                Assert.Greater(oncomingIn, 0f);
                Assert.Greater(turnerIn, oncomingIn, "the car going straight on goes first");
                Assert.AreEqual(oncoming.Vehicle.Health.Max, oncoming.Vehicle.Health.Current, 0.01f);
                Assert.AreEqual(turner.Vehicle.Health.Max, turner.Vehicle.Health.Current, 0.01f);
            }
            finally
            {
                Rules.traffic.carCount = saved;
                for (int g = 0; g < 3; g++) Graph.ForceLight(0, g, null);
            }
        }

        [UnityTest]
        public IEnumerator Traffic_pulls_over_for_a_siren_and_drives_on_after()
        {
            int saved = Rules.traffic.carCount;
            Siren siren = null;
            try
            {
                yield return EmptyStreets();
                Graph.NearestOnRoad(new Vector3(0f, 0f, 57.5f), out int link, out float along, out _);
                var car = TrafficSpawner.Instance.ServerSpawn(link, along);

                Vehicle cruiser = null;
                foreach (var v in Vehicle.All)
                    if (v.Def.police) cruiser = v;
                Assert.IsNotNull(cruiser, "the Sandbox has a police car");
                siren = cruiser.GetComponent<Siren>();
                Assert.IsNotNull(siren);
                Vector3 behind = Graph.PointOn(link, along - 30f) + new Vector3(0f, 0.3f, 1.3f); // 1.3 m left of the lane
                var body = cruiser.Motor.Body;
                body.position = behind;
                body.rotation = Quaternion.LookRotation(Vector3.right);
                cruiser.transform.SetPositionAndRotation(behind, Quaternion.LookRotation(Vector3.right));
                body.linearVelocity = Vector3.zero;
                yield return new WaitForFixedUpdate();
                siren.ServerSet(true);

                // Drive the empty cruiser (the server simulates it) up behind, keeping left, and stop 15 m short.
                bool pulled = false, stoppedAside = false;
                float t0 = Time.time, rightOfLane = 0f;
                while (Time.time - t0 < 12f && !stoppedAside)
                {
                    float gap = Flat(cruiser.transform.position, car.transform.position);
                    var m = cruiser.Motor;
                    m.Throttle = gap > 16f ? 1f : (m.ForwardSpeed > 1f ? -1f : 0f);
                    m.Handbrake = gap <= 16f && m.ForwardSpeed <= 1f;
                    float drift = cruiser.transform.position.z - (57.5f + 1.3f);
                    m.Steer = Mathf.Clamp(0.4f * drift + 1.5f * cruiser.transform.forward.z, -1f, 1f);
                    if (car.PullingOver) pulled = true;
                    rightOfLane = 57.5f - car.transform.position.z;
                    stoppedAside = pulled && Kmh(car) < 2f && rightOfLane > 1f;
                    yield return null;
                }
                Debug.Log($"[Test] siren: pulled over {pulled}, {rightOfLane:0.00} m right of the lane, {Kmh(car):0.0} km/h, hold {car.Hold}");
                Assert.IsTrue(pulled, "a siren coming up behind: pull over");
                Assert.IsTrue(stoppedAside, "to the right, and stop");
                Assert.AreEqual(TrafficHold.Siren, car.Hold);

                siren.ServerSet(false);
                yield return WaitUntil(() => !car.PullingOver && Kmh(car) > 10f, 8f);
                Assert.IsFalse(car.PullingOver, "once the siren is gone it drives on");
                Assert.Greater(Kmh(car), 10f);
                yield return WaitUntil(() => car.OffLane < 0.6f, 6f);
                Assert.Less(car.OffLane, 0.6f, "back in the middle of its lane");
            }
            finally
            {
                Rules.traffic.carCount = saved;
                if (siren != null) siren.ServerSet(false);
            }
        }

        [UnityTest]
        public IEnumerator Far_from_every_player_traffic_slides_along_its_lanes_without_physics()
        {
            yield return WaitForTraffic();
            var avatar = PlayerAvatar.Local;
            float range = Rules.civilians.farRange;
            avatar.Motor.Teleport(new Vector3(-95f, 0.1f, -95f), Quaternion.identity);
            yield return new WaitForSeconds(1.5f);

            var farOnes = new Dictionary<TrafficCar, float>();
            int near = 0;
            foreach (var c in TrafficCar.All)
            {
                if (c.Mode != TrafficMode.Driving) continue;
                float d = Flat(c.transform.position, avatar.transform.position);
                if (d > range + 5f)
                {
                    Assert.IsTrue(c.IsFar, $"{d:0} m away");
                    Assert.IsTrue(c.Vehicle.Motor.Body.isKinematic, "no physics out there");
                    farOnes[c] = c.Odometer;
                }
                else if (d < range - 5f)
                {
                    Assert.IsFalse(c.IsFar, $"{d:0} m away");
                    near++;
                }
            }
            Assert.Greater(farOnes.Count, 4, "the far side of the ring is far");
            Assert.Greater(near, 2, "the near side is not");

            yield return new WaitForSeconds(3f);
            int moved = 0;
            foreach (var pair in farOnes)
            {
                if (!pair.Key.IsFar) continue;
                if (pair.Key.Odometer - pair.Value > 3f) moved++;
                Assert.Less(pair.Key.OffLane, 0.01f, "on its lane line");
            }
            Assert.GreaterOrEqual(moved, farOnes.Count / 2, "far cars still drive (some wait at lights)");

            avatar.Motor.Teleport(new Vector3(0f, 0.1f, -22f), Quaternion.identity);
            yield return new WaitForSeconds(1.5f);
            foreach (var c in TrafficCar.All)
            {
                if (c.Mode != TrafficMode.Driving) continue;
                Assert.IsFalse(c.IsFar);
                Assert.IsFalse(c.Vehicle.Motor.Body.isKinematic, "physics back on near a player");
            }
            yield return new WaitForSeconds(2f);
            foreach (var c in farOnes.Keys)
            {
                Assert.Greater(c.transform.up.y, 0.9f, "back on its wheels, not tumbling");
                Assert.Less(c.OffLane, 2f);
            }
        }

        [UnityTest]
        public IEnumerator An_AI_driven_car_cannot_be_got_into_and_a_wreck_is_cleared_away()
        {
            yield return WaitForTraffic();
            var avatar = PlayerAvatar.Local;
            TrafficCar car = null;
            foreach (var c in TrafficCar.All)
                if (c.Mode == TrafficMode.Driving) { car = c; break; }
            Vehicle parked = null;
            foreach (var v in Vehicle.All)
                if (!v.Def.police && !v.Locked && v.GetComponent<TrafficCar>().Mode == TrafficMode.None) parked = v;
            Assert.IsFalse(car.Vehicle.CanInteract(avatar, 1000f, out _), "an AI is at the wheel (it can only be carjacked)");
            Assert.IsTrue(parked.CanInteract(avatar, 1000f, out _), "an open parked car still can be");

            car.Vehicle.Health.ApplyDamage(car.Vehicle.Health.Max + 1f);
            yield return WaitUntil(() => car.Mode == TrafficMode.Wrecked, 2f);
            Assert.AreEqual(TrafficMode.Wrecked, car.Mode);
            yield return WaitUntil(() => Driving() >= Rules.traffic.carCount, 4f);
            Assert.AreEqual(Rules.traffic.carCount, Driving(), "a new car takes its place");

            // Nobody near any more: the wreck is towed away.
            Vector3 wreck = car.transform.position;
            Vector3 away = new Vector3(-Mathf.Sign(wreck.x) * 90f, 0.1f, -Mathf.Sign(wreck.z) * 90f);
            avatar.Motor.Teleport(away, Quaternion.identity);
            yield return WaitUntil(() => car == null || !car.IsSpawned, 4f);
            Assert.IsTrue(car == null || !car.IsSpawned, "cleared once every player is far from it");
        }
    }
}

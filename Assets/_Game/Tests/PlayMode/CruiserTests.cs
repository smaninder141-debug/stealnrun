using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using StealAndRun.AI;
using StealAndRun.Heat;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>
    /// AI officers in cruisers (GDD §9.3) on the host, the lone robber's side: the cruiser at the Station road with its
    /// officer at the wheel, patrolling the lanes; nobody else gets in; getting out near a robber on foot and back in when
    /// there is nothing to do on foot; following a robber's car at heat 1, ramming it from heat 2 (a PIT at speed, head on
    /// when slow) and getting out once it stands still; shots at a cruiser with its officer in it; a burning cruiser; back at
    /// the Station with a new cruiser. Past the first test the officers on foot leave the world, so only the cruiser's
    /// officer can see or act. A ram on a car driven from another machine is checked with the bot client
    /// (`dev.bot = cruiser` with `dev.host = cruiser`).
    /// </summary>
    public class CruiserTests : SandboxTestBase
    {
        protected override bool WithPolice => true;
        protected override bool WithCruisers => true;

        // The ring road east of the Station: link 82 goes south at x 57.5, link 84 north at x 62.5, each 105 m long.
        const int SouthLane = 82, NorthLane = 84;

        static Balance Rules => MatchManager.Instance.Balance;

        Balance _rules;
        float _savedCopDownedSeconds = -1f;
        readonly List<(PoliceUnit officer, ulong attacker)> _shots = new List<(PoliceUnit, ulong)>();

        [TearDown]
        public void RestoreRules()
        {
            PoliceUnit.Shot -= OnShot;
            if (_rules != null && _savedCopDownedSeconds >= 0f) _rules.match.copDownedSeconds = _savedCopDownedSeconds;
            _rules = null;
            _savedCopDownedSeconds = -1f;
        }

        void OnShot(PoliceUnit officer, ulong attacker) => _shots.Add((officer, attacker));

        // ------------------------------------------------------------ setting the scene

        IEnumerator WaitForUnits()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && HeatSystem.Instance != null
                && PlayerAvatar.Local != null && PlayerAvatar.Local.Match.Team != Team.None
                && PoliceUnit.All.Count >= MatchManager.Instance.Balance.police.footUnits + MatchManager.Instance.Balance.police.cruiserUnits
                && Officer() != null && Officer().InCar, 10f);
            Assert.IsNotNull(MatchManager.Instance);
            Assert.AreEqual(Rules.police.footUnits + Rules.police.cruiserUnits, PoliceUnit.All.Count,
                "officers on foot, and one in each cruiser");
            Assert.IsNotNull(Officer(), "an officer has a cruiser");
        }

        /// <summary>The (first) officer with a cruiser.</summary>
        static PoliceUnit Officer()
        {
            foreach (var o in PoliceUnit.All)
                if (o != null && o.Cruiser != null) return o;
            return null;
        }

        IEnumerator StartPlay()
        {
            yield return WaitForUnits();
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
            yield return WaitUntil(() => Officer() != null && Officer().InCar, 3f);
            yield return new WaitForSeconds(0.3f);
        }

        /// <summary>The cruiser's officer alone: the officers on foot leave the world, and the pedestrians go far away.</summary>
        static PoliceUnit Alone()
        {
            var keep = Officer();
            Assert.IsNotNull(keep);
            foreach (var officer in new List<PoliceUnit>(PoliceUnit.All))
                if (officer != keep) officer.NetworkObject.Despawn(true);
            Assert.AreEqual(1, PoliceUnit.All.Count, "the officers on foot have left");
            return keep;
        }

        /// <summary>Every pedestrian to a sidewalk point at least 70 m from every one of <paramref name="centres"/>.</summary>
        static void ClearAround(params Vector3[] centres)
        {
            var graph = SidewalkGraph.Instance;
            int next = 0;
            foreach (var p in Pedestrian.All)
            {
                for (int tries = 0; tries < graph.Count; tries++)
                {
                    Vector3 point = graph.Point(next);
                    next = (next + 7) % graph.Count;
                    bool far = true;
                    foreach (var c in centres) far &= Flat(point, c) >= 70f;
                    if (!far) continue;
                    p.ServerTeleport(point);
                    break;
                }
            }
        }

        /// <summary>The cruiser at rest on <paramref name="link"/>, <paramref name="along"/> metres in, its officer at the wheel.</summary>
        static IEnumerator PlaceCruiser(PoliceUnit officer, int link, float along)
        {
            officer.Cruiser.ServerPlaceOn(link, along);
            yield return new WaitForSeconds(0.5f); // settle on the suspension
        }

        static Vehicle Find(string id)
        {
            foreach (var v in Vehicle.All)
                if (v.Def.id == id && !v.AiPolice) return v;
            return null;
        }

        /// <summary>A car of the dev lot put at <paramref name="at"/>, facing <paramref name="facing"/>, at rest.</summary>
        static IEnumerator Park(Vehicle car, Vector3 at, Quaternion facing)
        {
            var body = car.Motor.Body;
            body.position = at + Vector3.up * 0.3f;
            body.rotation = facing;
            car.transform.SetPositionAndRotation(at + Vector3.up * 0.3f, facing);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            yield return new WaitForSeconds(0.8f);
        }

        static IEnumerator EnterAsDriver(Vehicle car)
        {
            var avatar = PlayerAvatar.Local;
            avatar.Motor.Teleport(car.ExitPosition(0), Quaternion.identity);
            yield return new WaitForSeconds(0.2f);
            avatar.Interactor.Use(car);
            yield return WaitUntil(() => avatar.CurrentVehicle == car);
            Assert.AreSame(car, avatar.CurrentVehicle, "the robber is at the wheel");
        }

        static Vector3 OnLane(int link, float along) => LaneGraph.Instance.PointOn(link, along);

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        // ------------------------------------------------------------ on duty

        [UnityTest]
        public IEnumerator A_cruiser_starts_on_the_Station_road_with_its_officer_at_the_wheel_and_patrols_the_lanes()
        {
            yield return WaitForUnits();
            var officer = Officer();
            var cruiser = officer.Cruiser;
            Assert.AreEqual(Rules.police.footUnits + Rules.police.cruiserUnits, PoliceSpawner.Instance.Units.Count);
            Assert.IsTrue(officer.InCar, "at the wheel");
            Assert.IsFalse(officer.CanBeHit, "nothing hits an officer in its car");
            Assert.IsTrue(officer.CanSee, "it sees from the driver's seat");
            Assert.IsTrue(cruiser.IsAI && cruiser.Vehicle.AiPolice);

            var graph = LaneGraph.Instance;
            Assert.IsTrue(graph.NearestOnRoad(cruiser.transform.position, out int link, out _, out float off));
            Assert.Less(off, 1.5f, "on a lane");
            Assert.Greater(Vector3.Dot(cruiser.transform.forward, graph.Direction(link)), 0.9f, "going its way");
            Assert.Less(Flat(cruiser.transform.position, new Vector3(49.5f, 0f, 8f)), 25f, "on the road by the Station");

            // Nobody else gets in or opens its trunk; a player's police car in the dev lot is still for anyone.
            var avatar = PlayerAvatar.Local;
            var car = cruiser.Vehicle;
            avatar.Motor.Teleport(car.ExitPosition(0), Quaternion.identity);
            yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(car.CanInteract(avatar, 0.5f, out _), "no getting into an AI officer's cruiser");
            Assert.IsFalse(car.Trunk.CanInteract(avatar, 0.5f, out _), "nor at its trunk");
            var players = Find("vehicle.cruiser");
            Assert.IsNotNull(players, "the dev lot has a police car for players");
            Assert.IsFalse(players.AiPolice);
            avatar.Motor.Teleport(players.ExitPosition(0), Quaternion.identity);
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(players.CanInteract(avatar, 0.5f, out _), "a player's police car is still a car to get into");

            // Prep: every car is cleared and made again; the officer is back at the wheel of a new cruiser at the Station.
            var old = cruiser;
            yield return StartPlay();
            officer = Officer();
            cruiser = officer.Cruiser;
            Assert.AreNotSame(old, cruiser, "a new cruiser after the cars were cleared at Prep");
            Assert.IsTrue(officer.InCar);
            Assert.Less(Flat(cruiser.transform.position, new Vector3(49.5f, 0f, 8f)), 25f);

            // On patrol: the lanes, at traffic's speed, siren off.
            Vector3 start = cruiser.transform.position;
            float fastest = 0f;
            float t0 = Time.time;
            while (Time.time - t0 < 12f && Flat(start, cruiser.transform.position) < 40f)
            {
                fastest = Mathf.Max(fastest, cruiser.Speed);
                Assert.IsFalse(cruiser.Siren.IsOn, "siren off on patrol");
                yield return null;
            }
            Debug.Log($"[Test] patrol: {Flat(start, cruiser.transform.position):0.0} m in {Time.time - t0:0.0} s, fastest {fastest * 3.6f:0} km/h");
            Assert.Greater(Flat(start, cruiser.transform.position), 40f, "it drives off on patrol");
            Assert.Less(fastest * 3.6f, Rules.traffic.cruiseKmh * (1f + Rules.traffic.cruiseVariation) + 8f, "at traffic's speed");
            Assert.AreEqual(CruiserOrder.Patrol, cruiser.Order);
            Assert.IsFalse(cruiser.GetComponent<TrafficCar>().Piloted, "the lanes driver has the wheel");
            Assert.IsTrue(officer.InCar);
            Assert.AreEqual(PoliceState.Patrol, officer.State);
        }

        [UnityTest]
        public IEnumerator It_drives_to_a_robber_on_foot_stops_within_15_m_gets_out_and_back_in_when_there_is_nothing_to_do()
        {
            yield return StartPlay();
            var officer = Alone();
            var cruiser = officer.Cruiser;
            var avatar = PlayerAvatar.Local;
            // The robber on the road ahead of the cruiser, 45 m south.
            yield return PlaceCruiser(officer, SouthLane, 20f);
            Vector3 spot = OnLane(SouthLane, 65f) + new Vector3(2.5f, 0.1f, 0f);
            Assert.IsFalse(officer.InRobberBase(spot));
            ClearAround(spot, cruiser.transform.position);
            avatar.Motor.Teleport(spot, Quaternion.Euler(0f, 0f, 0f));
            yield return new WaitForSeconds(0.3f);

            HeatSystem.Instance.ServerSetLevel(avatar, 2, spot);
            bool siren = false;
            float gapOut = float.NaN;
            float t0 = Time.time;
            while (Time.time - t0 < 15f)
            {
                siren |= cruiser.Siren.IsOn;
                if (!officer.InCar)
                {
                    gapOut = Flat(cruiser.transform.position, avatar.transform.position);
                    break;
                }
                yield return null;
            }
            Debug.Log($"[Test] out after {Time.time - t0:0.0} s, {gapOut:0.0} m from the robber, siren {siren}");
            Assert.IsFalse(officer.InCar, "it gets out near the robber");
            Assert.IsTrue(siren, "siren on for a robber with taser heat");
            Assert.LessOrEqual(gapOut, Rules.police.dismountRange + 1f, "within 15 m");
            Assert.Greater(gapOut, 3f, "not on top of them");
            Assert.IsTrue(cruiser.Stopped, "it stopped before getting out");
            Assert.IsTrue(officer.CanBeHit, "on foot it can be hit");
            Assert.Less(Flat(officer.transform.position, cruiser.transform.position), 4f, "out beside the car");

            // On foot it is an officer on foot: the taser.
            yield return WaitUntil(() => avatar.Health.IsStunned || avatar.Health.IsDowned, 6f);
            Assert.IsTrue(avatar.Health.IsStunned || avatar.Health.IsDowned, "darted or tackled once out of the car");

            // No more heat: nothing to do on foot, so back to the car and off on patrol.
            HeatSystem.Instance.ServerSetLevel(avatar, 0, spot);
            avatar.Motor.Teleport(spot + new Vector3(0f, 0f, 30f), Quaternion.identity);
            Vector3 parked = cruiser.transform.position;
            yield return WaitUntil(() => officer.InCar, 12f);
            Assert.IsTrue(officer.InCar, "back in its cruiser");
            Assert.AreEqual(PoliceState.Patrol, officer.State);
            yield return WaitUntil(() => Flat(parked, cruiser.transform.position) > 8f, 8f);
            Assert.Greater(Flat(parked, cruiser.transform.position), 8f, "and drives on");
            Assert.IsFalse(cruiser.Siren.IsOn);
        }

        [UnityTest]
        public IEnumerator At_heat_1_it_follows_a_robbers_car_from_25_m_with_the_siren_off()
        {
            yield return StartPlay();
            var officer = Alone();
            var cruiser = officer.Cruiser;
            var sedan = Find("vehicle.sedan");
            yield return PlaceCruiser(officer, NorthLane, 5f);
            Vector3 at = OnLane(NorthLane, 50f);
            ClearAround(at, cruiser.transform.position);
            yield return Park(sedan, at, Quaternion.identity);
            yield return EnterAsDriver(sedan);
            var avatar = PlayerAvatar.Local;

            HeatSystem.Instance.ServerSetLevel(avatar, 1, at);
            yield return WaitUntil(() => cruiser.Order == CruiserOrder.Follow, 3f);
            Assert.AreEqual(CruiserOrder.Follow, cruiser.Order, "a robber's car at heat 1 is followed");
            float t0 = Time.time;
            while (Time.time - t0 < 10f)
            {
                Assert.IsFalse(cruiser.Siren.IsOn, "siren off at heat 1");
                Assert.IsTrue(officer.InCar, "it stays in the car");
                Assert.AreEqual(0, cruiser.RamContacts, "and touches nothing");
                yield return null;
            }
            float gap = Flat(cruiser.transform.position, sedan.transform.position);
            Debug.Log($"[Test] following at {gap:0.0} m, {cruiser.Speed:0.0} m/s");
            Assert.That(gap, Is.InRange(Rules.police.carFollowDistance - 6f, Rules.police.carFollowDistance + 4f), "about 25 m behind");
            Assert.Less(cruiser.Speed, 1f, "stopped behind a car that stands still");
        }

        [UnityTest]
        public IEnumerator From_heat_2_it_rams_a_slow_car_and_gets_out_once_it_stands_still()
        {
            yield return StartPlay();
            var officer = Alone();
            var cruiser = officer.Cruiser;
            var sedan = Find("vehicle.sedan");
            yield return PlaceCruiser(officer, NorthLane, 3f);
            Vector3 at = OnLane(NorthLane, 30f);
            ClearAround(at, OnLane(NorthLane, 90f), cruiser.transform.position);
            yield return Park(sedan, at, Quaternion.identity);
            yield return EnterAsDriver(sedan);
            var avatar = PlayerAvatar.Local;

            // North up the lane at about 15 km/h, under PIT speed, until rammed; then the robber lets go.
            HeatSystem.Instance.ServerSetLevel(avatar, 2, at);
            float laneX = at.x;
            bool siren = false, ramOrder = false;
            float t0 = Time.time;
            while (Time.time - t0 < 15f && cruiser.RamContacts == 0)
            {
                siren |= cruiser.Siren.IsOn;
                ramOrder |= cruiser.Order == CruiserOrder.Ram;
                Assert.IsFalse(cruiser.Pitting, "no PIT under 30 km/h");
                Drive(sedan, laneX, 15f);
                yield return null;
            }
            Hold();
            float rammedAt = Time.time - t0;
            Debug.Log($"[Test] slow car: ram order {ramOrder}, {cruiser.RamContacts} contacts after {rammedAt:0.0} s, siren {siren}");
            Assert.IsTrue(ramOrder && siren, "from heat 2: ram, siren on");
            Assert.Greater(cruiser.RamContacts, 0, "it drives into the car");

            // Rolling to a stop: once it has stood still for 2 s within 15 m, the officer gets out.
            float stillFrom = -1f;
            float t1 = Time.time;
            while (Time.time - t1 < 12f && officer.InCar)
            {
                bool still = sedan.Motor.Body.linearVelocity.magnitude < 1f && Flat(cruiser.transform.position, sedan.transform.position) <= Rules.police.dismountRange;
                if (!still) stillFrom = -1f;
                else if (stillFrom < 0f) stillFrom = Time.time;
                yield return null;
            }
            float gap = Flat(cruiser.transform.position, sedan.transform.position);
            float stoodFor = stillFrom < 0f ? -1f : Time.time - stillFrom;
            Debug.Log($"[Test] out: {!officer.InCar}, the car stood still {stoodFor:0.00} s, {gap:0.0} m away, {cruiser.RamContacts} contacts");
            Assert.IsFalse(officer.InCar, "the car stood still beside it: it got out");
            Assert.GreaterOrEqual(stoodFor, Rules.police.stoppedCarSeconds - 0.05f, "only once it had stood still for 2 s");
            Assert.LessOrEqual(gap, Rules.police.dismountRange);
            Assert.IsTrue(sedan.Health.CanBeHit, "a slow ram does not wreck a car");
        }

        /// <summary>One frame of the robber driving north up the lane at <paramref name="x"/>, at about <paramref name="kmh"/>.</summary>
        void Drive(Vehicle car, float x, float kmh)
        {
            var keys = new List<Key>();
            if (car.Motor.SpeedKmh < kmh) keys.Add(Key.W);
            float yaw = Mathf.DeltaAngle(0f, car.transform.eulerAngles.y);
            float want = Mathf.Clamp(-(car.transform.position.x - x) * 6f, -12f, 12f);
            if (yaw > want + 2f) keys.Add(Key.A);
            else if (yaw < want - 2f) keys.Add(Key.D);
            Hold(keys.ToArray());
        }

        [UnityTest]
        public IEnumerator From_heat_2_it_PITs_a_car_going_over_30_kmh()
        {
            yield return StartPlay();
            var officer = Alone();
            var cruiser = officer.Cruiser;
            var sedan = Find("vehicle.sedan");
            yield return PlaceCruiser(officer, NorthLane, 3f);
            Vector3 at = OnLane(NorthLane, 25f);
            ClearAround(at, OnLane(NorthLane, 90f), cruiser.transform.position);
            yield return Park(sedan, at, Quaternion.identity);
            yield return EnterAsDriver(sedan);
            var avatar = PlayerAvatar.Local;
            HeatSystem.Instance.ServerSetLevel(avatar, 2, at);

            // North up the lane at about 45 km/h, steering to keep on it, until the cruiser starts its PIT.
            float laneX = at.x;
            bool pit = false;
            float pitAt = -1f, yawAtPit = 0f, speedAtPit = 0f;
            float t0 = Time.time;
            while (Time.time - t0 < 14f)
            {
                if (!pit && cruiser.Pitting)
                {
                    pit = true;
                    pitAt = Time.time;
                    yawAtPit = sedan.transform.eulerAngles.y;
                    speedAtPit = sedan.Motor.SpeedKmh;
                }
                if (pit)
                {
                    Hold(); // hands off: whatever the PIT does
                    if (Time.time - pitAt > 2f) break;
                }
                else Drive(sedan, laneX, 45f);
                yield return null;
            }
            Hold();
            float turned = Mathf.Abs(Mathf.DeltaAngle(yawAtPit, sedan.transform.eulerAngles.y));
            Debug.Log($"[Test] PIT {pit} at {speedAtPit:0} km/h after {pitAt - t0:0.0} s; the car turned {turned:0} deg; {cruiser.RamContacts} contacts; robber car health {sedan.Health.Current:0}");
            Assert.IsTrue(pit, "alongside the rear quarter of a car over 30 km/h, it steers in");
            Assert.GreaterOrEqual(speedAtPit, Rules.police.pitMinKmh);
            Assert.Greater(cruiser.RamContacts, 0, "and hits it");
            Assert.Greater(turned, 25f, "the car spins");
        }

        [UnityTest]
        public IEnumerator A_shot_at_a_cruiser_with_its_officer_is_shooting_at_police_and_a_burning_cruiser_is_made_again_at_the_Station()
        {
            yield return StartPlay();
            var officer = Alone();
            var cruiser = officer.Cruiser;
            ulong me = NetworkClientId();
            PoliceUnit.Shot += OnShot;
            _shots.Clear();

            Assert.IsFalse(officer.CanBeHit);
            cruiser.Vehicle.Health.TakeHit(50f, me, Vector3.up, out _);
            Assert.AreEqual(1, _shots.Count, "a shot that hits the cruiser with its officer in it is shooting at police");
            Assert.AreSame(officer, _shots[0].officer);
            Assert.AreEqual(me, _shots[0].attacker);

            // Burning: the officer gets out and is on foot.
            cruiser.Vehicle.Health.TakeHit(100000f, me, Vector3.up, out _);
            Assert.IsTrue(cruiser.Wrecked);
            yield return WaitUntil(() => !officer.InCar, 2f);
            Assert.IsFalse(officer.InCar, "out of the burning cruiser");
            Assert.Less(Flat(officer.transform.position, cruiser.transform.position), 5f);
            Assert.IsTrue(officer.CanBeHit);
            _shots.Clear();
            cruiser.Vehicle.Health.TakeHit(10f, me, Vector3.up, out _);
            Assert.AreEqual(0, _shots.Count, "an empty cruiser is just a car");
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(officer.InCar, "it does not get back into a burned car");

            // Downed: back at the Station, at the wheel of a new cruiser.
            _rules = Rules;
            _savedCopDownedSeconds = _rules.match.copDownedSeconds;
            _rules.match.copDownedSeconds = 1f;
            officer.TakeHit(100000f, me, Vector3.up, out _);
            Assert.IsTrue(officer.IsDown);
            var wreck = cruiser;
            yield return WaitUntil(() => !officer.IsDown && officer.InCar, 4f);
            Assert.IsTrue(officer.InCar, "back at the Station in its cruiser");
            Assert.AreNotSame(wreck, officer.Cruiser, "a new one");
            Assert.IsTrue(wreck == null || !wreck.IsSpawned, "the burned one is cleared away");
            Assert.IsFalse(officer.Cruiser.Wrecked);
            Assert.Less(Flat(officer.Cruiser.transform.position, new Vector3(49.5f, 0f, 8f)), 25f);
        }

        static ulong NetworkClientId() => PlayerAvatar.Local.OwnerClientId;
    }
}

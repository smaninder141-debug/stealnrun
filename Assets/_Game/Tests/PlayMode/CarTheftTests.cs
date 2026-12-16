using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using StealAndRun.AI;
using StealAndRun.Heat;
using StealAndRun.Loot;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using UnityEngine;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>
    /// Stealing cars on the host (GDD §7): hotwiring a locked parked car, its alarm and the passers-by who phone it in,
    /// and carjacking an AI driver, who then phones that in; a locked car's trunk staying shut; a bag in hand going into
    /// the trunk; and no stealing during Prep or Results. The rest of the pedestrians are sent far away first, so
    /// only the ones a test places can see anything. What a non-host client sees is checked with the bot client
    /// (`dev.bot = theft`, and `dev.bot = watchcar` with `dev.host = carjack` for a third machine watching).
    /// </summary>
    public class CarTheftTests : SandboxTestBase
    {
        protected override bool WithTraffic => true;
        protected override bool WithWitnesses => true;

        static Balance Rules => MatchManager.Instance.Balance;
        static LaneGraph Graph => LaneGraph.Instance;

        TrafficCar _car;
        bool _refusedWhileFast;
        readonly List<Crime> _crimes = new List<Crime>();

        void OnCrime(PlayerAvatar robber, Crime crime, int id) => _crimes.Add(crime);

        /// <summary>From now on, note every crime handed out for witnesses (<see cref="HeatSystem.CrimeCommitted"/>).</summary>
        void ListenForCrimes()
        {
            _crimes.Clear();
            HeatSystem.CrimeCommitted -= OnCrime;
            HeatSystem.CrimeCommitted += OnCrime;
        }

        Balance _trafficRules;
        int _savedCarCount;

        /// <summary>
        /// How many AI cars traffic keeps on the roads, for this test only; <see cref="CleanUp"/> puts it back. (A finally
        /// in the test would be skipped when an assert in a coroutine it yields, such as <see cref="StopACar"/>, fails.)
        /// </summary>
        void SetTrafficCars(int count)
        {
            if (_trafficRules == null)
            {
                _trafficRules = Rules;
                _savedCarCount = Rules.traffic.carCount;
            }
            Rules.traffic.carCount = count;
        }

        [TearDown]
        public void CleanUp()
        {
            HeatSystem.CrimeCommitted -= OnCrime;
            if (_trafficRules != null) _trafficRules.traffic.carCount = _savedCarCount;
            _trafficRules = null;
        }

        IEnumerator StartPlay()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && HeatSystem.Instance != null
                && PlayerAvatar.Local.Match.Team != Team.None && Vehicle.All.Count >= 8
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
            yield return new WaitForSeconds(1f); // the cars are parked afresh for the match: let them settle
        }

        static CarTheft LockedCar(string id)
        {
            foreach (var t in CarTheft.All)
                if (t.Locked && t.Vehicle.Def.id == id) return t;
            Assert.Fail($"no locked {id} parked");
            return null;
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

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
        static Vector3 Flatten(Vector3 v) => new Vector3(v.x, 0f, v.z);
        static float Kmh(TrafficCar c) => c.Vehicle.Motor.GroundSpeedKmh;

        /// <summary>The Sandbox's practice bags lying loose.</summary>
        static List<LootBag> LooseBags()
        {
            var bags = new List<LootBag>();
            foreach (var b in LootBag.All)
                if (b.IsLoose && b.Source == null) bags.Add(b);
            return bags;
        }

        IEnumerator PickUp(LootBag bag)
        {
            var avatar = PlayerAvatar.Local;
            bag.ServerPickUp(avatar.OwnerClientId);
            yield return WaitUntil(() => avatar.Carry.Bag == bag, 2f);
            Assert.AreSame(bag, avatar.Carry.Bag, "the bag is in hand");
        }

        /// <summary>The local robber <paramref name="gap"/> m behind <paramref name="car"/>, facing it.</summary>
        IEnumerator StandBehind(Vehicle car, float gap)
        {
            var t = car.transform;
            Vector3 at = t.position - t.forward * (car.Def.size.z * 0.5f + gap);
            at.y = t.position.y + 0.1f;
            PlayerAvatar.Local.Motor.Teleport(at, Quaternion.LookRotation(t.forward));
            yield return new WaitForSeconds(0.4f);
        }

        static Vector3 EyeOf(Pedestrian p) =>
            p.transform.position + Vector3.up * (Rules.onFoot.standHeight * Rules.combat.eyeHeightFraction);

        static GameObject Lights(Vehicle car) => car.transform.Find("Visual/AlarmLights").gameObject;

        /// <summary>The local robber at the driver's door of <paramref name="car"/>, facing it.</summary>
        IEnumerator StandAtDoor(Vehicle car)
        {
            Vector3 door = car.ExitPosition(0);
            PlayerAvatar.Local.Motor.Teleport(door, Quaternion.LookRotation(Flatten(car.Centre - door)));
            yield return new WaitForSeconds(0.3f);
        }

        /// <summary>A pedestrian walking at <paramref name="at"/>, in plain sight of the local robber.</summary>
        IEnumerator PlaceWitness(Pedestrian witness, Vector3 at)
        {
            witness.ServerTeleport(at);
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(PedestrianMood.Walking, witness.Mood);
            Assert.IsFalse(witness.IsFar);
            Assert.IsTrue(HeatSystem.LineOfSight(EyeOf(witness), PlayerAvatar.Local, Rules.civilians.witnessRange),
                $"nothing between the witness at {witness.transform.position} and the robber at {PlayerAvatar.Local.transform.position}");
        }

        /// <summary>
        /// Empty roads, then one AI car coming along the north road that stops short of the local robber standing in
        /// its lane (<see cref="_car"/>). On the way it notes whether the car was refused for carjacking while fast.
        /// The caller has set the traffic count to 0 (<see cref="SetTrafficCars"/>).
        /// </summary>
        IEnumerator StopACar()
        {
            foreach (var c in new List<TrafficCar>(TrafficCar.All))
                if (c.Mode != TrafficMode.None) c.NetworkObject.Despawn(true);
            yield return null;
            var avatar = PlayerAvatar.Local;
            Graph.NearestOnRoad(new Vector3(20f, 0f, 57.5f), out int link, out float along, out _);
            Vector3 spot = Graph.PointOn(link, along);
            ClearAround(spot);
            avatar.Motor.Teleport(spot + Vector3.up * 0.1f, Quaternion.LookRotation(-Graph.Direction(link)));
            yield return new WaitForSeconds(0.3f);
            _car = TrafficSpawner.Instance.ServerSpawn(link, along - 45f);
            var theft = _car.GetComponent<CarTheft>();
            _refusedWhileFast = false;
            float from = _car.Odometer, deadline = Time.time + 15f;
            while (Time.time < deadline && !(_car.Odometer - from > 5f && Kmh(_car) < 0.3f))
            {
                if (_car.Vehicle.Motor.GroundVelocity.magnitude > Rules.vehicles.carjackMaxSpeed + 0.5f && theft.JobFor(avatar) == TheftJob.None)
                    _refusedWhileFast = true;
                yield return null;
            }
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(TrafficHold.Person, _car.Hold, "it stops for the robber in the road");
            Assert.AreEqual(TrafficMode.Driving, _car.Mode);
        }

        static int DrivingCars()
        {
            int n = 0;
            foreach (var c in TrafficCar.All)
                if (c.Mode == TrafficMode.Driving) n++;
            return n;
        }

        // ------------------------------------------------------------ hotwiring

        [UnityTest]
        public IEnumerator Hotwiring_a_locked_car_takes_4_seconds_starts_over_if_let_go_and_puts_the_robber_at_the_wheel()
        {
            yield return StartPlay();
            CarTheft.ForceAlarm = false;
            ListenForCrimes();
            var avatar = PlayerAvatar.Local;
            var theft = LockedCar("vehicle.muscle");
            var car = theft.Vehicle;
            var watcher = Pedestrian.All[0];
            ClearAround(car.transform.position, watcher);

            Assert.IsTrue(car.Locked);
            Assert.IsFalse(car.CanInteract(avatar, 1000f, out _), "a locked car cannot be got into");
            avatar.Match.ServerSetTeam(Team.Cops);
            Assert.IsFalse(theft.CanInteract(avatar, 1000f, out _), "cops cannot hotwire");
            avatar.Match.ServerSetTeam(Team.Robbers);

            yield return StandAtDoor(car);
            yield return PlaceWitness(watcher, new Vector3(car.ExitPosition(0).x, 0.1f, 53.5f));
            Assert.AreSame(theft, avatar.Interactor.Current, "a robber at the door is offered the hotwire");
            StringAssert.Contains("hotwire", theft.Prompt(avatar));

            // Let go half way: it starts over.
            avatar.Interactor.Hold(theft, true);
            yield return new WaitForSeconds(Rules.vehicles.hotwireSeconds * 0.5f);
            Assert.That(theft.Progress, Is.InRange(0.4f, 0.6f));
            Assert.AreEqual(avatar.OwnerClientId, theft.Thief);
            avatar.Interactor.Hold(theft, false);
            yield return null;
            Assert.AreEqual(0f, theft.Progress, "letting go starts it over");
            Assert.AreEqual(CarTheft.NoOne, theft.Thief);
            Assert.IsTrue(car.Locked);

            float start = Time.time;
            avatar.Interactor.Hold(theft, true);
            yield return WaitUntil(() => avatar.CurrentVehicle == car, Rules.vehicles.hotwireSeconds + 2f);
            float took = Time.time - start;
            avatar.Interactor.Hold(theft, false);
            Debug.Log($"[Test] hotwired in {took:0.00} s");
            Assert.AreSame(car, avatar.CurrentVehicle, "at the wheel");
            Assert.AreEqual(0, avatar.SeatIndex);
            Assert.That(took, Is.InRange(Rules.vehicles.hotwireSeconds - 0.05f, Rules.vehicles.hotwireSeconds + 0.4f), "the full time, from the start");
            Assert.IsFalse(car.Locked, "unlocked");
            Assert.IsFalse(theft.AlarmRinging, "no alarm this time");

            yield return new WaitForSeconds(Rules.civilians.callSeconds + 0.5f);
            Assert.IsFalse(watcher.IsCalling, "a quiet hotwire is no crime to phone in");
            Assert.AreEqual(0, avatar.Heat.Level);
            Assert.AreEqual(0, HeatSystem.Instance.WitnessReports.Count);
            CollectionAssert.IsEmpty(_crimes, "no crime at all for anyone to see");

            // Now it is a car like any other.
            car.RequestExitRpc(Vector3.zero, Vector3.zero);
            yield return WaitUntil(() => avatar.CurrentVehicle == null);
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(car.CanInteract(avatar, 0f, out _), "anyone can get in now");
            Assert.IsFalse(theft.CanInteract(avatar, 0f, out _), "nothing left to hotwire");
        }

        [UnityTest]
        public IEnumerator A_car_alarm_rings_and_passers_by_who_see_the_thief_at_or_in_the_car_phone_it_in_once()
        {
            yield return StartPlay();
            CarTheft.ForceAlarm = true;
            var avatar = PlayerAvatar.Local;
            var theft = LockedCar("vehicle.compact");
            var car = theft.Vehicle;
            var first = Pedestrian.All[0];
            var second = Pedestrian.All[1];
            ClearAround(car.transform.position, first); // the second one too, until it comes along

            yield return StandAtDoor(car);
            yield return PlaceWitness(first, new Vector3(-40f, 0.1f, 53.5f));
            Assert.IsFalse(theft.AlarmRinging);

            float start = Time.time;
            avatar.Interactor.Hold(theft, true);
            yield return null;
            Assert.IsTrue(theft.AlarmRinging, "the alarm goes off as the hotwiring starts");
            Assert.That(theft.AlarmLeft, Is.InRange(Rules.vehicles.alarmSeconds - 0.5f, Rules.vehicles.alarmSeconds + 0.01f));
            yield return WaitUntil(() => first.IsCalling, 1f);
            Assert.IsTrue(first.IsCalling, $"a passer-by who sees it gets the phone out (mood {first.Mood})");
            Assert.AreEqual(avatar.OwnerClientId, first.CallingAbout);
            bool lit = false;
            for (float until = Time.time + 1f; Time.time < until; ) { lit |= Lights(car).activeSelf; yield return null; }
            Assert.IsTrue(lit, "the lights flash");

            yield return WaitUntil(() => avatar.CurrentVehicle == car, Rules.vehicles.hotwireSeconds + 1f);
            avatar.Interactor.Hold(theft, false);
            Assert.AreSame(car, avatar.CurrentVehicle, "the alarm does not stop the hotwiring");
            yield return WaitUntil(() => avatar.Heat.Level > 0, 2f);
            float called = Time.time - start;
            Debug.Log($"[Test] alarm call through after {called:0.00} s");
            Assert.AreEqual(1, avatar.Heat.Level, "a hotwire with alarm: +1");
            Assert.That(called, Is.InRange(Rules.civilians.callSeconds - 0.1f, Rules.civilians.callSeconds + 0.8f));
            var reports = HeatSystem.Instance.WitnessReports;
            Assert.AreEqual(1, reports.Count);
            Assert.AreEqual((byte)Crime.HotwireAlarm, reports[0].Crime);

            // Still ringing, the thief sitting in the car: someone who comes along now phones it in too. It counts once.
            second.ServerTeleport(new Vector3(-41f, 0.1f, 50f));
            Assert.IsTrue(HeatSystem.LineOfSight(EyeOf(second), avatar, Rules.civilians.witnessRange), "the second one can see the thief");
            yield return WaitUntil(() => second.IsCalling, 1f);
            Assert.IsTrue(second.IsCalling, $"the alarm rings on and the thief is in the car (mood {second.Mood})");
            yield return WaitUntil(() => reports.Count >= 2, Rules.civilians.callSeconds + 1f);
            Assert.AreEqual(2, reports.Count, "a second call");
            Assert.AreEqual(1, avatar.Heat.Level, "the same crime counts once");
            Assert.IsTrue(theft.AlarmRinging);
        }

        [UnityTest]
        public IEnumerator A_car_alarm_stops_after_its_time_and_each_car_rolls_for_it_once()
        {
            yield return StartPlay();
            float saved = Rules.vehicles.alarmSeconds;
            try
            {
                Rules.vehicles.alarmSeconds = 1.5f;
                CarTheft.ForceAlarm = true;
                var avatar = PlayerAvatar.Local;
                var theft = LockedCar("vehicle.suv");
                var car = theft.Vehicle;
                ClearAround(car.transform.position);
                yield return StandAtDoor(car);

                avatar.Interactor.Hold(theft, true);
                yield return null;
                Assert.IsTrue(theft.AlarmRinging);
                yield return new WaitForSeconds(0.5f);
                avatar.Interactor.Hold(theft, false);
                yield return null;
                Assert.IsTrue(car.Locked, "walked away: still locked");
                Assert.IsTrue(theft.AlarmRinging, "and still ringing");
                yield return WaitUntil(() => !theft.AlarmRinging, 2f);
                Assert.IsFalse(theft.AlarmRinging, "quiet after its time");
                yield return null;
                Assert.IsFalse(Lights(car).activeSelf, "the lights stop");

                avatar.Interactor.Hold(theft, true);
                yield return new WaitForSeconds(0.3f);
                Assert.IsFalse(theft.AlarmRinging, "trying again does not set it off again: each car rolls once");
                avatar.Interactor.Hold(theft, false);
                Assert.AreEqual(0, avatar.Heat.Level, "nobody saw it");
            }
            finally
            {
                Rules.vehicles.alarmSeconds = saved;
            }
        }

        // ------------------------------------------------------------ carjacking

        [UnityTest]
        public IEnumerator Carjacking_stops_the_car_pulls_the_driver_out_and_the_driver_phones_it_in()
        {
            yield return StartPlay();
            SetTrafficCars(0);
            yield return StopACar();
            var avatar = PlayerAvatar.Local;
            var car = _car;
            var vehicle = car.Vehicle;
            var theft = car.GetComponent<CarTheft>();
            Assert.IsTrue(_refusedWhileFast, "a car going faster than the limit cannot be carjacked");
            Assert.AreEqual(TheftJob.Carjack, theft.JobFor(avatar), "stopped: it can");
            Assert.IsFalse(vehicle.CanInteract(avatar, 1000f, out _), "no getting in while the AI drives");
            avatar.Match.ServerSetTeam(Team.Cops);
            Assert.IsFalse(theft.CanInteract(avatar, 1000f, out _), "cops cannot carjack");
            avatar.Match.ServerSetTeam(Team.Robbers);

            // Traffic keeps one car on the roads from now on: this one, until it is taken.
            SetTrafficCars(1);
            Vector3 door = vehicle.ExitPosition(0);
            avatar.Motor.Teleport(door, Quaternion.LookRotation(Flatten(vehicle.Centre - door)));
            float start = Time.time, fastest = 0f;
            avatar.Interactor.Hold(theft, true);
            while (avatar.CurrentVehicle != vehicle && Time.time - start < 3f)
            {
                fastest = Mathf.Max(fastest, Kmh(car));
                yield return null;
            }
            float took = Time.time - start;
            avatar.Interactor.Hold(theft, false);
            Debug.Log($"[Test] carjacked in {took:0.00} s, car at most {fastest:0.0} km/h meanwhile");
            Assert.AreSame(vehicle, avatar.CurrentVehicle, "at the wheel");
            Assert.AreEqual(0, avatar.SeatIndex);
            Assert.That(took, Is.InRange(Rules.vehicles.carjackSeconds - 0.05f, Rules.vehicles.carjackSeconds + 0.4f));
            Assert.Less(fastest, 1f, "the car stays put while the driver is pulled out");
            Assert.AreEqual(TrafficMode.None, car.Mode, "no AI drives it any more");

            Pedestrian driver = null;
            foreach (var p in Pedestrian.All)
                if (Flat(p.transform.position, door) < 4f) driver = p;
            Assert.IsNotNull(driver, "the driver is out on foot by the door");
            Assert.IsTrue(driver.IsCalling, $"and phones it in (mood {driver.Mood})");
            Assert.AreEqual(avatar.OwnerClientId, driver.CallingAbout);

            // The robber sits there: the call goes through.
            yield return WaitUntil(() => avatar.Heat.Level > 0, Rules.civilians.callSeconds + 1f);
            Assert.AreEqual(1, avatar.Heat.Level, "carjacking: +1");
            var reports = HeatSystem.Instance.WitnessReports;
            Assert.AreEqual((byte)Crime.Carjacking, reports[reports.Count - 1].Crime);

            // Traffic puts another car on the roads in its place.
            yield return WaitUntil(() => DrivingCars() >= 1, 3f);
            Assert.AreEqual(1, DrivingCars(), "another car takes its place");
            foreach (var c in TrafficSpawner.Instance.Cars) Assert.AreNotSame(car, c, "it is no longer traffic");

            // An ordinary car now.
            vehicle.RequestExitRpc(Vector3.zero, Vector3.zero);
            yield return WaitUntil(() => avatar.CurrentVehicle == null);
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(vehicle.CanInteract(avatar, 0f, out _), "anyone can get in now");
            Assert.IsFalse(theft.CanInteract(avatar, 0f, out _), "nothing to carjack");
        }

        [UnityTest]
        public IEnumerator Letting_go_of_a_carjacking_lets_the_driver_drive_on()
        {
            yield return StartPlay();
            SetTrafficCars(0);
            yield return StopACar();
            var avatar = PlayerAvatar.Local;
            var car = _car;
            var theft = car.GetComponent<CarTheft>();
            Vector3 door = car.Vehicle.ExitPosition(0);
            avatar.Motor.Teleport(door, Quaternion.LookRotation(Flatten(car.Vehicle.Centre - door)));
            ListenForCrimes();
            avatar.Interactor.Hold(theft, true);
            yield return new WaitForSeconds(Rules.vehicles.carjackSeconds * 0.5f);
            Assert.AreEqual(TrafficHold.Carjack, car.Hold, "held still");
            avatar.Interactor.Hold(theft, false);
            yield return null;
            Assert.IsNull(avatar.CurrentVehicle);
            Assert.AreEqual(CarTheft.NoOne, theft.Thief);
            Assert.AreEqual(TrafficMode.Driving, car.Mode);

            avatar.Motor.Teleport(new Vector3(door.x, 0.1f, 53.5f), Quaternion.identity); // off the road
            yield return WaitUntil(() => Kmh(car) > 8f, 6f);
            Assert.Greater(Kmh(car), 8f, "the driver drives on");
            Assert.AreEqual(0, avatar.Heat.Level, "no crime");
            CollectionAssert.IsEmpty(_crimes, "no carjacking for anyone to see");
            foreach (var p in Pedestrian.All) Assert.IsFalse(p.IsCalling, $"{p.name} has nothing to phone in");
        }

        // ------------------------------------------------------------ trunks and bags

        [UnityTest]
        public IEnumerator A_locked_cars_trunk_is_shut_until_it_is_hotwired()
        {
            yield return WaitUntil(() => LootBag.All.Count >= 4, 10f);
            yield return StartPlay();
            CarTheft.ForceAlarm = false;
            var avatar = PlayerAvatar.Local;
            var theft = LockedCar("vehicle.suv");
            var car = theft.Vehicle;
            var search = car.GetComponent<TrunkSearch>();
            var bag = LooseBags()[0];
            ClearAround(car.transform.position);

            // Locked: no bag goes in, by hand or thrown, and no cop searches it.
            yield return PickUp(bag);
            yield return StandBehind(car, 1.2f);
            Assert.IsFalse(car.Trunk.CanInteract(avatar, 0f, out _), "no loading a locked trunk");
            Assert.IsFalse(car.Trunk.ServerLoad(bag), "the server refuses it too");
            avatar.Carry.Throw(car.transform.forward - Vector3.up * 0.3f);
            yield return WaitUntil(() => !avatar.Carry.IsCarrying, 2f);
            yield return new WaitForSeconds(1.5f);
            Assert.IsFalse(bag.IsStowed, "a bag thrown at a locked trunk does not go in");
            avatar.Match.ServerSetTeam(Team.Cops);
            yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(search.CanInteract(avatar, 0f, out _), "no searching a locked trunk");
            avatar.Match.ServerSetTeam(Team.Robbers);
            yield return new WaitForSeconds(0.3f);

            // Hotwired: a trunk like any other.
            yield return StandAtDoor(car);
            avatar.Interactor.Hold(theft, true);
            yield return WaitUntil(() => avatar.CurrentVehicle == car, Rules.vehicles.hotwireSeconds + 2f);
            avatar.Interactor.Hold(theft, false);
            Assert.AreSame(car, avatar.CurrentVehicle, "hotwired");
            car.RequestExitRpc(Vector3.zero, Vector3.zero);
            yield return WaitUntil(() => avatar.CurrentVehicle == null);
            yield return PickUp(bag);
            yield return StandBehind(car, 1.2f);
            Assert.IsTrue(car.Trunk.CanInteract(avatar, 0f, out _), "now a bag can be put in");
            avatar.Carry.Throw(car.transform.forward - Vector3.up * 0.3f);
            yield return WaitUntil(() => bag.IsStowed, 3f);
            Assert.AreEqual(car.NetworkObjectId, bag.StowedIn, "and a thrown one lands in it");
            avatar.Match.ServerSetTeam(Team.Cops);
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(search.CanInteract(avatar, 0f, out _), "and a cop can search it");
            avatar.Match.ServerSetTeam(Team.Robbers);
        }

        [UnityTest]
        public IEnumerator Hotwiring_with_a_bag_in_hand_puts_it_in_the_trunk_but_not_when_the_trunk_is_full()
        {
            yield return WaitUntil(() => LootBag.All.Count >= 4, 10f);
            yield return StartPlay();
            CarTheft.ForceAlarm = false;
            var avatar = PlayerAvatar.Local;
            var bags = LooseBags();
            Assert.GreaterOrEqual(bags.Count, 4, "the Sandbox's practice bags");

            // The bag goes into the trunk as the robber takes the wheel.
            var compact = LockedCar("vehicle.compact");
            ClearAround(compact.Vehicle.transform.position);
            yield return PickUp(bags[0]);
            yield return StandAtDoor(compact.Vehicle);
            Assert.AreSame(compact, avatar.Interactor.Current, "offered with a bag in hand");
            StringAssert.Contains("the bag goes in the trunk", compact.Prompt(avatar));
            avatar.Interactor.Hold(compact, true);
            yield return WaitUntil(() => avatar.CurrentVehicle == compact.Vehicle, Rules.vehicles.hotwireSeconds + 2f);
            avatar.Interactor.Hold(compact, false);
            Assert.AreSame(compact.Vehicle, avatar.CurrentVehicle, "at the wheel");
            Assert.AreEqual(0, avatar.SeatIndex);
            Assert.IsFalse(avatar.Carry.IsCarrying, "the bag left the robber's hands");
            Assert.AreEqual(compact.Vehicle.NetworkObjectId, bags[0].StowedIn, "into the trunk");
            compact.Vehicle.RequestExitRpc(Vector3.zero, Vector3.zero);
            yield return WaitUntil(() => avatar.CurrentVehicle == null);

            // In play a locked car's trunk is always empty; it is filled here unlocked, to reach the rule.
            var muscle = LockedCar("vehicle.muscle");
            var car = muscle.Vehicle;
            int room = car.Trunk.Capacity;
            muscle.ServerSetLocked(false);
            for (int i = 1; i <= room; i++) Assert.IsTrue(car.Trunk.ServerLoad(bags[i]), "filling the trunk");
            muscle.ServerSetLocked(true);
            Assert.IsFalse(car.Trunk.HasRoom);
            ClearAround(car.transform.position);
            yield return PickUp(bags[room + 1]);
            yield return StandAtDoor(car);
            Assert.IsFalse(muscle.CanInteract(avatar, 1000f, out _), "a full trunk: nowhere for the bag");
            avatar.Interactor.Hold(muscle, true);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(CarTheft.NoOne, muscle.Thief, "the server refuses it too");
            avatar.Interactor.Hold(muscle, false);
            avatar.Carry.LetGo(false);
            yield return WaitUntil(() => !avatar.Carry.IsCarrying, 2f);
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(muscle.CanInteract(avatar, 0f, out _), "hands empty: it can be hotwired");
        }

        // ------------------------------------------------------------ match phases

        [UnityTest]
        public IEnumerator Nothing_is_stolen_during_Prep_or_Results()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && HeatSystem.Instance != null
                && PlayerAvatar.Local.Match.Team != Team.None && Vehicle.All.Count >= 8, 10f);
            var match = MatchManager.Instance;
            var avatar = PlayerAvatar.Local;
            avatar.Match.RequestReadyRpc(true);
            yield return null;
            match.RequestStartRpc();
            yield return WaitUntil(() => match.Phase == MatchPhase.Prep);
            yield return new WaitForSeconds(1f); // the cars are parked afresh for the match: let them settle
            Assert.AreEqual(Team.Robbers, avatar.Match.Team);
            CarTheft.ForceAlarm = false;
            SetTrafficCars(0);
            yield return StopACar();
            var parked = LockedCar("vehicle.pickup");
            var jack = _car.GetComponent<CarTheft>();

            // Prep: both jobs are there, neither is allowed.
            Assert.AreEqual(MatchPhase.Prep, match.Phase, "still Prep");
            Assert.AreEqual(TheftJob.Hotwire, parked.JobFor(avatar));
            Assert.AreEqual(TheftJob.Carjack, jack.JobFor(avatar));
            Assert.IsFalse(parked.CanInteract(avatar, 1000f, out _), "no hotwiring in Prep");
            Assert.IsFalse(jack.CanInteract(avatar, 1000f, out _), "no carjacking in Prep");
            avatar.Interactor.Hold(jack, true);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(CarTheft.NoOne, jack.Thief, "the server refuses a hold in Prep");
            Assert.AreEqual(TrafficHold.Person, _car.Hold);
            avatar.Interactor.Hold(jack, false);

            // Play: both allowed.
            match.ServerSkipPhase();
            yield return WaitUntil(() => match.Phase == MatchPhase.Play);
            Assert.IsTrue(parked.CanInteract(avatar, 1000f, out _), "hotwiring in Play");
            Assert.IsTrue(jack.CanInteract(avatar, 1000f, out _), "carjacking in Play");
            avatar.Interactor.Hold(jack, true);
            yield return new WaitForSeconds(Rules.vehicles.carjackSeconds * 0.4f);
            Assert.AreEqual(avatar.OwnerClientId, jack.Thief, "pulling the driver out");

            // Results, half way through: it stops, and nothing can be started.
            match.ServerSkipPhase();
            yield return WaitUntil(() => match.Phase == MatchPhase.Results);
            yield return null;
            yield return null;
            Assert.AreEqual(CarTheft.NoOne, jack.Thief, "the match is over: it stops");
            Assert.AreEqual(0f, jack.Progress);
            Assert.IsNull(avatar.CurrentVehicle);
            Assert.AreEqual(TrafficMode.Driving, _car.Mode, "the AI still drives it");
            avatar.Interactor.Hold(jack, false);
            Assert.AreEqual(TheftJob.Hotwire, parked.JobFor(avatar));
            Assert.AreEqual(TheftJob.Carjack, jack.JobFor(avatar));
            Assert.IsFalse(parked.CanInteract(avatar, 1000f, out _), "no hotwiring in Results");
            Assert.IsFalse(jack.CanInteract(avatar, 1000f, out _), "no carjacking in Results");
        }
    }
}

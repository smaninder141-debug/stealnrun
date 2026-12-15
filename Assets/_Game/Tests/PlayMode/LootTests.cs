using System.Collections;
using NUnit.Framework;
using StealAndRun.Loot;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>Loot bags: carrying, dropping, throwing and going home (GDD §4.2). Host side; the bot checks it from a client.</summary>
    public class LootTests : SandboxTestBase
    {
        IEnumerator WaitForBags()
        {
            yield return WaitUntil(() => LootBag.All.Count >= 4);
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(4, LootBag.All.Count);
        }

        static LootBag Bag(LootCategory category)
        {
            foreach (var b in LootBag.All) if (b.Category == category) return b;
            return null;
        }

        /// <summary>Stand a metre from a bag and pick it up.</summary>
        IEnumerator Grab(LootBag bag)
        {
            var avatar = PlayerAvatar.Local;
            avatar.Motor.Teleport(bag.transform.position + new Vector3(0f, -0.2f, -1.1f), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(bag, avatar.Interactor.Current, "the bag is offered for pick-up");
            avatar.Interactor.Use(bag);
            yield return WaitUntil(() => avatar.Carry.IsCarrying, 2f);
        }

        [UnityTest]
        public IEnumerator Loot_starts_on_the_ground_with_a_value_and_a_category()
        {
            yield return WaitForBags();
            var cash = Bag(LootCategory.Cash);
            Assert.AreEqual(1200, cash.Value);
            Assert.IsFalse(cash.IsCarried);
            Assert.AreEqual(3500, Bag(LootCategory.Jewelry).Value);
        }

        [UnityTest]
        public IEnumerator A_carried_bag_slows_you_forbids_sprint_and_big_guns_and_rides_in_the_trunk_of_a_car_you_enter()
        {
            yield return WaitForBags();
            var avatar = PlayerAvatar.Local;
            var bag = Bag(LootCategory.Cash);
            yield return Grab(bag);

            Assert.IsTrue(avatar.Carry.IsCarrying);
            Assert.AreEqual(avatar.OwnerClientId, bag.Carrier);
            yield return new WaitForSeconds(0.3f);
            Assert.Less(Vector3.Distance(bag.transform.position, avatar.transform.position), 1.2f, "the bag rides on the carrier's back");

            avatar.Weapons.Equip(3);
            yield return new WaitForSeconds(0.2f);
            Assert.IsNull(avatar.Weapons.Equipped, "no rifle with a bag");
            avatar.Weapons.Equip(0);
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual("Pistol", avatar.Weapons.Equipped.displayName, "pistols are fine");
            avatar.Weapons.Equip(-1);

            Hold(Key.W, Key.LeftShift);
            float speed = 0f;
            yield return MeasureSpeed(v => speed = v);
            Hold();
            Assert.AreEqual(5.0f * 0.75f, speed, 0.25f, "run speed x0.75, and Shift does nothing");

            yield return WaitUntil(() => Vehicle.All.Count >= 4);
            var sedan = Car("vehicle.sedan");
            avatar.Motor.Teleport(sedan.ExitPosition(0), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            PlayerAvatar.Local.Interactor.Use(sedan);
            yield return WaitUntil(() => avatar.CurrentVehicle == sedan, 2f);
            Assert.AreEqual(sedan, avatar.CurrentVehicle, "a bag in hand does not stop you getting in");
            Assert.IsFalse(avatar.Carry.IsCarrying, "the bag left your hands");
            Assert.AreEqual(sedan.NetworkObjectId, bag.StowedIn, "it went into the trunk");
            Assert.AreEqual(1, sedan.Trunk.Count);
        }

        // ------------------------------------------------------------ trunks (M5.2)

        static Vehicle Car(string id)
        {
            foreach (var v in Vehicle.All) if (v.Def.id == id) return v;
            Assert.Fail("no " + id + " in the Sandbox");
            return null;
        }

        /// <summary>Stand on the ground behind a car, facing it, <paramref name="gap"/> metres from its back.</summary>
        IEnumerator StandBehind(Vehicle car, float gap)
        {
            var t = car.transform;
            Vector3 at = t.position - t.forward * (car.Def.size.z * 0.5f + gap);
            at.y = t.position.y + 0.1f;
            PlayerAvatar.Local.Motor.Teleport(at, Quaternion.LookRotation(t.forward));
            yield return new WaitForSeconds(0.4f);
        }

        [UnityTest]
        public IEnumerator A_trunk_takes_bags_up_to_its_size_and_gives_them_back()
        {
            yield return WaitForBags();
            yield return WaitUntil(() => Vehicle.All.Count >= 4);
            var avatar = PlayerAvatar.Local;
            var sports = Car("vehicle.sports");
            Assert.AreEqual(1, sports.Trunk.Capacity, "a sports car holds one bag (GDD §7)");
            Assert.AreEqual(8, Car("vehicle.van").Trunk.Capacity);

            var cash = Bag(LootCategory.Cash);
            yield return Grab(cash);
            yield return StandBehind(sports, 0.6f);
            Assert.AreEqual(sports.Trunk, avatar.Interactor.Current, "the trunk is offered at the back of the car");
            Assert.AreNotEqual(sports, avatar.Interactor.Current, "the trunk comes before the door");
            avatar.Interactor.Use(sports.Trunk);
            yield return WaitUntil(() => cash.IsStowed, 2f);
            Assert.IsFalse(avatar.Carry.IsCarrying);
            Assert.AreEqual(1, sports.Trunk.Count);
            Assert.IsFalse(cash.GetComponent<Collider>().enabled, "a stowed bag is out of the physics world");

            // It does not go home while it sits in a trunk.
            LootBag.GroundSecondsOverride = 1f;
            try { yield return new WaitForSeconds(2f); }
            finally { LootBag.GroundSecondsOverride = null; }
            Assert.IsTrue(cash.IsStowed, "a bag in a trunk does not time out");

            // Full: a second bag is refused at the back and at the door.
            var jewelry = Bag(LootCategory.Jewelry);
            yield return Grab(jewelry);
            yield return StandBehind(sports, 0.6f);
            Assert.AreNotEqual(sports.Trunk, avatar.Interactor.Current, "no offer from a full trunk");
            avatar.Interactor.Use(sports.Trunk);
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(avatar.Carry.IsCarrying, "a full trunk refuses the bag");
            avatar.Motor.Teleport(sports.ExitPosition(0), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            PlayerAvatar.Local.Interactor.Use(sports);
            yield return new WaitForSeconds(0.4f);
            Assert.IsNull(avatar.CurrentVehicle, "a full trunk means no getting in with a bag");
            avatar.Carry.LetGo(false);
            yield return WaitUntil(() => !avatar.Carry.IsCarrying, 2f);

            // Hands empty: Interact at the back takes the bag out again.
            yield return StandBehind(sports, 0.6f);
            Assert.AreEqual(sports.Trunk, avatar.Interactor.Current, "an emptyhanded robber can unload");
            avatar.Interactor.Use(sports.Trunk);
            yield return WaitUntil(() => avatar.Carry.IsCarrying, 2f);
            Assert.AreEqual(cash, avatar.Carry.Bag);
            Assert.IsTrue(sports.Trunk.IsEmpty);
            Assert.IsTrue(cash.GetComponent<Collider>().enabled);
        }

        [UnityTest]
        public IEnumerator Interact_prefers_a_bag_to_a_trunk_to_a_door_and_the_server_checks_reach()
        {
            yield return WaitForBags();
            yield return WaitUntil(() => Vehicle.All.Count >= 4);
            var avatar = PlayerAvatar.Local;
            var sedan = Car("vehicle.sedan");
            var cash = Bag(LootCategory.Cash);

            // Empty hands beside the car's door: the door is the only thing on offer.
            avatar.Motor.Teleport(sedan.ExitPosition(0), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(sedan, avatar.Interactor.Current, "the door is offered");

            // A bag at the back of the car: the bag first, then (bag in hand) the trunk, before the door.
            yield return Grab(cash);
            avatar.Carry.LetGo(false);
            yield return WaitUntil(() => cash.IsLoose, 2f);
            yield return StandBehind(sedan, 0.6f);
            cash.ServerRelease(avatar.transform.position + avatar.transform.forward * 0.6f + Vector3.up * 0.3f, Vector3.zero);
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(cash, avatar.Interactor.Current, "a bag on the ground comes first");
            avatar.Interactor.Use(cash);
            yield return WaitUntil(() => avatar.Carry.IsCarrying, 2f);
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(sedan.Trunk, avatar.Interactor.Current, "with the bag in hand, the trunk before the door");
            avatar.Carry.LetGo(false);
            yield return WaitUntil(() => !avatar.Carry.IsCarrying, 2f);

            // Asking from far away is refused by the server, whatever the client claims.
            avatar.Motor.Teleport(cash.transform.position + new Vector3(8f, 0f, 0f), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            Assert.AreNotEqual(cash, avatar.Interactor.Current, "the bag is out of reach");
            avatar.Interactor.Use(cash);
            yield return new WaitForSeconds(0.4f);
            Assert.IsFalse(cash.IsCarried, "too far: the server refuses");
        }

        [UnityTest]
        public IEnumerator A_bag_thrown_at_the_back_of_a_car_lands_in_the_trunk()
        {
            yield return WaitForBags();
            yield return WaitUntil(() => Vehicle.All.Count >= 4);
            var avatar = PlayerAvatar.Local;
            var sedan = Car("vehicle.sedan");
            var cash = Bag(LootCategory.Cash);
            yield return Grab(cash);
            yield return StandBehind(sedan, 2f);
            avatar.Carry.Throw(sedan.transform.forward - Vector3.up * 0.3f);
            yield return WaitUntil(() => cash.IsStowed, 3f);
            Assert.AreEqual(sedan.NetworkObjectId, cash.StowedIn, "caught by the sedan's trunk");
        }

        [UnityTest]
        public IEnumerator A_bag_in_a_trunk_travels_with_the_car_and_goes_home_if_the_car_is_removed()
        {
            yield return WaitForBags();
            yield return WaitUntil(() => Vehicle.All.Count >= 4);
            var avatar = PlayerAvatar.Local;
            var sedan = Car("vehicle.sedan");
            var cash = Bag(LootCategory.Cash);
            Vector3 home = cash.Home;
            yield return Grab(cash);
            yield return StandBehind(sedan, 0.6f);
            avatar.Interactor.Use(sedan.Trunk);
            yield return WaitUntil(() => cash.IsStowed, 2f);

            // Push the car away: the bag goes along.
            var body = sedan.Motor.Body;
            Vector3 moved = body.position + sedan.transform.right * 12f;
            body.position = moved;
            sedan.transform.position = moved;
            yield return new WaitForSeconds(0.5f);
            Assert.Less(Vector3.Distance(cash.transform.position, sedan.Trunk.LoadPoint), 0.5f, "the bag stays with the car");

            sedan.NetworkObject.Despawn(true);
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(cash.IsStowed);
            Assert.Less(Vector3.Distance(cash.transform.position, home), 1f, "back at its source when the car is gone");
        }

        [UnityTest]
        public IEnumerator A_bag_can_be_dropped_or_thrown_and_only_one_can_be_carried()
        {
            yield return WaitForBags();
            var avatar = PlayerAvatar.Local;
            var cash = Bag(LootCategory.Cash);
            yield return Grab(cash);

            // A second bag cannot be taken.
            var jewelry = Bag(LootCategory.Jewelry);
            avatar.Interactor.Use(jewelry);
            yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(jewelry.IsCarried, "one bag at a time");

            Vector3 at = avatar.transform.position;
            avatar.Carry.LetGo(false);
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(avatar.Carry.IsCarrying);
            Assert.IsFalse(cash.IsCarried);
            Assert.Less(Vector3.Distance(cash.transform.position, at), 1.6f, "dropped at the feet");

            yield return Grab(cash);
            Vector3 from = avatar.transform.position;
            avatar.Carry.LetGo(true);
            yield return new WaitForSeconds(2f);
            Assert.IsFalse(avatar.Carry.IsCarrying);
            float flown = Vector3.ProjectOnPlane(cash.transform.position - from, Vector3.up).magnitude;
            Assert.Greater(flown, 4f, "a throw goes a good few metres");
            Assert.Less(flown, 14f);
        }

        [UnityTest]
        public IEnumerator A_bag_left_on_the_ground_goes_home_unpaid()
        {
            yield return WaitForBags();
            var avatar = PlayerAvatar.Local;
            var cash = Bag(LootCategory.Cash);
            Vector3 home = cash.Home;
            yield return Grab(cash);
            avatar.Motor.Teleport(new Vector3(-10f, 0.1f, -22f), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            LootBag.GroundSecondsOverride = 2f;
            try
            {
                avatar.Carry.LetGo(false);
                yield return new WaitForSeconds(1f);
                Assert.Greater(Vector3.Distance(cash.transform.position, home), 5f, "lying where it was dropped");
                yield return new WaitForSeconds(2.5f);
                Assert.Less(Vector3.Distance(cash.transform.position, home), 1f, "back at its source");
                Assert.IsFalse(cash.IsCarried);
            }
            finally { LootBag.GroundSecondsOverride = null; }
        }

        [UnityTest]
        public IEnumerator Going_down_or_being_busted_drops_the_bag()
        {
            yield return WaitForBags();
            var avatar = PlayerAvatar.Local;
            var cash = Bag(LootCategory.Cash);
            yield return Grab(cash);
            Assert.IsTrue(avatar.Health.ApplyDamage(500f));
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(avatar.Carry.IsCarrying, "a downed robber drops the bag");
            Assert.IsFalse(cash.IsCarried);

            avatar.Health.ServerRespawn();
            yield return new WaitForSeconds(0.5f);
            var jewelry = Bag(LootCategory.Jewelry);
            yield return Grab(jewelry);
            Assert.IsTrue(avatar.Carry.IsCarrying);
            avatar.Health.ServerBust(3f);
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(avatar.Carry.IsCarrying, "a busted robber drops the bag");
        }
    }
}

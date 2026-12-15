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
            Assert.AreEqual(bag, avatar.Carry.Candidate, "the bag is offered for pick-up");
            avatar.Carry.PickUp(bag);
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
        public IEnumerator A_carried_bag_slows_you_forbids_sprint_and_big_guns_and_cars()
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
            Vehicle sedan = null;
            foreach (var v in Vehicle.All) if (v.Def.id == "vehicle.sedan") sedan = v;
            avatar.Motor.Teleport(sedan.ExitPosition(0), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            sedan.RequestEnterRpc();
            yield return new WaitForSeconds(0.4f);
            Assert.IsNull(avatar.CurrentVehicle, "cannot get into a car with a bag in hand");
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
            avatar.Carry.PickUp(jewelry);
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

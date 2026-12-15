using System.Collections;
using NUnit.Framework;
using StealAndRun.Loot;
using StealAndRun.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>The convenience store (GDD §4.1): hold up the clerk, take the bag, alarm, re-arm. Host side; the bot checks it from a client.</summary>
    public class StoreTests : SandboxTestBase
    {
        ConvenienceStore _store;
        Mouse _mouse;

        IEnumerator WaitForStore()
        {
            yield return WaitUntil(() => RobberyTarget.All.Count > 0 && LootBag.All.Count >= 4);
            Assert.AreEqual(1, RobberyTarget.All.Count, "the Sandbox has one store");
            _store = RobberyTarget.All[0] as ConvenienceStore;
            Assert.IsNotNull(_store);
            Assert.AreEqual(TargetState.Ready, _store.State);
            Assert.IsFalse(_store.AlarmOn);
        }

        /// <summary>Inside the door (or <paramref name="back"/> metres from the clerk), turned <paramref name="turn"/> degrees away from them.</summary>
        IEnumerator StandFacingClerk(float back = 3.8f, float turn = 0f)
        {
            var avatar = PlayerAvatar.Local;
            var clerk = _store.ClerkChest;
            var toDoor = -_store.transform.forward;
            var spot = new Vector3(clerk.x, _store.transform.position.y + 0.1f, clerk.z) + toDoor * back;
            float yaw = Quaternion.LookRotation(-toDoor).eulerAngles.y + turn;
            avatar.Motor.Teleport(spot, Quaternion.Euler(0f, yaw, 0f));
            avatar.View.SnapBehind(yaw);
            yield return new WaitForSeconds(0.4f);
        }

        IEnumerator GunOut(bool on)
        {
            PlayerAvatar.Local.Weapons.Equip(on ? 0 : -1);
            yield return new WaitForSeconds(0.3f);
        }

        void Aim(bool on)
        {
            if (_mouse == null) _mouse = InputSystem.AddDevice<Mouse>("TestMouse");
            var state = new MouseState();
            if (on) state = state.WithButton(MouseButton.Right);
            InputSystem.QueueStateEvent(_mouse, state);
        }

        [TearDown]
        public void ResetStore()
        {
            RobberyTarget.AlarmDelayOverride = null;
            RobberyTarget.RearmSecondsOverride = null;
            LootBag.GroundSecondsOverride = null;
            if (_mouse != null) InputSystem.RemoveDevice(_mouse);
            _mouse = null;
        }

        [UnityTest]
        public IEnumerator Aiming_a_gun_at_the_clerk_empties_the_register_into_one_bag_and_the_clerk_trips_the_alarm()
        {
            yield return WaitForStore();
            RobberyTarget.AlarmDelayOverride = 3f;
            var avatar = PlayerAvatar.Local;
            yield return StandFacingClerk();

            Aim(true);
            yield return new WaitForSeconds(0.5f);
            Assert.IsNull(avatar.Interactor.AimTarget, "no gun out: nothing to aim");
            Assert.IsFalse(_store.HeldUp);
            Aim(false);

            yield return GunOut(true);
            Aim(true);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(_store, avatar.Interactor.AimTarget, "aiming the pistol at the clerk");
            Assert.AreEqual(_store, avatar.Interactor.Holding, "the aim goes to the server");
            Assert.IsTrue(_store.HeldUp, "the clerk puts their hands up");
            Assert.AreEqual(TargetState.Robbing, _store.State);
            StringAssert.StartsWith("Keep aiming", _store.Prompt(avatar));
            Assert.IsFalse(_store.AlarmOn, "the clerk has not pressed it yet");

            int before = LootBag.All.Count;
            yield return WaitUntil(() => _store.AlarmOn, 4f);
            Assert.IsTrue(_store.AlarmOn, "the clerk presses the alarm");
            Assert.AreEqual(TargetState.Robbing, _store.State, "the alarm comes before the register is empty");
            Assert.AreEqual(before, LootBag.All.Count, "no bag yet");

            yield return WaitUntil(() => _store.State == TargetState.Emptied, 8f);
            Assert.AreEqual(TargetState.Emptied, _store.State, "8 s of aiming empties the register");
            Assert.AreEqual(before + 1, LootBag.All.Count, "one bag");
            LootBag bag = null;
            foreach (var b in LootBag.All) if (b.Source == _store) bag = b;
            Assert.IsNotNull(bag);
            Assert.AreEqual(LootCategory.Cash, bag.Category);
            Assert.AreEqual(1500, bag.Value);
            Assert.Less(Vector3.Distance(bag.transform.position, _store.BagPoint), 1.5f, "on the counter");

            yield return new WaitForSeconds(0.3f);
            Assert.IsNull(avatar.Interactor.AimTarget, "an empty register is not worth aiming at");
            Assert.IsFalse(_store.HeldUp);
            Aim(false);
            yield return GunOut(false);

            avatar.Motor.Teleport(_store.transform.TransformPoint(new Vector3(0f, 0.1f, 0.4f)), _store.transform.rotation);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(bag, avatar.Interactor.Current, "the bag can be picked up from the counter");
            avatar.Interactor.Use(bag);
            yield return WaitUntil(() => avatar.Carry.IsCarrying, 2f);
            Assert.IsTrue(avatar.Carry.IsCarrying);
            Assert.IsTrue(_store.AlarmOn, "the alarm keeps ringing");
        }

        [UnityTest]
        public IEnumerator The_register_only_empties_while_a_gun_is_on_the_clerk_and_the_server_checks_it()
        {
            yield return WaitForStore();
            RobberyTarget.AlarmDelayOverride = 30f;
            var avatar = PlayerAvatar.Local;
            yield return StandFacingClerk();
            yield return GunOut(true);

            avatar.Interactor.Hold(_store, true);
            yield return new WaitForSeconds(2f);
            avatar.Interactor.Hold(_store, false);
            yield return new WaitForSeconds(0.3f);
            float progress = _store.Progress;
            Assert.AreEqual(2f / 8f, progress, 0.08f, "a quarter after 2 s");
            Assert.IsFalse(_store.HeldUp);
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(progress, _store.Progress, 0.001f, "nothing happens with no gun on the clerk");

            // A client claiming a hold-up it cannot do is refused by the server.
            yield return StandFacingClerk(3.8f, 120f);
            avatar.Interactor.Hold(_store, true);
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(_store.HeldUp, "facing away");
            avatar.Interactor.Hold(_store, false);

            yield return StandFacingClerk(14f);
            avatar.Interactor.Hold(_store, true);
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(_store.HeldUp, "too far (and outside the store)");
            avatar.Interactor.Hold(_store, false);

            yield return StandFacingClerk();
            yield return GunOut(false);
            avatar.Interactor.Hold(_store, true);
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(_store.HeldUp, "no gun out");

            avatar.Interactor.Hold(_store, false);
            yield return GunOut(true);
            avatar.Interactor.Hold(_store, true);
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(_store.HeldUp, "asked again with the gun out: accepted");
            avatar.Interactor.Hold(_store, false);
            Assert.AreEqual(progress, _store.Progress, 0.1f, "and carries on from where it stopped");
            yield return GunOut(false);
        }

        [UnityTest]
        public IEnumerator A_store_bag_left_on_the_ground_goes_back_to_the_store_which_re_arms_later()
        {
            yield return WaitForStore();
            RobberyTarget.AlarmDelayOverride = 1f;
            RobberyTarget.RearmSecondsOverride = 14f;
            var avatar = PlayerAvatar.Local;
            yield return StandFacingClerk();
            yield return GunOut(true);
            avatar.Interactor.Hold(_store, true);
            yield return WaitUntil(() => _store.State == TargetState.Emptied, 10f);
            avatar.Interactor.Hold(_store, false);
            yield return GunOut(false);
            Assert.AreEqual(TargetState.Emptied, _store.State);
            Assert.AreEqual(5, LootBag.All.Count);

            LootBag bag = null;
            foreach (var b in LootBag.All) if (b.Source == _store) bag = b;
            LootBag.GroundSecondsOverride = 2f;
            yield return WaitUntil(() => bag == null, 4f);
            Assert.IsTrue(bag == null, "the store's bag returns to the store: it is gone, nobody is paid");
            Assert.AreEqual(4, LootBag.All.Count, "the practice bags stay");
            Assert.AreEqual(TargetState.Emptied, _store.State, "not re-armed yet");
            Assert.IsTrue(_store.AlarmOn);

            yield return WaitUntil(() => _store.State == TargetState.Ready, 8f);
            Assert.AreEqual(TargetState.Ready, _store.State, "re-armed");
            Assert.IsFalse(_store.AlarmOn, "alarm off");
            Assert.AreEqual(0f, _store.Progress);
        }
    }
}

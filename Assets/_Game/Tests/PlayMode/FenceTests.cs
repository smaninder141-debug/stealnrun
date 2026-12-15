using System.Collections;
using NUnit.Framework;
using StealAndRun.Heat;
using StealAndRun.Loot;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>Fences, wallet, Crew Take, bail and the robbers' win (GDD §3.3, §3.4, §4.4, §4.5). Host side; the bot checks it from a client.</summary>
    public class FenceTests : SandboxTestBase
    {
        static Fence FenceNamed(string name)
        {
            foreach (var f in Fence.All) if (f.DisplayName == name) return f;
            Assert.Fail("no fence called " + name);
            return null;
        }

        static LootBag Bag(LootCategory category)
        {
            foreach (var b in LootBag.All) if (b.Category == category && b.Source == null) return b;
            return null;
        }

        static Vehicle Car(string id)
        {
            foreach (var v in Vehicle.All) if (v.Def.id == id) return v;
            Assert.Fail("no " + id);
            return null;
        }

        /// <summary>Alone in the lobby you are a robber: ready, start, skip Prep.</summary>
        IEnumerator StartPlay()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && PlayerAvatar.Local.Match.Team != Team.None
                && Fence.All.Count >= 3 && LootBag.All.Count >= 4 && Vehicle.All.Count >= 4);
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
            Assert.AreEqual(24000, match.TakeTarget, "one robber: $24,000");
            Assert.AreEqual(0, match.CrewTake);
            yield return new WaitForSeconds(0.5f);
        }

        IEnumerator Grab(LootBag bag)
        {
            var avatar = PlayerAvatar.Local;
            avatar.Motor.Teleport(bag.transform.position + new Vector3(0f, -0.2f, -1.1f), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            avatar.Interactor.Use(bag);
            yield return WaitUntil(() => avatar.Carry.IsCarrying, 2f);
            Assert.IsTrue(avatar.Carry.IsCarrying, "picked up the " + bag.Category + " bag");
        }

        IEnumerator AtCounter(Fence fence)
        {
            var spot = fence.CounterPosition + Vector3.up * 0.1f;
            PlayerAvatar.Local.Motor.Teleport(spot, Quaternion.LookRotation(fence.transform.forward));
            yield return new WaitForSeconds(0.4f);
        }

        /// <summary>Hold Interact on the fence until the hands are empty, and say how long it took.</summary>
        IEnumerator SellCarried(Fence fence, System.Action<float> took)
        {
            var avatar = PlayerAvatar.Local;
            float start = Time.time;
            avatar.Interactor.Hold(fence, true);
            yield return WaitUntil(() => !avatar.Carry.IsCarrying, 5f);
            avatar.Interactor.Hold(fence, false);
            took(Time.time - start);
            yield return new WaitForSeconds(0.2f);
        }

        [UnityTest]
        public IEnumerator Selling_a_bag_pays_the_wallet_and_the_Crew_Take_with_the_fence_bonus_and_lowers_its_demand()
        {
            var avatar = PlayerAvatar.Local;
            yield return WaitUntil(() => MatchManager.Instance != null && Fence.All.Count >= 3 && LootBag.All.Count >= 4);
            Assert.AreEqual(3, Fence.All.Count, "pawn broker, laundromat, dock container");
            var laundromat = FenceNamed("Laundromat");

            // In the lobby the fences do not deal.
            yield return Grab(Bag(LootCategory.Cash));
            yield return AtCounter(laundromat);
            Assert.AreNotEqual(laundromat, avatar.Interactor.Current, "no fence in the warm-up");
            avatar.Carry.LetGo(false);

            yield return StartPlay();
            var match = MatchManager.Instance;
            var mine = avatar.Match;
            var cash = Bag(LootCategory.Cash);
            Assert.AreEqual(1200, cash.Value);
            yield return Grab(cash);
            yield return AtCounter(laundromat);
            Assert.AreEqual(laundromat, avatar.Interactor.Current, "the laundromat is offered");
            StringAssert.Contains("$1,500", laundromat.Prompt(avatar), "cash +25 % at the laundromat");

            float took = 0f;
            yield return SellCarried(laundromat, t => took = t);
            Assert.IsFalse(avatar.Carry.IsCarrying, "sold");
            Assert.AreEqual(3f, took, 0.5f, "3 s per bag");
            Assert.IsTrue(cash == null, "the bag leaves the game");
            Assert.AreEqual(1500, mine.Wallet);
            Assert.AreEqual(1500, mine.Fenced);
            Assert.AreEqual(1500, match.CrewTake);
            Assert.AreEqual(0.92f, laundromat.Demand, 0.001f, "8 points less demand");

            var jewelry = Bag(LootCategory.Jewelry);
            yield return Grab(jewelry);
            yield return AtCounter(laundromat);
            yield return SellCarried(laundromat, t => took = t);
            Assert.AreEqual(1500 + 3220, mine.Wallet, "jewelry $3,500 at 92 % demand, no bonus here");
            Assert.AreEqual(4720, match.CrewTake);
            Assert.AreEqual(0.84f, laundromat.Demand, 0.001f);
            Assert.AreEqual(1f, FenceNamed("Pawn broker").Demand, "demand is per fence");
        }

        [UnityTest]
        public IEnumerator A_car_parked_in_the_bay_is_sold_bag_by_bag_newest_first()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var dock = FenceNamed("Dock container");
            var van = Car("vehicle.sedan");
            var electronics = Bag(LootCategory.Electronics);
            var valuables = Bag(LootCategory.Valuables);
            Assert.IsTrue(van.Trunk.ServerLoad(electronics));
            yield return new WaitForSeconds(0.1f);
            Assert.IsTrue(van.Trunk.ServerLoad(valuables));

            var body = van.GetComponent<Rigidbody>();
            var pos = dock.BayPosition + Vector3.up * 0.3f;
            van.GetComponent<NetworkTransform>().Teleport(pos, dock.BayRotation, van.transform.localScale);
            body.position = pos;
            body.rotation = dock.BayRotation;
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(dock.InBay(van.transform.position), "parked in the bay");

            yield return AtCounter(dock);
            Assert.AreEqual(dock, avatar.Interactor.Current, "empty hands at the counter with a loaded car in the bay");
            StringAssert.Contains("from the trunk", dock.Prompt(avatar));
            avatar.Interactor.Hold(dock, true);
            yield return WaitUntil(() => van.Trunk.Count == 1, 4f);
            Assert.AreEqual(1, van.Trunk.Count, "one bag every 3 s");
            Assert.AreEqual(2750, avatar.Match.Wallet, "valuables $2,200 +25 % first: the newest");
            yield return WaitUntil(() => van.Trunk.IsEmpty, 4f);
            avatar.Interactor.Hold(dock, false);
            Assert.IsTrue(van.Trunk.IsEmpty);
            Assert.AreEqual(2750 + 920, avatar.Match.Wallet, "then electronics $800 +25 % at 92 %");
            Assert.AreEqual(3670, MatchManager.Instance.CrewTake);
            yield return new WaitForSeconds(0.3f);
            Assert.AreNotEqual(dock, avatar.Interactor.Current, "nothing left to sell");
            Assert.AreEqual(Fence.NoOne, dock.Seller);
        }

        [UnityTest]
        public IEnumerator A_cop_holds_on_a_loose_bag_to_recover_it_and_arrests_pay_the_department()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var match = MatchManager.Instance;
            var cash = Bag(LootCategory.Cash);
            var recovery = cash.GetComponent<BagRecovery>();
            Assert.IsNotNull(recovery);
            Assert.AreEqual(0, match.DepartmentBudget);

            avatar.Motor.Teleport(cash.transform.position + new Vector3(0f, -0.2f, -1.1f), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(cash, avatar.Interactor.Current, "a robber picks the bag up");
            Assert.IsFalse(recovery.CanInteract(avatar, 0f, out _), "robbers do not recover");

            avatar.Match.ServerSetTeam(Team.Cops); // one player alone is a robber; stand in for a cop
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(recovery, avatar.Interactor.Current, "a cop is offered the recovery, not the pick-up");
            StringAssert.Contains("$300", recovery.Prompt(avatar), "a quarter of $1,200");

            float start = Time.time;
            avatar.Interactor.Hold(recovery, true);
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(cash != null, "still there after 1 s");
            Assert.AreEqual(0.5f, recovery.Progress, 0.15f);
            yield return WaitUntil(() => cash == null, 3f);
            Assert.IsTrue(cash == null, "removed");
            Assert.AreEqual(2f, Time.time - start, 0.4f, "2 s");
            avatar.Interactor.Hold(recovery, false);
            Assert.AreEqual(300, match.DepartmentBudget);
            Assert.AreEqual(1, avatar.Match.Recovered);
            Assert.AreEqual(0, match.CrewTake, "the robbers get nothing");

            // Walking away stops a recovery.
            var jewelry = Bag(LootCategory.Jewelry);
            var jewelryRecovery = jewelry.GetComponent<BagRecovery>();
            avatar.Motor.Teleport(jewelry.transform.position + new Vector3(0f, -0.2f, -1.1f), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            avatar.Interactor.Hold(jewelryRecovery, true);
            yield return new WaitForSeconds(0.8f);
            avatar.Motor.Teleport(jewelry.transform.position + new Vector3(0f, 0f, -8f), Quaternion.identity);
            yield return new WaitForSeconds(2f);
            avatar.Interactor.Hold(jewelryRecovery, false);
            Assert.IsTrue(jewelry != null, "too far: not recovered");
            Assert.AreEqual(BagRecovery.NoOne, jewelryRecovery.Cop);
            Assert.AreEqual(300, match.DepartmentBudget);

            // An arrest pays $500 at heat 0 (the arresting player stands in for a cop here).
            avatar.Match.ServerSetTeam(Team.Robbers);
            yield return null;
            match.ServerPlayerOut(avatar.Health, avatar.OwnerClientId);
            yield return null;
            Assert.AreEqual(800, match.DepartmentBudget, "$500 + $300 x heat 0");
        }

        [UnityTest]
        public IEnumerator Fences_refuse_heat_2_and_pay_80_percent_at_heat_1_and_a_bust_at_heat_3_costs_more_bail_and_clears_it()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var match = MatchManager.Instance;
            var mine = avatar.Match;
            var laundromat = FenceNamed("Laundromat");
            var heat = HeatSystem.Instance;

            heat.ServerSetLevel(avatar, 2, avatar.transform.position);
            yield return Grab(Bag(LootCategory.Cash));
            yield return AtCounter(laundromat);
            Assert.AreEqual(2, avatar.Heat.Level);
            Assert.IsFalse(laundromat.WillDealWith(avatar), "heat 2: no deal");
            Assert.AreNotEqual(laundromat, avatar.Interactor.Current, "not offered");

            heat.ServerSetLevel(avatar, 1, avatar.transform.position);
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(laundromat, avatar.Interactor.Current, "heat 1: they deal");
            StringAssert.Contains("$1,200", laundromat.Prompt(avatar), "$1,200 x 1.25 x 0.8");
            float took = 0f;
            yield return SellCarried(laundromat, t => took = t);
            Assert.AreEqual(1200, mine.Wallet);
            Assert.AreEqual(1200, match.CrewTake);

            match.ServerFenced(mine, 10000);
            heat.ServerSetLevel(avatar, 3, avatar.transform.position);
            match.ServerPlayerOut(avatar.Health, avatar.OwnerClientId); // the player stands in for the arresting cop
            yield return null;
            Assert.AreEqual(11200 - 4500, match.CrewTake, "bail $1,500 x heat 3");
            Assert.AreEqual(500 + 300 * 3, match.DepartmentBudget, "arrest pay $500 + $300 x heat 3");
            Assert.AreEqual(0, avatar.Heat.Level, "busted: heat 0");
        }

        [UnityTest]
        public IEnumerator A_bust_costs_bail_and_30_percent_of_the_wallet_and_reaching_the_target_wins_for_the_robbers()
        {
            yield return StartPlay();
            var match = MatchManager.Instance;
            var mine = PlayerAvatar.Local.Match;

            match.ServerFenced(mine, 10000);
            Assert.AreEqual(10000, match.CrewTake);
            Assert.AreEqual(10000, mine.Wallet);

            match.ServerPlayerOut(PlayerAvatar.Local.Health, PlayerHealth.NoOne);
            yield return null;
            Assert.AreEqual(1, mine.TimesBusted);
            Assert.AreEqual(8500, match.CrewTake, "bail $1,500 (heat 0 pays the minimum)");
            Assert.AreEqual(7000, mine.Wallet, "30 % of the wallet lost");
            Assert.AreEqual(MatchPhase.Play, match.Phase);

            match.ServerFenced(mine, 15499);
            Assert.AreEqual(MatchPhase.Play, match.Phase, "$1 short");
            match.ServerFenced(mine, 1);
            yield return null;
            Assert.AreEqual(24000, match.CrewTake);
            Assert.AreEqual(MatchPhase.Results, match.Phase, "the target ends the match at once");
            Assert.AreEqual(Team.Robbers, match.Winner);

            match.ServerSkipPhase();
            yield return WaitUntil(() => match.Phase == MatchPhase.Lobby);
            mine.RequestReadyRpc(true);
            yield return null;
            match.RequestStartRpc();
            yield return WaitUntil(() => match.Phase == MatchPhase.Prep);
            Assert.AreEqual(0, match.CrewTake, "a new match starts from nothing");
            Assert.AreEqual(0, mine.Wallet);
            Assert.AreEqual(Team.None, match.Winner);
        }
    }
}

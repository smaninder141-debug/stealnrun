using NUnit.Framework;
using StealAndRun.Match;

namespace StealAndRun.Tests
{
    /// <summary>Crew Take, bail, wallet loss and fence prices (GDD §3.3, §4.4, §4.5).</summary>
    public class MoneyMathTests
    {
        [Test]
        public void The_take_target_is_24000_per_robber_and_reaching_it_wins()
        {
            Assert.AreEqual(120000, MoneyMath.TakeTarget(5, 24000), "five robbers");
            Assert.AreEqual(24000, MoneyMath.TakeTarget(1, 24000));
            Assert.AreEqual(24000, MoneyMath.TakeTarget(0, 24000), "never zero: a match always has something to reach");
            Assert.IsFalse(MoneyMath.RobbersWin(23999, 24000));
            Assert.IsTrue(MoneyMath.RobbersWin(24000, 24000));
            Assert.IsTrue(MoneyMath.RobbersWin(30000, 24000));
            Assert.IsFalse(MoneyMath.RobbersWin(0, 0));
        }

        [Test]
        public void Bail_is_1500_per_heat_level_at_least_once_and_the_take_never_goes_negative()
        {
            Assert.AreEqual(1500, MoneyMath.Bail(0, 1500), "minimum $1,500");
            Assert.AreEqual(1500, MoneyMath.Bail(1, 1500));
            Assert.AreEqual(4500, MoneyMath.Bail(3, 1500));
            Assert.AreEqual(7500, MoneyMath.Bail(5, 1500));
            Assert.AreEqual(8500, MoneyMath.TakeAfterBail(10000, 1500));
            Assert.AreEqual(0, MoneyMath.TakeAfterBail(1000, 1500));
        }

        [Test]
        public void A_bust_costs_30_percent_of_the_wallet()
        {
            Assert.AreEqual(7000, MoneyMath.WalletAfterBust(10000, 0.3f));
            Assert.AreEqual(1050, MoneyMath.WalletAfterBust(1500, 0.3f));
            Assert.AreEqual(0, MoneyMath.WalletAfterBust(0, 0.3f));
            Assert.AreEqual(1, MoneyMath.WalletAfterBust(1, 0.3f), "rounded: 30 cents is nothing");
        }

        [Test]
        public void A_fence_pays_value_plus_its_bonus_times_demand_and_80_percent_at_heat_1()
        {
            Assert.AreEqual(1500, MoneyMath.Payout(1500, false, 0.25f, 1f, 0, 0.8f));
            Assert.AreEqual(1875, MoneyMath.Payout(1500, true, 0.25f, 1f, 0, 0.8f), "+25 % on its favourite");
            Assert.AreEqual(1380, MoneyMath.Payout(1500, false, 0.25f, 0.92f, 0, 0.8f), "after one sale");
            Assert.AreEqual(1200, MoneyMath.Payout(1500, false, 0.25f, 1f, 1, 0.8f), "heat 1: 80 %");
            Assert.AreEqual(900, MoneyMath.Payout(1500, true, 0.25f, 0.6f, 1, 0.8f), "everything at once: 1500 x 1.25 x 0.6 x 0.8");
            Assert.IsTrue(MoneyMath.FenceWillDeal(0, 2));
            Assert.IsTrue(MoneyMath.FenceWillDeal(1, 2));
            Assert.IsFalse(MoneyMath.FenceWillDeal(2, 2), "no deals at heat 2+");
            Assert.IsFalse(MoneyMath.FenceWillDeal(5, 2));
        }

        [Test]
        public void The_department_earns_500_plus_300_per_heat_an_arrest_and_a_quarter_of_a_recovered_bag()
        {
            Assert.AreEqual(500, MoneyMath.ArrestPay(0, 500, 300), "a clean robber");
            Assert.AreEqual(1400, MoneyMath.ArrestPay(3, 500, 300));
            Assert.AreEqual(2000, MoneyMath.ArrestPay(5, 500, 300));
            Assert.AreEqual(300, MoneyMath.RecoverPay(1200, 0.25f));
            Assert.AreEqual(375, MoneyMath.RecoverPay(1500, 0.25f));
            Assert.AreEqual(1500, MoneyMath.RecoverPay(6000, 0.25f));
        }

        [Test]
        public void A_budget_in_debt_reads_minus_dollars()
        {
            Assert.AreEqual("$0", MoneyMath.Dollars(0));
            Assert.AreEqual("$500", MoneyMath.Dollars(500));
            Assert.AreEqual("$1,200", MoneyMath.Dollars(1200));
            Assert.AreEqual("-$500", MoneyMath.Dollars(-500));
            Assert.AreEqual("-$1,000", MoneyMath.Dollars(-1000));
        }

        [Test]
        public void Demand_drops_8_points_a_sale_to_60_percent_and_recovers_2_points_every_10_s()
        {
            float d = 1f;
            for (int i = 0; i < 3; i++) d = MoneyMath.DemandAfterSale(d, 0.08f, 0.6f);
            Assert.AreEqual(0.76f, d, 0.0001f, "three sales");
            for (int i = 0; i < 10; i++) d = MoneyMath.DemandAfterSale(d, 0.08f, 0.6f);
            Assert.AreEqual(0.6f, d, 0.0001f, "the floor");

            Assert.AreEqual(0.6f, MoneyMath.DemandAfter(0.6f, 9.9, 0.02f, 10f), 0.0001f, "not a whole step yet");
            Assert.AreEqual(0.62f, MoneyMath.DemandAfter(0.6f, 10, 0.02f, 10f), 0.0001f);
            Assert.AreEqual(0.7f, MoneyMath.DemandAfter(0.6f, 55, 0.02f, 10f), 0.0001f, "five steps");
            Assert.AreEqual(1f, MoneyMath.DemandAfter(0.6f, 1000, 0.02f, 10f), "never over 100 %");
            Assert.AreEqual(0.92f, MoneyMath.DemandAfter(0.92f, 0, 0.02f, 10f), 0.0001f);
        }
    }
}

using UnityEngine;

namespace StealAndRun.Match
{
    /// <summary>
    /// The pure money rules (TECH §6.4): Crew Take target, bail and wallet loss (GDD §3.3, §4.5), and what
    /// a fence pays (GDD §4.4). No Unity objects, so EditMode tests can cover every case.
    /// </summary>
    public static class MoneyMath
    {
        // ------------------------------------------------------------ Crew Take

        /// <summary>The Crew Take the robbers need: per-robber amount times the robbers (at least one).</summary>
        public static int TakeTarget(int robbers, int perRobber) => Mathf.Max(1, robbers) * perRobber;

        public static bool RobbersWin(int take, int target) => target > 0 && take >= target;

        /// <summary>Bail for one arrest: per-heat amount times the heat level, at least once.</summary>
        public static int Bail(int heat, int perHeat) => Mathf.Max(1, heat) * perHeat;

        /// <summary>The Crew Take after bail. It never goes below zero.</summary>
        public static int TakeAfterBail(int take, int bail) => Mathf.Max(0, take - bail);

        /// <summary>A busted robber's wallet: the lost share is rounded to whole dollars.</summary>
        public static int WalletAfterBust(int wallet, float lossShare) =>
            Mathf.Max(0, wallet - Mathf.RoundToInt(wallet * lossShare));

        // ------------------------------------------------------------ department budget

        /// <summary>A sum for the HUD: "$1,200", or "-$500" for a budget in debt.</summary>
        public static string Dollars(int amount) => amount < 0 ? $"-${-(long)amount:N0}" : $"${amount:N0}";

        /// <summary>Arrest pay to the department: base plus per-heat amount times the robber's heat (GDD §5).</summary>
        public static int ArrestPay(int heat, int basePay, int perHeat) => basePay + Mathf.Max(0, heat) * perHeat;

        /// <summary>What the department earns for a recovered bag: a share of its value, in whole dollars.</summary>
        public static int RecoverPay(int value, float share) => Mathf.RoundToInt(value * share);

        // ------------------------------------------------------------ fences

        /// <summary>A fence deals only below the refusal heat.</summary>
        public static bool FenceWillDeal(int heat, int refuseAtHeat) => heat < refuseAtHeat;

        /// <summary>
        /// What a fence pays for one bag: its value, plus the bonus on the fence's favourite categories,
        /// times the fence's current demand, times the heat-1 share for a robber at heat 1.
        /// </summary>
        public static int Payout(int value, bool favourite, float bonus, float demand, int heat, float heatOnePay)
        {
            float pay = value * (favourite ? 1f + bonus : 1f) * demand;
            if (heat == 1) pay *= heatOnePay;
            return Mathf.RoundToInt(pay);
        }

        /// <summary>Demand after one more sale: down by the drop, never under the floor.</summary>
        public static float DemandAfterSale(float demand, float drop, float floor) => Mathf.Max(floor, demand - drop);

        /// <summary>
        /// Demand <paramref name="seconds"/> after it was <paramref name="demand"/>: back up by
        /// <paramref name="step"/> for every whole <paramref name="stepSeconds"/>, never over 1.
        /// </summary>
        public static float DemandAfter(float demand, double seconds, float step, float stepSeconds)
        {
            if (stepSeconds <= 0f || seconds <= 0) return Mathf.Min(1f, demand);
            int steps = (int)System.Math.Floor(seconds / stepSeconds);
            return Mathf.Min(1f, demand + steps * step);
        }
    }
}

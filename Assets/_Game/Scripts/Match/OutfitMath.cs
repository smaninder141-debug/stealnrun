using System;
using System.Collections.Generic;
using UnityEngine;

namespace StealAndRun.Match
{
    /// <summary>What a body shows (greybox): the colour of its top (upper body and head) and of its trousers.</summary>
    public readonly struct Look : IEquatable<Look>
    {
        public readonly Color top;
        public readonly Color legs;

        public Look(Color top, Color legs)
        {
            this.top = top;
            this.legs = legs;
        }

        /// <summary>One colour head to foot: a team colour.</summary>
        public static Look Plain(Color colour) => new Look(colour, colour);

        public bool Equals(Look other) => top == other.top && legs == other.legs;
        public override bool Equals(object obj) => obj is Look other && Equals(other);
        public override int GetHashCode() => top.GetHashCode() * 397 ^ legs.GetHashCode();
        public static bool operator ==(Look a, Look b) => a.Equals(b);
        public static bool operator !=(Look a, Look b) => !a.Equals(b);
        public override string ToString() => $"top #{ColorUtility.ToHtmlStringRGB(top)} legs #{ColorUtility.ToHtmlStringRGB(legs)}";
    }

    /// <summary>
    /// GDD §4.3: an outfit picked at the wardrobe with next / previous, kept with the outfit the picker wore and the
    /// match it was picked in. It stands only while both are the same, so after a change (or a bust, or in the next
    /// match) the wardrobe offers the next outfit after the one worn again.
    /// </summary>
    public readonly struct WardrobeChoice
    {
        public static readonly WardrobeChoice None = new WardrobeChoice(-1, -1, -1);

        public readonly int outfit;
        public readonly int worn;
        public readonly int match;

        public WardrobeChoice(int outfit, int worn, int match)
        {
            this.outfit = outfit;
            this.worn = worn;
            this.match = match;
        }

        /// <summary>The outfit picked, or -1 if the picker now wears something else or it is another match.</summary>
        public int For(int wornNow, int matchNow) => wornNow == worn && matchNow == match ? outfit : -1;
    }

    /// <summary>
    /// Pure rules for the civilians' outfit pool (GDD §5, §9.1, §9.2): who shows an outfit to whom, how outfits are
    /// handed out, and which one the Safehouse wardrobe puts on. No Unity objects, so it is unit-tested. Every random
    /// choice takes its random number in [0, 1] from the caller.
    /// </summary>
    public static class OutfitMath
    {
        /// <summary>
        /// GDD §5: whether a player shows their outfit on the screen of someone on <paramref name="viewer"/> (or on
        /// their own screen, <paramref name="self"/>). Only a robber with no heat is disguised, and only from the cops
        /// and from themselves: robbers see each other in orange, and a robber sees themselves as the cops see them.
        /// Nobody is disguised in the Lobby, where the teams are still being picked, and a busted robber lies cuffed
        /// in robber colours (GDD §4.5), so the cop who caught them never sees what they wear.
        /// </summary>
        public static bool Disguised(Team viewer, bool self, Team team, int heat, bool lobby, bool busted) =>
            team == Team.Robbers && heat <= 0 && !lobby && !busted && (self || viewer == Team.Cops);

        /// <summary>What a player looks like on that screen: their outfit when disguised, otherwise their team colour head to foot.</summary>
        public static Look SeenBy(Team viewer, bool self, Team team, int heat, bool lobby, bool busted, Look outfit) =>
            Disguised(viewer, self, team, heat, lobby, busted) ? outfit : Look.Plain(TeamColors.Of(team));

        /// <summary>
        /// GDD §9.1: <paramref name="count"/> pedestrians dealt <paramref name="outfits"/> outfits as evenly as possible
        /// (no outfit has two more wearers than another), in a random order.
        /// </summary>
        public static int[] Deal(int count, int outfits, Func<float> random01)
        {
            var deal = new int[Math.Max(0, count)];
            if (deal.Length == 0 || outfits <= 0) return deal;
            int offset = Pick(random01(), outfits); // which outfits get the spare wearers when it does not divide
            for (int i = 0; i < deal.Length; i++) deal[i] = (i + offset) % outfits;
            for (int i = deal.Length - 1; i > 0; i--)
            {
                int j = Pick(random01(), i + 1);
                (deal[i], deal[j]) = (deal[j], deal[i]);
            }
            return deal;
        }

        /// <summary>
        /// The outfit with the fewest wearers in <paramref name="counts"/>, never <paramref name="exclude"/> (pass -1 to
        /// allow every one); ties are settled by <paramref name="random01"/>. -1 if there is nothing to choose.
        /// </summary>
        public static int LeastWorn(IReadOnlyList<int> counts, int exclude, float random01)
        {
            if (counts == null) return -1;
            int fewest = int.MaxValue, ties = 0;
            for (int i = 0; i < counts.Count; i++)
            {
                if (i == exclude) continue;
                if (counts[i] < fewest) { fewest = counts[i]; ties = 1; }
                else if (counts[i] == fewest) ties++;
            }
            if (ties == 0) return -1;
            int wanted = Pick(random01, ties);
            for (int i = 0; i < counts.Count; i++)
            {
                if (i == exclude || counts[i] != fewest) continue;
                if (wanted-- == 0) return i;
            }
            return -1;
        }

        /// <summary>
        /// GDD §9.1: what a pedestrian who went down comes back in as a new passer-by: whichever outfit the fewest of
        /// the other pedestrians (<paramref name="others"/>) wear, its own included, ties at random. After an even
        /// deal that is its own; it changes only to fill an outfit that has fallen short. So the fewest wearers of any
        /// outfit never drop below what the deal gave (each come-back puts its wearer where the fewest are).
        /// </summary>
        public static int ComeBackIn(IReadOnlyList<int> others, float random01) => LeastWorn(others, -1, random01);

        /// <summary>
        /// GDD §4.3: what the wardrobe puts on someone wearing <paramref name="worn"/> who picked <paramref name="pick"/>.
        /// The pick, unless it is missing, unknown or what they already wear: then the next outfit in the pool after the
        /// one they wear. Never the one they went in with (a pool of one has no other). -1 for an empty pool.
        /// </summary>
        public static int ChangeInto(int worn, int pick, int count)
        {
            if (count <= 0) return -1;
            if (pick >= 0 && pick < count && pick != worn) return pick;
            if (worn < 0 || worn >= count) return 0;
            return count == 1 ? worn : (worn + 1) % count;
        }

        /// <summary>
        /// GDD §4.3: the next pick from <paramref name="shown"/> in direction <paramref name="step"/> (+1 / -1), going
        /// round the pool and skipping the outfit they wear.
        /// </summary>
        public static int Step(int shown, int worn, int step, int count)
        {
            if (count <= 0) return -1;
            int next = shown < 0 || shown >= count ? 0 : shown;
            int direction = step < 0 ? -1 : 1;
            for (int i = 0; i < count; i++)
            {
                next = ((next + direction) % count + count) % count;
                if (next != worn) return next;
            }
            return ChangeInto(worn, shown, count);
        }

        /// <summary>An index in [0, <paramref name="count"/>) from a random number in [0, 1] (1 included).</summary>
        public static int Pick(float random01, int count)
        {
            if (count <= 1) return 0;
            int index = (int)(Mathf.Clamp01(random01) * count);
            return index >= count ? count - 1 : index;
        }
    }
}

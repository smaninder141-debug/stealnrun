using System.Collections.Generic;
using NUnit.Framework;
using StealAndRun.Match;
using UnityEngine;

namespace StealAndRun.Tests
{
    /// <summary>The civilians' outfit pool rules (GDD §4.3, §5, §9.1, §9.2): who shows an outfit to whom, the deal, the wardrobe.</summary>
    public class OutfitMathTests
    {
        static readonly Look Hoodie = new Look(new Color(0.68f, 0.68f, 0.66f), new Color(0.24f, 0.24f, 0.26f));

        static System.Func<float> Sequence(params float[] values)
        {
            int i = 0;
            return () => values[i++ % values.Length];
        }

        static int[] Count(int[] deal, int outfits)
        {
            var counts = new int[outfits];
            foreach (int o in deal) counts[o]++;
            return counts;
        }

        [Test]
        public void Only_a_clean_robber_is_disguised_and_only_to_the_cops_and_themselves()
        {
            Assert.IsTrue(OutfitMath.Disguised(Team.Cops, false, Team.Robbers, 0, false, false), "a clean robber, seen by a cop");
            Assert.IsTrue(OutfitMath.Disguised(Team.Robbers, true, Team.Robbers, 0, false, false), "a robber sees themself as the cops do");
            Assert.IsFalse(OutfitMath.Disguised(Team.Robbers, false, Team.Robbers, 0, false, false), "robbers know each other");
            Assert.IsFalse(OutfitMath.Disguised(Team.None, false, Team.Robbers, 0, false, false), "no team yet: no secrets");
            Assert.IsFalse(OutfitMath.Disguised(Team.Cops, false, Team.Robbers, 1, false, false), "heat 1: the cover is blown");
            Assert.IsFalse(OutfitMath.Disguised(Team.Robbers, true, Team.Robbers, 1, false, false), "…on their own screen too");
            Assert.IsFalse(OutfitMath.Disguised(Team.Cops, false, Team.Robbers, 0, true, false), "nobody is disguised in the Lobby");
            Assert.IsFalse(OutfitMath.Disguised(Team.Robbers, true, Team.Robbers, 0, true, false));
            Assert.IsFalse(OutfitMath.Disguised(Team.Cops, true, Team.Cops, 0, false, false), "cops are in uniform");
            Assert.IsFalse(OutfitMath.Disguised(Team.Robbers, false, Team.Cops, 0, false, false));
            Assert.IsFalse(OutfitMath.Disguised(Team.Cops, false, Team.None, 0, false, false));
            Assert.IsFalse(OutfitMath.Disguised(Team.Cops, false, Team.Robbers, 0, false, true), "a busted robber lies cuffed in robber colours");
            Assert.IsFalse(OutfitMath.Disguised(Team.Robbers, true, Team.Robbers, 0, false, true), "…on their own screen too");
        }

        [Test]
        public void Seen_disguised_a_robber_wears_their_outfit_otherwise_their_team_colour_head_to_foot()
        {
            Assert.AreEqual(Hoodie, OutfitMath.SeenBy(Team.Cops, false, Team.Robbers, 0, false, false, Hoodie));
            Assert.AreEqual(Hoodie, OutfitMath.SeenBy(Team.Robbers, true, Team.Robbers, 0, false, false, Hoodie));
            Assert.AreEqual(Look.Plain(TeamColors.Robbers), OutfitMath.SeenBy(Team.Cops, false, Team.Robbers, 2, false, false, Hoodie));
            Assert.AreEqual(Look.Plain(TeamColors.Robbers), OutfitMath.SeenBy(Team.Robbers, false, Team.Robbers, 0, false, false, Hoodie));
            Assert.AreEqual(Look.Plain(TeamColors.Robbers), OutfitMath.SeenBy(Team.Cops, false, Team.Robbers, 0, true, false, Hoodie));
            Assert.AreEqual(Look.Plain(TeamColors.Cops), OutfitMath.SeenBy(Team.Cops, true, Team.Cops, 0, false, false, Hoodie));
            Assert.AreEqual(Look.Plain(TeamColors.Cops), OutfitMath.SeenBy(Team.Robbers, false, Team.Cops, 0, false, false, Hoodie));
            Assert.AreEqual(Look.Plain(TeamColors.Unassigned), OutfitMath.SeenBy(Team.Cops, false, Team.None, 0, false, false, Hoodie));
            Assert.AreEqual(Look.Plain(TeamColors.Robbers), OutfitMath.SeenBy(Team.Cops, false, Team.Robbers, 0, false, true, Hoodie), "busted");
            Assert.AreEqual(TeamColors.Robbers, Look.Plain(TeamColors.Robbers).legs, "trousers too");
        }

        [Test]
        public void Pedestrians_are_dealt_the_pool_evenly_in_a_random_order()
        {
            var even = Count(OutfitMath.Deal(40, 8, Sequence(0.3f, 0.9f, 0.1f, 1f, 0f, 0.55f)), 8);
            foreach (int n in even) Assert.AreEqual(5, n, "40 pedestrians, 8 outfits: 5 each");

            foreach (float r in new[] { 0f, 0.5f, 0.999f, 1f })
            {
                var counts = Count(OutfitMath.Deal(43, 8, Sequence(r)), 8);
                int min = int.MaxValue, max = 0;
                foreach (int n in counts) { min = Mathf.Min(min, n); max = Mathf.Max(max, n); }
                Assert.LessOrEqual(max - min, 1, $"43 over 8 (random {r}): no outfit two wearers ahead of another");
                Assert.AreEqual(43, Sum(counts));
            }

            var a = OutfitMath.Deal(40, 8, Sequence(0.1f, 0.7f, 0.4f, 0.95f));
            var b = OutfitMath.Deal(40, 8, Sequence(0.8f, 0.2f, 0.6f, 0.05f));
            CollectionAssert.AreNotEqual(a, b, "the order depends on the random numbers");

            CollectionAssert.AreEqual(new[] { 0, 0, 0 }, OutfitMath.Deal(3, 1, Sequence(1f)), "a pool of one");
            Assert.AreEqual(0, OutfitMath.Deal(0, 8, Sequence(0.5f)).Length);
            Assert.AreEqual(4, OutfitMath.Deal(4, 0, Sequence(0.5f)).Length, "an empty pool still gives every pedestrian a slot (ignored)");
        }

        static int Sum(int[] counts)
        {
            int s = 0;
            foreach (int n in counts) s += n;
            return s;
        }

        [Test]
        public void The_least_worn_outfit_with_ties_at_random_never_the_one_left_out()
        {
            var counts = new List<int> { 3, 1, 4, 1, 2 };
            Assert.AreEqual(1, OutfitMath.LeastWorn(counts, -1, 0f));
            Assert.AreEqual(3, OutfitMath.LeastWorn(counts, -1, 1f), "random 1 is allowed and picks the last tie");
            Assert.AreEqual(3, OutfitMath.LeastWorn(counts, 1, 0f), "never the one left out");
            Assert.AreEqual(4, OutfitMath.LeastWorn(new List<int> { 3, 2, 4, 2, 2 }, -1, 0.7f));
            Assert.AreEqual(-1, OutfitMath.LeastWorn(new List<int> { 5 }, 0, 0.5f), "a pool of one has no other");
            Assert.AreEqual(0, OutfitMath.LeastWorn(new List<int> { 5 }, -1, 0.5f));
            Assert.AreEqual(-1, OutfitMath.LeastWorn(new List<int>(), -1, 0.5f));
            Assert.AreEqual(-1, OutfitMath.LeastWorn(null, -1, 0.5f));
        }

        [Test]
        public void A_pedestrian_who_comes_back_fills_the_least_worn_outfit()
        {
            // Counting the other 39 of an even deal, its own outfit is the least worn: it keeps it.
            var others = new List<int> { 5, 5, 4, 5, 5, 5, 5, 5 };
            for (float r = 0f; r <= 1f; r += 0.125f)
                Assert.AreEqual(2, OutfitMath.ComeBackIn(others, r), $"random {r}");
            // One outfit short (4) and one over (6): someone from the 6 comes back in the short one.
            Assert.AreEqual(2, OutfitMath.ComeBackIn(new List<int> { 5, 5, 4, 5, 5, 5, 5, 5 }, 0.9f));
            // From the short one itself it stays put.
            Assert.AreEqual(2, OutfitMath.ComeBackIn(new List<int> { 6, 5, 3, 5, 5, 5, 5, 5 }, 0.5f));
            // A tie among the others is settled at random, own outfit included.
            Assert.AreEqual(0, OutfitMath.ComeBackIn(new List<int> { 5, 5, 5 }, 0f));
            Assert.AreEqual(2, OutfitMath.ComeBackIn(new List<int> { 5, 5, 5 }, 1f));
        }

        [Test]
        public void However_pedestrians_go_down_no_outfit_falls_below_what_the_deal_gave_it()
        {
            foreach (int pedestrians in new[] { 40, 43, 9 })
            {
                var random = new System.Random(7 + pedestrians);
                var outfit = OutfitMath.Deal(pedestrians, 8, () => (float)random.NextDouble());
                var counts = Count(outfit, 8);
                int floor = pedestrians / 8;
                for (int downs = 0; downs < 20000; downs++)
                {
                    // Anyone at all goes down, often the same few (a gunfight on one corner), then comes back.
                    int who = random.Next(4) == 0 ? random.Next(3) : random.Next(pedestrians);
                    counts[outfit[who]]--;
                    outfit[who] = OutfitMath.ComeBackIn(counts, (float)random.NextDouble());
                    counts[outfit[who]]++;
                    int min = int.MaxValue, max = 0;
                    foreach (int n in counts) { min = Mathf.Min(min, n); max = Mathf.Max(max, n); }
                    Assert.GreaterOrEqual(min, floor, $"{pedestrians} pedestrians, after {downs + 1} come-backs: {string.Join(", ", counts)}");
                    Assert.LessOrEqual(max - min, 1, $"{pedestrians} pedestrians stay dealt evenly");
                }
                Assert.AreEqual(pedestrians, Sum(counts));
            }

            // Every outfit's last wearers going down, one after another: they stay in it.
            var even = new[] { 5, 5, 5, 5, 5, 5, 5, 5 };
            for (int i = 0; i < 5; i++)
            {
                even[0]--;
                even[OutfitMath.ComeBackIn(even, 0.5f)]++;
            }
            Assert.AreEqual(5, even[0], "the Black Jackets all went down and came back: still five");
        }

        [Test]
        public void A_wardrobe_pick_stands_only_for_the_outfit_worn_and_the_match_it_was_picked_in()
        {
            // Wearing 1 in match 3, picked 3.
            var pick = new WardrobeChoice(3, 1, 3);
            Assert.AreEqual(3, OutfitMath.ChangeInto(1, pick.For(1, 3), 8), "the pick, while it stands");
            // Changed into it: the next change offers the next one after 3, and after that the next after 4, not 3 again.
            Assert.AreEqual(-1, pick.For(3, 3));
            Assert.AreEqual(4, OutfitMath.ChangeInto(3, pick.For(3, 3), 8));
            Assert.AreEqual(5, OutfitMath.ChangeInto(4, pick.For(4, 3), 8));
            // The next match: dealt the Black Jacket, or even the same outfit again, it is the next one after it.
            Assert.AreEqual(1, OutfitMath.ChangeInto(0, pick.For(0, 4), 8));
            Assert.AreEqual(2, OutfitMath.ChangeInto(1, pick.For(1, 4), 8));
            Assert.AreEqual(-1, WardrobeChoice.None.For(-1, -1), "no pick");
            Assert.AreEqual(-1, WardrobeChoice.None.For(0, 0));
        }

        [Test]
        public void The_wardrobe_puts_on_the_pick_or_the_next_outfit_never_the_one_worn()
        {
            Assert.AreEqual(5, OutfitMath.ChangeInto(2, 5, 8));
            Assert.AreEqual(3, OutfitMath.ChangeInto(2, 2, 8), "picking what you wear: the next one");
            Assert.AreEqual(3, OutfitMath.ChangeInto(2, -1, 8), "no pick: the next one");
            Assert.AreEqual(3, OutfitMath.ChangeInto(2, 8, 8), "an unknown pick: the next one");
            Assert.AreEqual(0, OutfitMath.ChangeInto(7, -1, 8), "round the pool");
            Assert.AreEqual(0, OutfitMath.ChangeInto(-1, -1, 8));
            Assert.AreEqual(0, OutfitMath.ChangeInto(0, 0, 1), "a pool of one has no other");
            Assert.AreEqual(-1, OutfitMath.ChangeInto(0, 0, 0));
            for (int worn = 0; worn < 8; worn++)
                for (int pick = -1; pick <= 8; pick++)
                    Assert.AreNotEqual(worn, OutfitMath.ChangeInto(worn, pick, 8), $"worn {worn}, picked {pick}");
        }

        [Test]
        public void Next_and_previous_step_round_the_pool_skipping_the_outfit_worn()
        {
            Assert.AreEqual(5, OutfitMath.Step(3, 4, 1, 8), "4 is worn");
            Assert.AreEqual(2, OutfitMath.Step(3, 4, -1, 8));
            Assert.AreEqual(0, OutfitMath.Step(6, 7, 1, 8), "round the end, past the one worn");
            Assert.AreEqual(7, OutfitMath.Step(0, 3, -1, 8));
            Assert.AreEqual(1, OutfitMath.Step(1, 0, 1, 2), "two outfits: the other one, whichever way");
            Assert.AreEqual(1, OutfitMath.Step(1, 0, -1, 2));
            Assert.AreEqual(0, OutfitMath.Step(0, 0, 1, 1), "a pool of one");
            Assert.AreEqual(-1, OutfitMath.Step(0, 0, 1, 0));

            // From the default pick, eight steps visit every other outfit once and come back.
            int worn = 3, shown = OutfitMath.ChangeInto(worn, -1, 8);
            var seen = new HashSet<int>();
            for (int i = 0; i < 7; i++) { seen.Add(shown); shown = OutfitMath.Step(shown, worn, 1, 8); }
            Assert.AreEqual(7, seen.Count);
            Assert.IsFalse(seen.Contains(worn));
            Assert.AreEqual(OutfitMath.ChangeInto(worn, -1, 8), shown);
        }

        [Test]
        public void Random_numbers_from_0_to_1_inclusive_pick_every_index()
        {
            Assert.AreEqual(0, OutfitMath.Pick(0f, 8));
            Assert.AreEqual(4, OutfitMath.Pick(0.5f, 8));
            Assert.AreEqual(7, OutfitMath.Pick(1f, 8));
            Assert.AreEqual(7, OutfitMath.Pick(1.5f, 8));
            Assert.AreEqual(0, OutfitMath.Pick(-1f, 8));
            Assert.AreEqual(0, OutfitMath.Pick(0.9f, 1));
            Assert.AreEqual(0, OutfitMath.Pick(0.9f, 0));
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using StealAndRun.Loot;
using StealAndRun.Match;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.Tests
{
    /// <summary>
    /// The civilians' outfit pool as built (GDD §9.2, §12): everyday clothes that keep clear of every colour that means
    /// something, in shade and in sun, and that tell each other apart. Colour differences are CIE76 ΔE in Lab.
    /// </summary>
    public class OutfitPoolTests
    {
        // A reserved colour lit anywhere from deep shade to full sun (50 % to 120 % brightness).
        const float DarkestLight = 0.5f, BrightestLight = 1.2f;
        const float FromTeamAndHud = 30f, FromWhite = 25f, TopFromPhoneAndBags = 20f, BetweenTops = 25f, TopFromLegs = 25f;

        static OutfitCatalog Catalog()
        {
            var guids = AssetDatabase.FindAssets("t:OutfitCatalog");
            Assert.AreEqual(1, guids.Length, "one outfit pool, shared by pedestrians and robbers");
            return AssetDatabase.LoadAssetAtPath<OutfitCatalog>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        [Test]
        public void The_pool_has_eight_named_outfits_and_enough_pedestrians_to_wear_each()
        {
            var pool = Catalog();
            Assert.AreEqual(8, pool.Count, "GDD §9.2 table");
            var ids = new HashSet<string>();
            for (int i = 0; i < pool.Count; i++)
            {
                var o = pool.Get(i);
                Assert.IsNotNull(o, $"outfit {i}");
                Assert.IsTrue(ids.Add(o.id), $"{o.id} is unique");
                Assert.IsFalse(string.IsNullOrWhiteSpace(o.displayName));
                Assert.AreEqual(i, pool.IndexOf(o.id));
                Assert.AreEqual(1f, o.top.a);
                Assert.AreEqual(1f, o.legs.a);
            }
            Assert.LessOrEqual(pool.Count, byte.MaxValue, "sent as a byte");

            var balance = AssetDatabase.LoadAssetAtPath<Balance>("Assets/_Game/Data/Balance.asset");
            Assert.GreaterOrEqual(balance.civilians.pedestrianCount, 5 * pool.Count,
                "at least five pedestrians in every outfit, so a robber in one is never the odd one out");
        }

        [Test]
        public void Outfits_keep_clear_of_the_reserved_colours_in_shade_and_in_sun()
        {
            var pool = Catalog();
            var teamAndHud = new[] { TeamColors.Robbers, TeamColors.Cops, ReservedColours.Gold, ReservedColours.HeatRed };
            var nearTops = new List<Color> { ReservedColours.Phone };
            foreach (LootCategory category in System.Enum.GetValues(typeof(LootCategory))) nearTops.Add(LootColors.Of(category));

            for (int i = 0; i < pool.Count; i++)
            {
                var o = pool.Get(i);
                foreach (var part in new[] { o.top, o.legs })
                {
                    foreach (var reserved in teamAndHud)
                        Assert.GreaterOrEqual(Lit(part, reserved), FromTeamAndHud, $"{o.displayName} vs #{ColorUtility.ToHtmlStringRGB(reserved)}");
                    Assert.GreaterOrEqual(DeltaE(part, ReservedColours.Interactable), FromWhite, $"{o.displayName} vs the white outline");
                }
                foreach (var reserved in nearTops)
                    Assert.GreaterOrEqual(Lit(o.top, reserved), TopFromPhoneAndBags, $"{o.displayName}'s top vs #{ColorUtility.ToHtmlStringRGB(reserved)}");
                Assert.GreaterOrEqual(DeltaE(o.top, o.legs), TopFromLegs, $"{o.displayName}: top and trousers tell apart");
                for (int j = i + 1; j < pool.Count; j++)
                    Assert.GreaterOrEqual(DeltaE(o.top, pool.Get(j).top), BetweenTops, $"{o.displayName} vs {pool.Get(j).displayName}");
            }
        }

        [Test]
        public void The_colour_difference_is_the_standard_one()
        {
            Assert.AreEqual(0f, DeltaE(Color.red, Color.red), 1e-3f);
            Assert.AreEqual(100f, DeltaE(Color.black, Color.white), 0.1f);
            Assert.Less(DeltaE(new Color(0.5f, 0.5f, 0.5f), new Color(0.51f, 0.5f, 0.5f)), 2f);
            Assert.Greater(DeltaE(TeamColors.Robbers, TeamColors.Cops), 50f);
        }

        /// <summary>The smallest difference between <paramref name="colour"/> and <paramref name="reserved"/> under any light from deep shade to full sun.</summary>
        static float Lit(Color colour, Color reserved)
        {
            float worst = float.MaxValue;
            for (float k = DarkestLight; k <= BrightestLight + 1e-4f; k += 0.05f)
            {
                var lit = new Color(Mathf.Min(1f, reserved.r * k), Mathf.Min(1f, reserved.g * k), Mathf.Min(1f, reserved.b * k));
                worst = Mathf.Min(worst, DeltaE(colour, lit));
            }
            return worst;
        }

        static float DeltaE(Color a, Color b) => Vector3.Distance(Lab(a), Lab(b));

        static Vector3 Lab(Color c)
        {
            float r = Linear(c.r), g = Linear(c.g), b = Linear(c.b);
            float x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f;
            float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            float z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
            float fx = F(x), fy = F(y), fz = F(z);
            return new Vector3(116f * fy - 16f, 500f * (fx - fy), 200f * (fy - fz));
        }

        static float Linear(float v)
        {
            v = Mathf.Clamp01(v);
            return v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
        }

        static float F(float t) => t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f;
    }
}

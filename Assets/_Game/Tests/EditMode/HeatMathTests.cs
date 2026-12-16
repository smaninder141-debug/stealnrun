using System.Collections.Generic;
using NUnit.Framework;
using StealAndRun.Heat;

namespace StealAndRun.Tests
{
    /// <summary>Heat levels, cooling down and the search circle (GDD §4.3).</summary>
    public class HeatMathTests
    {
        const float PerLevel = 12f;

        [Test]
        public void Crimes_raise_heat_to_at_least_their_level_or_add_to_it_up_to_5()
        {
            Assert.AreEqual(2, HeatMath.AtLeast(0, 2, 5));
            Assert.AreEqual(3, HeatMath.AtLeast(3, 2, 5), "never lowers heat");
            Assert.AreEqual(5, HeatMath.AtLeast(1, 9, 5));
            Assert.AreEqual(4, HeatMath.Add(3, 1, 5));
            Assert.AreEqual(5, HeatMath.Add(5, 1, 5), "max 5");
            var table = new[] { 2, 3, 4 };
            Assert.AreEqual(2, HeatMath.AlarmHeat(1, table), "tier 1: the convenience store");
            Assert.AreEqual(3, HeatMath.AlarmHeat(2, table));
            Assert.AreEqual(4, HeatMath.AlarmHeat(3, table));
        }

        [Test]
        public void The_crime_table_raises_heat_to_at_least_or_adds_and_only_alarms_need_no_witness()
        {
            var rules = new Balance.HeatRules();
            Assert.AreEqual(1, HeatMath.AfterCrime(0, Crime.WeaponSeen, 1, rules), "weapon seen: at least 1");
            Assert.AreEqual(3, HeatMath.AfterCrime(3, Crime.WeaponSeen, 1, rules));
            Assert.AreEqual(1, HeatMath.AfterCrime(0, Crime.Carjacking, 1, rules), "carjacking: +1");
            Assert.AreEqual(3, HeatMath.AfterCrime(2, Crime.HotwireAlarm, 1, rules), "hotwire with alarm: +1");
            Assert.AreEqual(5, HeatMath.AfterCrime(5, Crime.HitAndRun, 1, rules), "hit-and-run: +1, max 5");
            Assert.AreEqual(2, HeatMath.AfterCrime(0, Crime.RobberyAlarm, 1, rules), "store alarm: at least 2");
            Assert.AreEqual(4, HeatMath.AfterCrime(1, Crime.RobberyAlarm, 3, rules), "bank alarm: at least 4");
            Assert.AreEqual(2, HeatMath.AfterCrime(1, Crime.FiredGun, 1, rules), "firing a gun: at least 2");
            Assert.AreEqual(4, HeatMath.AfterCrime(4, Crime.FiredGun, 1, rules));
            Assert.AreEqual(3, HeatMath.AfterCrime(0, Crime.ShotAtPolice, 1, rules), "shooting at police: at least 3");
            Assert.AreEqual(4, HeatMath.AfterCrime(3, Crime.DownedOfficer, 1, rules), "downing an officer: +1");
            Assert.AreEqual(5, HeatMath.AfterCrime(5, Crime.DownedOfficer, 1, rules), "max 5");

            // Shooting a cop down from heat 0: the hit makes it 3, the down adds 1.
            int level = HeatMath.AfterCrime(0, Crime.ShotAtPolice, 1, rules);
            level = HeatMath.AfterCrime(level, Crime.DownedOfficer, 1, rules);
            level = HeatMath.AfterCrime(level, Crime.FiredGun, 1, rules);
            Assert.AreEqual(4, level);

            Assert.IsFalse(HeatMath.NeedsWitness(Crime.RobberyAlarm), "an alarm reports itself");
            Assert.IsTrue(HeatMath.NeedsWitness(Crime.FiredGun));
            Assert.IsTrue(HeatMath.NeedsWitness(Crime.HitAndRun));
        }

        [Test]
        public void A_crime_reported_again_and_again_under_one_number_counts_once_whoever_sees_it()
        {
            var counted = new HashSet<int>();
            Assert.IsFalse(HeatMath.CountsOnce(7, counted, false), "nobody saw it");
            Assert.IsFalse(counted.Contains(7), "unseen, it can still count later");
            Assert.IsTrue(HeatMath.CountsOnce(7, counted, true), "a cop sees it");
            Assert.IsFalse(HeatMath.CountsOnce(7, counted, true), "seen again a quarter of a second later: already counted");
            Assert.IsTrue(HeatMath.CountsOnce(8, counted, true), "another crime counts on its own");

            // A civilian's call counted it first (Witness.AfterCall): a cop seeing it afterwards adds nothing.
            var rules = new Balance.HeatRules();
            Witness.AfterCall(0, new List<ReportedCrime> { new ReportedCrime(Crime.HotwireAlarm, 9) }, counted, rules, out _);
            Assert.IsFalse(HeatMath.CountsOnce(9, counted, true));
        }

        [Test]
        public void Hunted_heat_drops_a_level_every_12_s_times_the_level_so_5_to_0_takes_180_s()
        {
            Assert.AreEqual(180f, HeatMath.SecondsToCool(5, 0f, PerLevel), 0.001f);
            Assert.AreEqual(12f, HeatMath.SecondsToCool(1, 0f, PerLevel), 0.001f);
            Assert.AreEqual(26f, HeatMath.SecondsToCool(2, 10f, PerLevel), 0.001f, "12 + 24 - 10");

            int level = 5; float progress = 0f;
            HeatMath.Cool(ref level, ref progress, 59.9f, PerLevel);
            Assert.AreEqual(5, level, "the first step from 5 takes 60 s");
            HeatMath.Cool(ref level, ref progress, 0.2f, PerLevel);
            Assert.AreEqual(4, level);
            Assert.AreEqual(0.1f, progress, 0.001f, "time left over carries on");

            level = 5; progress = 0f;
            for (int i = 0; i < 1790; i++) HeatMath.Cool(ref level, ref progress, 0.1f, PerLevel);
            Assert.AreEqual(1, level, "179 s in small steps: still heat 1");
            for (int i = 0; i < 20; i++) HeatMath.Cool(ref level, ref progress, 0.1f, PerLevel);
            Assert.AreEqual(0, level, "181 s: clean");
            Assert.AreEqual(0f, progress);

            level = 3; progress = 0f;
            HeatMath.Cool(ref level, ref progress, 500f, PerLevel);
            Assert.AreEqual(0, level, "one big step");
        }

        [Test]
        public void The_search_circle_shrinks_to_nothing_as_heat_cools()
        {
            Assert.AreEqual(50f, HeatMath.SearchRadius(180f, 180f, 50f), 0.001f);
            Assert.AreEqual(25f, HeatMath.SearchRadius(90f, 180f, 50f), 0.001f);
            Assert.AreEqual(0f, HeatMath.SearchRadius(0f, 180f, 50f), 0.001f);
            Assert.AreEqual(0f, HeatMath.SearchRadius(-3f, 180f, 50f), 0.001f);
            Assert.AreEqual(0f, HeatMath.SearchRadius(10f, 0f, 50f), 0.001f, "nothing to search for at heat 0");
        }
    }
}

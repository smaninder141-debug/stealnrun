using System.Collections.Generic;
using NUnit.Framework;
using StealAndRun.Heat;
using UnityEngine;

namespace StealAndRun.Tests
{
    /// <summary>A civilian's phone call about a robber, and the rules around it (GDD §9.1).</summary>
    public class WitnessTests
    {
        const ulong Robber = 7, Other = 9;
        const float CallSeconds = 4f;

        [Test]
        public void A_call_goes_through_after_4_seconds_with_the_robber_in_sight_all_along()
        {
            var w = new Witness();
            Assert.IsFalse(w.Calling);
            Assert.IsTrue(w.See(Robber, false, Crime.WeaponSeen, 0, new Vector3(1f, 0f, 2f), 10f));
            Assert.IsTrue(w.Calling);
            Assert.AreEqual(Robber, w.Robber);
            Assert.AreEqual(10f, w.Started);

            Assert.AreEqual(Witness.Outcome.Calling, w.Tick(true, false, new Vector3(3f, 0f, 2f), 12f, CallSeconds));
            Assert.AreEqual(Witness.Outcome.Calling, w.Tick(true, false, new Vector3(5f, 0f, 2f), 13.9f, CallSeconds));
            Assert.AreEqual(Witness.Outcome.Through, w.Tick(true, false, new Vector3(6f, 0f, 2f), 14f, CallSeconds));
            Assert.AreEqual(new Vector3(6f, 0f, 2f), w.LastSeen, "where the witness last saw them");
        }

        [Test]
        public void Out_of_sight_for_a_moment_drops_the_call()
        {
            var w = new Witness();
            w.See(Robber, false, Crime.FiredGun, 3, Vector3.zero, 0f);
            Assert.AreEqual(Witness.Outcome.Calling, w.Tick(true, false, Vector3.one, 3.9f, CallSeconds));
            Assert.AreEqual(Witness.Outcome.Dropped, w.Tick(false, false, Vector3.zero, 3.95f, CallSeconds), "gone just before it went through");
            Assert.AreEqual(Vector3.one, w.LastSeen, "nothing learned while they were out of sight");
            w.Clear();
            Assert.IsFalse(w.Calling);
            Assert.AreEqual(0, w.Crimes.Count);
            Assert.AreEqual(Witness.Outcome.Dropped, w.Tick(true, false, Vector3.zero, 9f, CallSeconds), "no call, nothing goes through");
        }

        [Test]
        public void Crimes_by_the_same_robber_join_the_call_and_another_robber_is_ignored()
        {
            var w = new Witness();
            w.See(Robber, false, Crime.WeaponSeen, 0, Vector3.zero, 0f);
            Assert.IsTrue(w.See(Robber, false, Crime.WeaponSeen, 0, Vector3.zero, 0.25f), "still the same gun");
            Assert.IsTrue(w.See(Robber, false, Crime.FiredGun, 4, Vector3.zero, 1f));
            Assert.IsTrue(w.See(Robber, false, Crime.FiredGun, 5, Vector3.zero, 1.5f), "a second shot is another crime");
            Assert.IsFalse(w.See(Other, false, Crime.FiredGun, 6, Vector3.zero, 2f), "on the phone about someone else");
            Assert.IsFalse(w.See(Witness.NoOne, false, Crime.FiredGun, 7, Vector3.zero, 2f));
            Assert.AreEqual(3, w.Crimes.Count);
            Assert.AreEqual(Robber, w.Robber);
            Assert.AreEqual(0f, w.Started, "the clock runs from the first crime");
        }

        [Test]
        public void A_busted_robber_is_not_phoned_in_and_a_call_about_them_is_dropped()
        {
            var w = new Witness();
            Assert.IsFalse(w.See(Robber, true, Crime.FiredGun, 3, Vector3.zero, 0f), "lying cuffed: nobody starts a call");
            Assert.IsFalse(w.Calling);

            w.See(Robber, false, Crime.FiredGun, 3, Vector3.zero, 0f);
            Assert.AreEqual(Witness.Outcome.Calling, w.Tick(true, false, Vector3.zero, 1f, CallSeconds));
            Assert.IsFalse(w.See(Robber, true, Crime.FiredGun, 4, Vector3.zero, 1.5f), "nothing joins the call once they are busted");
            Assert.AreEqual(1, w.Crimes.Count);
            Assert.AreEqual(Witness.Outcome.Dropped, w.Tick(true, true, Vector3.zero, 2f, CallSeconds), "busted in plain sight: dropped");
            Assert.AreEqual(Witness.Outcome.Dropped, w.Tick(true, true, Vector3.zero, CallSeconds, CallSeconds), "not through even when the time is up");
        }

        [Test]
        public void Pointing_a_gun_is_the_hold_up_rule_8_m_and_25_degrees()
        {
            Vector3 robber = new Vector3(0f, 0f, 0f), east = Vector3.right;
            Assert.IsTrue(Witness.PointsAt(robber, east, new Vector3(6f, 1f, 0f), 8f, 25f), "straight ahead, 6 m");
            Assert.IsTrue(Witness.PointsAt(robber, east, new Vector3(7f, 0f, 3f), 8f, 25f), "23 degrees off");
            Assert.IsFalse(Witness.PointsAt(robber, east, new Vector3(6f, 0f, 3.5f), 8f, 25f), "30 degrees off");
            Assert.IsFalse(Witness.PointsAt(robber, east, new Vector3(9f, 0f, 0f), 8f, 25f), "too far");
            Assert.IsFalse(Witness.PointsAt(robber, east, new Vector3(-3f, 0f, 0f), 8f, 25f), "behind");
            Assert.IsTrue(Witness.PointsAt(robber, east + Vector3.up * 0.5f, new Vector3(5f, -2f, 0f), 8f, 25f), "height does not matter");
        }

        [Test]
        public void A_call_counts_its_crimes_once_however_many_witnesses_phone_them_in()
        {
            var rules = new Balance.HeatRules();
            var counted = new HashSet<int>();
            var first = new List<ReportedCrime> { new ReportedCrime(Crime.WeaponSeen, 0), new ReportedCrime(Crime.HitAndRun, 11) };
            Assert.AreEqual(2, Witness.AfterCall(0, first, counted, rules, out var worst), "weapon: at least 1, hit-and-run: +1");
            Assert.AreEqual(Crime.HitAndRun, worst);

            var second = new List<ReportedCrime> { new ReportedCrime(Crime.HitAndRun, 11) };
            Assert.AreEqual(2, Witness.AfterCall(2, second, counted, rules, out worst), "the same hit-and-run from another witness");
            Assert.AreEqual(Crime.HitAndRun, worst, "still shown on the map");

            counted.Add(12); // a cop saw this one
            var third = new List<ReportedCrime> { new ReportedCrime(Crime.HitAndRun, 12), new ReportedCrime(Crime.FiredGun, 13) };
            Assert.AreEqual(2, Witness.AfterCall(2, third, counted, rules, out worst), "fired gun: at least 2; the cop's hit-and-run already counted");
            Assert.AreEqual(Crime.FiredGun, worst);
            Assert.AreEqual(4, Witness.AfterCall(3, new List<ReportedCrime> { new ReportedCrime(Crime.DownedOfficer, 14) }, counted, rules, out worst));
            Assert.AreEqual(Crime.DownedOfficer, worst);
        }

        [Test]
        public void The_worst_crime_is_the_one_shown_on_the_cops_map()
        {
            Assert.Less(Witness.Severity(Crime.WeaponSeen), Witness.Severity(Crime.HitAndRun));
            Assert.Less(Witness.Severity(Crime.HitAndRun), Witness.Severity(Crime.FiredGun));
            Assert.Less(Witness.Severity(Crime.FiredGun), Witness.Severity(Crime.ShotAtPolice));
            Assert.Less(Witness.Severity(Crime.ShotAtPolice), Witness.Severity(Crime.DownedOfficer));
            Assert.Less(Witness.Severity(Crime.HotwireAlarm), Witness.Severity(Crime.Carjacking));
            Assert.AreEqual(0, Witness.Severity(Crime.RobberyAlarm), "an alarm is never phoned in");
        }
    }
}

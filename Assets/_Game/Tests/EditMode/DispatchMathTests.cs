using NUnit.Framework;
using StealAndRun.AI;
using UnityEngine;

namespace StealAndRun.Tests
{
    /// <summary>The police dispatcher's rules (GDD §9.3): the cap, the response table, standing down and roadblocks.</summary>
    public class DispatchMathTests
    {
        static readonly int[] Table = { 0, 1, 2, 4, 6, 8 };

        [Test]
        public void The_cap_is_twelve_less_two_for_each_human_cop()
        {
            Assert.AreEqual(12, DispatchMath.Cap(0, 12, 2));
            Assert.AreEqual(10, DispatchMath.Cap(1, 12, 2));
            Assert.AreEqual(6, DispatchMath.Cap(3, 12, 2));
            Assert.AreEqual(0, DispatchMath.Cap(9, 12, 2), "never below zero");
        }

        [TestCase(0, 0)] [TestCase(1, 1)] [TestCase(2, 2)] [TestCase(3, 4)] [TestCase(4, 6)] [TestCase(5, 8)] [TestCase(9, 8)]
        public void The_response_table_gives_units_by_heat(int heat, int units)
        {
            Assert.AreEqual(units, DispatchMath.UnitsFor(heat, Table));
        }

        [Test]
        public void Wanted_is_the_patrols_or_the_table_whichever_is_more_within_the_cap()
        {
            Assert.AreEqual(3, DispatchMath.Wanted(0, Table, 3, 12), "the patrols are always there");
            Assert.AreEqual(3, DispatchMath.Wanted(2, Table, 3, 12), "two answer heat 2: the patrols are enough");
            Assert.AreEqual(4, DispatchMath.Wanted(3, Table, 3, 12));
            Assert.AreEqual(8, DispatchMath.Wanted(5, Table, 3, 12));
            Assert.AreEqual(6, DispatchMath.Wanted(5, Table, 3, 6), "three human cops leave room for six");
        }

        [Test]
        public void Heat_is_followed_up_at_once_and_down_only_after_the_wait()
        {
            Assert.AreEqual(4, DispatchMath.HeldHeat(2, 4, 10f, 40f), "a rise at once");
            Assert.AreEqual(4, DispatchMath.HeldHeat(4, 1, 10f, 40f), "a fall waits");
            Assert.AreEqual(1, DispatchMath.HeldHeat(4, 1, 40f, 40f), "until the wait is over");
        }

        [Test]
        public void A_roadblock_needs_heat_a_place_and_room_for_its_crew()
        {
            Assert.IsFalse(DispatchMath.Roadblock(3, 4, 4, 3, 2, 3), "not below heat 4");
            Assert.IsTrue(DispatchMath.Roadblock(4, 4, 6, 3, 2, 3));
            Assert.IsFalse(DispatchMath.Roadblock(4, 4, 4, 3, 2, 3), "the cap leaves one unit beside the patrols: no crew of two");
            Assert.IsFalse(DispatchMath.Roadblock(5, 4, 8, 3, 2, 0), "nowhere to put one");
        }

        [Test]
        public void The_roadblock_goes_to_the_nearest_place_that_is_far_enough()
        {
            var places = new[] { new Vector3(10f, 0f, 0f), new Vector3(70f, 0f, 0f), new Vector3(-120f, 0f, 0f) };
            Assert.AreEqual(1, DispatchMath.PickRoadblock(places, Vector3.zero, 50f), "10 m is on top of the robber");
            Assert.AreEqual(0, DispatchMath.PickRoadblock(places, new Vector3(-45f, 0f, 0f), 50f));
            Assert.AreEqual(-1, DispatchMath.PickRoadblock(new[] { new Vector3(10f, 0f, 0f) }, Vector3.zero, 50f));
        }

        [Test]
        public void Enough_units_after_a_robber_is_the_tables_number_for_their_heat()
        {
            Assert.IsTrue(DispatchMath.EnoughAfter(1, 1, Table), "one comes to look");
            Assert.IsFalse(DispatchMath.EnoughAfter(1, 2, Table));
            Assert.IsTrue(DispatchMath.EnoughAfter(2, 2, Table), "two pursue");
            Assert.IsFalse(DispatchMath.EnoughAfter(3, 3, Table));
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using StealAndRun.AI;
using UnityEngine;

namespace StealAndRun.Tests
{
    /// <summary>Pedestrian rules (GDD §9.1): walking on, dodging cars, fleeing, coming back out of sight.</summary>
    public class PedestrianMathTests
    {
        [Test]
        public void A_walker_never_turns_straight_back_unless_it_is_a_dead_end()
        {
            var corner = new List<int> { 3, 7, 9 };
            for (float r = 0f; r <= 1f; r += 0.05f)
                Assert.AreNotEqual(7, PedestrianMath.NextNode(corner, 7, r));
            Assert.AreEqual(3, PedestrianMath.NextNode(corner, 7, 0f));
            Assert.AreEqual(9, PedestrianMath.NextNode(corner, 7, 0.99f));
            Assert.AreEqual(9, PedestrianMath.NextNode(corner, 7, 1f));
            Assert.AreEqual(4, PedestrianMath.NextNode(new List<int> { 4 }, 4, 0.5f), "a dead end: back the way it came");
            Assert.AreEqual(-1, PedestrianMath.NextNode(new List<int>(), 4, 0.5f));
        }

        [Test]
        public void Only_a_car_about_to_pass_close_makes_a_pedestrian_dodge()
        {
            Vector3 me = new Vector3(0f, 0f, 10f);
            Vector3 north = new Vector3(0f, 0f, 10f); // 36 km/h
            Assert.IsTrue(PedestrianMath.WillPassClose(me, Vector3.zero, north, 1.5f, 2.5f), "head on, 1 s away");
            Assert.IsTrue(PedestrianMath.WillPassClose(me + Vector3.right * 2f, Vector3.zero, north, 1.5f, 2.5f), "2 m to the side");
            Assert.IsFalse(PedestrianMath.WillPassClose(me + Vector3.right * 4f, Vector3.zero, north, 1.5f, 2.5f), "4 m to the side");
            Assert.IsFalse(PedestrianMath.WillPassClose(me, Vector3.zero, north * 0.5f, 1.5f, 2.5f), "2 s away: not yet");
            Assert.IsFalse(PedestrianMath.WillPassClose(me, new Vector3(0f, 0f, 12f), north, 1.5f, 2.5f), "already gone past");
            Assert.IsFalse(PedestrianMath.WillPassClose(me, Vector3.zero, Vector3.zero, 1.5f, 2.5f), "a parked car");
            Assert.IsTrue(PedestrianMath.WillPassClose(me + Vector3.up * 3f, Vector3.zero, north, 1.5f, 2.5f), "measured flat");
        }

        [Test]
        public void A_pedestrian_steps_aside_to_the_side_it_is_already_on_and_flees_straight_away()
        {
            Vector3 north = new Vector3(0f, 0f, 10f);
            Assert.AreEqual(Vector3.right, PedestrianMath.DodgeDirection(new Vector3(0.5f, 0f, 10f), Vector3.zero, north));
            Assert.AreEqual(Vector3.left, PedestrianMath.DodgeDirection(new Vector3(-0.5f, 0f, 10f), Vector3.zero, north));
            Assert.AreEqual(Vector3.zero, PedestrianMath.DodgeDirection(Vector3.forward, Vector3.zero, Vector3.zero));

            Assert.AreEqual(Vector3.back, PedestrianMath.FleeDirection(Vector3.zero, new Vector3(0f, 2f, 5f), Vector3.right));
            Assert.AreEqual(Vector3.right, PedestrianMath.FleeDirection(Vector3.zero, Vector3.zero, Vector3.right), "on top of the danger");
        }

        [Test]
        public void One_who_went_down_comes_back_out_of_every_players_way()
        {
            var nodes = new List<Vector3> { Vector3.zero, new Vector3(50f, 0f, 0f), new Vector3(100f, 0f, 0f), new Vector3(130f, 0f, 0f) };
            var players = new List<Vector3> { new Vector3(10f, 0f, 0f) };
            for (float r = 0f; r <= 1f; r += 0.1f)
            {
                int node = PedestrianMath.ReplacementNode(nodes, players, 60f, r);
                Assert.That(node == 2 || node == 3, $"r={r}: node {node} is too close");
            }
            players.Add(new Vector3(115f, 0f, 0f));
            Assert.AreEqual(1, PedestrianMath.ReplacementNode(nodes, players, 60f, 0.5f), "nowhere is far enough: the furthest from anyone");
            Assert.AreEqual(0, PedestrianMath.ReplacementNode(nodes, new List<Vector3>(), 60f, 0f), "no players: anywhere");
            Assert.AreEqual(5f, PedestrianMath.NearestGap(new Vector3(0f, 9f, 0f), new List<Vector3> { new Vector3(3f, 0f, 4f) }), 1e-4f);
        }
    }
}

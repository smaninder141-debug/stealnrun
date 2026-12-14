using NUnit.Framework;
using StealAndRun.Combat;
using UnityEngine;

namespace StealAndRun.Tests
{
    public class CombatMathTests
    {
        [Test]
        public void Damage_is_full_in_the_best_range_and_fades_outside_it()
        {
            // Rifle: best 15–60 m, reaches 120 m, 0.75 at point blank, 0.6 at maximum range.
            Assert.AreEqual(0.75f, WeaponMath.RangeMultiplier(0f, 15f, 60f, 120f, 0.75f, 0.6f), 0.001f);
            Assert.AreEqual(0.875f, WeaponMath.RangeMultiplier(7.5f, 15f, 60f, 120f, 0.75f, 0.6f), 0.001f);
            Assert.AreEqual(1f, WeaponMath.RangeMultiplier(15f, 15f, 60f, 120f, 0.75f, 0.6f), 0.001f);
            Assert.AreEqual(1f, WeaponMath.RangeMultiplier(60f, 15f, 60f, 120f, 0.75f, 0.6f), 0.001f);
            Assert.AreEqual(0.8f, WeaponMath.RangeMultiplier(90f, 15f, 60f, 120f, 0.75f, 0.6f), 0.001f);
            Assert.AreEqual(0.6f, WeaponMath.RangeMultiplier(120f, 15f, 60f, 120f, 0.75f, 0.6f), 0.001f);
            Assert.AreEqual(0f, WeaponMath.RangeMultiplier(121f, 15f, 60f, 120f, 0.75f, 0.6f));
            // Pistol: no minimum range.
            Assert.AreEqual(1f, WeaponMath.RangeMultiplier(0f, 0f, 25f, 60f, 1f, 0.4f));
        }

        [Test]
        public void Armor_soaks_damage_before_health()
        {
            float armor = 50f, health = 100f;
            WeaponMath.ApplyDamage(30f, ref armor, ref health);
            Assert.AreEqual(20f, armor);
            Assert.AreEqual(100f, health);
            WeaponMath.ApplyDamage(30f, ref armor, ref health);
            Assert.AreEqual(0f, armor);
            Assert.AreEqual(90f, health);
            WeaponMath.ApplyDamage(500f, ref armor, ref health);
            Assert.AreEqual(0f, health, "health never goes below zero");
        }

        [Test]
        public void Server_refuses_shots_that_are_too_fast_empty_or_mid_reload()
        {
            const float interval = 0.2f, slack = 0.75f;
            Assert.IsTrue(WeaponMath.FireAllowed(10.0, double.NegativeInfinity, interval, 12, false, slack), "first shot");
            Assert.IsTrue(WeaponMath.FireAllowed(10.16, 10.0, interval, 12, false, slack), "a little early is jitter");
            Assert.IsFalse(WeaponMath.FireAllowed(10.1, 10.0, interval, 12, false, slack), "twice the fire rate is not");
            Assert.IsFalse(WeaponMath.FireAllowed(11.0, 10.0, interval, 0, false, slack), "empty");
            Assert.IsFalse(WeaponMath.FireAllowed(11.0, 10.0, interval, 5, true, slack), "reloading");
        }

        [Test]
        public void Distance_to_a_shot_line_is_measured_to_the_segment()
        {
            var a = Vector3.zero;
            var b = new Vector3(0f, 0f, 10f);
            Assert.AreEqual(2f, WeaponMath.DistanceToSegment(new Vector3(2f, 0f, 5f), a, b), 0.001f);
            Assert.AreEqual(5f, WeaponMath.DistanceToSegment(new Vector3(0f, 0f, 15f), a, b), 0.001f, "beyond the end");
            Assert.AreEqual(3f, WeaponMath.DistanceToSegment(new Vector3(0f, 3f, -0f), a, a), 0.001f, "zero-length line");
        }

        [Test]
        public void Spread_stays_inside_its_cone()
        {
            var forward = new Vector3(1f, 0.2f, -0.5f).normalized;
            Assert.AreEqual(0f, Vector3.Angle(forward, WeaponMath.Spread(forward, 0f, 0.5f, 0.5f)), 0.01f);
            Assert.AreEqual(0f, Vector3.Angle(forward, WeaponMath.Spread(forward, 5f, 0f, 0.3f)), 0.01f, "centre of the cone");
            for (int i = 0; i <= 10; i++)
            for (int j = 0; j <= 10; j++)
            {
                Vector3 d = WeaponMath.Spread(forward, 5f, i / 10f, j / 10f);
                Assert.LessOrEqual(Vector3.Angle(forward, d), 5.01f);
                Assert.AreEqual(1f, d.magnitude, 0.001f);
            }
            Assert.AreEqual(5f, Vector3.Angle(forward, WeaponMath.Spread(forward, 5f, 1f, 0.7f)), 0.01f, "edge of the cone");
        }

        [Test]
        public void Car_hits_knock_down_at_low_speed_and_down_at_high_speed()
        {
            Assert.AreEqual(WeaponMath.CarHit.None, WeaponMath.CarHitOutcome(5f, 8f, 60f, 95f, out float damage));
            Assert.AreEqual(0f, damage);
            Assert.AreEqual(WeaponMath.CarHit.Knockdown, WeaponMath.CarHitOutcome(30f, 8f, 60f, 95f, out damage));
            Assert.AreEqual(47.5f, damage, 0.001f);
            Assert.AreEqual(WeaponMath.CarHit.Knockdown, WeaponMath.CarHitOutcome(59f, 8f, 60f, 95f, out damage));
            Assert.Less(damage, 100f, "a hit below the downing speed never downs a healthy player by itself");
            Assert.AreEqual(WeaponMath.CarHit.Downed, WeaponMath.CarHitOutcome(60f, 8f, 60f, 95f, out _));
        }
    }
}

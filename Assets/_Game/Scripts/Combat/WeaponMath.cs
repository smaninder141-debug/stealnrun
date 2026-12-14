using UnityEngine;

namespace StealAndRun.Combat
{
    /// <summary>Pure combat sums, unit-tested (TECH §6.4).</summary>
    public static class WeaponMath
    {
        /// <summary>Full damage inside the best range, fading towards point blank and towards maximum range.</summary>
        public static float RangeMultiplier(float distance, float bestMin, float bestMax, float maxRange, float nearMultiplier, float farMultiplier)
        {
            if (distance > maxRange) return 0f;
            if (distance < bestMin) return Mathf.Lerp(nearMultiplier, 1f, bestMin <= 0f ? 1f : distance / bestMin);
            if (distance <= bestMax) return 1f;
            return Mathf.Lerp(1f, farMultiplier, maxRange <= bestMax ? 1f : (distance - bestMax) / (maxRange - bestMax));
        }

        /// <summary>Armor soaks damage first. Returns what is left of armor and health.</summary>
        public static void ApplyDamage(float damage, ref float armor, ref float health)
        {
            if (damage <= 0f) return;
            float soaked = Mathf.Min(armor, damage);
            armor -= soaked;
            health = Mathf.Max(0f, health - (damage - soaked));
        }

        /// <summary>The server's fire-rate and ammo gate.</summary>
        public static bool FireAllowed(double now, double lastShot, float interval, int ammo, bool reloading, float slack)
        {
            if (ammo <= 0 || reloading) return false;
            return now - lastShot >= interval * slack;
        }

        /// <summary>Shortest distance from a point to the segment a-b.</summary>
        public static float DistanceToSegment(Vector3 point, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float length2 = ab.sqrMagnitude;
            if (length2 < 1e-6f) return Vector3.Distance(point, a);
            float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / length2);
            return Vector3.Distance(point, a + ab * t);
        }

        /// <summary>A random direction inside a cone around <paramref name="forward"/>.</summary>
        public static Vector3 Spread(Vector3 forward, float halfAngleDegrees, float random01A, float random01B)
        {
            if (halfAngleDegrees <= 0f) return forward.normalized;
            float angle = halfAngleDegrees * Mathf.Sqrt(random01A); // even over the disc
            float roll = random01B * 360f;
            Quaternion look = Quaternion.LookRotation(forward);
            return look * Quaternion.Euler(0f, 0f, roll) * Quaternion.Euler(angle, 0f, 0f) * Vector3.forward;
        }

        public enum CarHit { None, Knockdown, Downed }

        /// <summary>GDD §6.3: knocked down at low speed, downed outright at high speed.</summary>
        public static CarHit CarHitOutcome(float kmh, float minKmh, float downKmh, float maxDamage, out float damage)
        {
            damage = 0f;
            if (kmh < minKmh) return CarHit.None;
            if (kmh >= downKmh) return CarHit.Downed;
            damage = maxDamage * (kmh / downKmh);
            return CarHit.Knockdown;
        }
    }
}

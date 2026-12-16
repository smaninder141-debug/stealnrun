using UnityEngine;

namespace StealAndRun.Vehicles
{
    /// <summary>The pure rules of stealing a car (GDD §7), kept apart from the networked parts so they can be unit-tested.</summary>
    public static class TheftMath
    {
        /// <summary>A hold's progress (0 to 1) after <paramref name="dt"/> more seconds of a <paramref name="seconds"/>-long job.</summary>
        public static float Advance(float progress, float dt, float seconds) =>
            Mathf.Clamp01(progress + dt / Mathf.Max(0.01f, seconds));

        /// <summary>Does the car alarm go off, for a roll in [0, 1)?</summary>
        public static bool AlarmTrips(float roll, float chance) => roll < chance;

        /// <summary>Is an AI-driven car going slowly enough (either way) to pull its driver out?</summary>
        public static bool SlowEnoughToCarjack(float speed, float maxSpeed) => Mathf.Abs(speed) <= maxSpeed;

        /// <summary>Is a robber at a ringing car: in it, or within <paramref name="range"/> of its body?</summary>
        public static bool AtTheCar(bool inside, float distance, float range) => inside || distance <= range;
    }
}

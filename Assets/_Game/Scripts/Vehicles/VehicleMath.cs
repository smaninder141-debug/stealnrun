using System;

namespace StealAndRun.Vehicles
{
    /// <summary>Pure driving formulas, unit-tested.</summary>
    public static class VehicleMath
    {
        /// <summary>Engine output falls linearly to zero over the last part of the speed range.</summary>
        public const float TaperStart = 0.7f;

        /// <summary>0..1 share of full engine force available at this speed.</summary>
        public static float EngineFactor(float speed, float topSpeed)
        {
            if (topSpeed <= 0f) return 0f;
            float t = Math.Abs(speed) / topSpeed;
            if (t <= TaperStart) return 1f;
            if (t >= 1f) return 0f;
            return (1f - t) / (1f - TaperStart);
        }

        /// <summary>Steering lock narrows with speed so the car stays controllable when fast.</summary>
        public static float SteerAngle(float speed, float topSpeed, float lowSpeedAngle, float topSpeedAngle)
        {
            float t = topSpeed <= 0f ? 0f : Math.Min(1f, Math.Abs(speed) / topSpeed);
            // Ease out: most of the reduction happens early.
            float k = 1f - (1f - t) * (1f - t);
            return lowSpeedAngle + (topSpeedAngle - lowSpeedAngle) * k;
        }

        /// <summary>Damage from a crash that changed the car's velocity by <paramref name="deltaV"/> m/s.</summary>
        public static float CrashDamage(float deltaV, float minDeltaV, float damagePerMs, float maxDamage)
        {
            if (deltaV <= minDeltaV) return 0f;
            return Math.Min(maxDamage, (deltaV - minDeltaV) * damagePerMs);
        }

        /// <summary>First free seat, driver first. -1 if full.</summary>
        public static int FirstFreeSeat(System.Collections.Generic.IReadOnlyList<ulong> seats, ulong empty)
        {
            for (int i = 0; i < seats.Count; i++)
                if (seats[i] == empty) return i;
            return -1;
        }
    }
}

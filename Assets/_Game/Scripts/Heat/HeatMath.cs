using System.Collections.Generic;
using UnityEngine;

namespace StealAndRun.Heat
{
    /// <summary>What a robber did that the city noticed: the crime table (GDD §4.3).</summary>
    public enum Crime : byte
    {
        /// <summary>A robbery alarm tripped on a target this robber worked (no witness needed).</summary>
        RobberyAlarm,
        /// <summary>A weapon out in public, seen by a witness who phones it in. Reported from M6.3 / M7.</summary>
        WeaponSeen,
        /// <summary>Pulled a driver out of their car. Reported from M7.4.</summary>
        Carjacking,
        /// <summary>Hotwired a parked car and its alarm went off. Reported from M7.4.</summary>
        HotwireAlarm,
        /// <summary>Ran someone over.</summary>
        HitAndRun,
        /// <summary>Fired a gun.</summary>
        FiredGun,
        /// <summary>Hit a police officer with a shot.</summary>
        ShotAtPolice,
        /// <summary>Downed a police officer.</summary>
        DownedOfficer,
    }

    /// <summary>The pure rules of heat (GDD §4.3), kept apart from the networked parts so they can be unit-tested.</summary>
    public static class HeatMath
    {
        /// <summary>A crime that makes heat "at least" something never lowers it.</summary>
        public static int AtLeast(int level, int minimum, int maxHeat) => Mathf.Clamp(Mathf.Max(level, minimum), 0, maxHeat);

        /// <summary>A crime that adds heat, capped.</summary>
        public static int Add(int level, int amount, int maxHeat) => Mathf.Clamp(level + amount, 0, maxHeat);

        /// <summary>
        /// A robber's heat after <paramref name="crime"/>: some crimes raise it to at least a level, others add to it
        /// (GDD §4.3). <paramref name="tier"/> is the robbery target's tier for <see cref="Crime.RobberyAlarm"/>.
        /// </summary>
        public static int AfterCrime(int level, Crime crime, int tier, Balance.HeatRules rules)
        {
            int max = rules.maxHeat;
            switch (crime)
            {
                case Crime.RobberyAlarm: return AtLeast(level, AlarmHeat(tier, rules.alarmHeatByTier), max);
                case Crime.WeaponSeen: return AtLeast(level, rules.weaponSeenHeat, max);
                case Crime.Carjacking:
                case Crime.HotwireAlarm:
                case Crime.HitAndRun: return Add(level, rules.vehicleCrimeAdd, max);
                case Crime.FiredGun: return AtLeast(level, rules.firedGunHeat, max);
                case Crime.ShotAtPolice: return AtLeast(level, rules.shotAtPoliceHeat, max);
                case Crime.DownedOfficer: return Add(level, rules.downedOfficerAdd, max);
                default: return level;
            }
        }

        /// <summary>A crime counts only if it is witnessed, except an alarm, which reports itself.</summary>
        public static bool NeedsWitness(Crime crime) => crime != Crime.RobberyAlarm;

        /// <summary>
        /// Whether crime number <paramref name="id"/> counts now: only when it is witnessed and has not counted before,
        /// however often it is reported (a crime that goes on, such as stealing a car while its alarm rings, is reported
        /// again and again under one number) and whoever saw it (a cop, or a civilian's call). Marks it counted.
        /// </summary>
        public static bool CountsOnce(int id, HashSet<int> counted, bool witnessed)
        {
            if (!witnessed || counted.Contains(id)) return false;
            counted.Add(id);
            return true;
        }

        /// <summary>The heat a robbery alarm gives, by target tier (1–3).</summary>
        public static int AlarmHeat(int tier, int[] byTier)
        {
            if (byTier == null || byTier.Length == 0) return 0;
            return byTier[Mathf.Clamp(tier, 1, byTier.Length) - 1];
        }

        /// <summary>How long a Hunted robber must stay hidden to drop one level from <paramref name="level"/>.</summary>
        public static float StepSeconds(int level, float perLevel) => Mathf.Max(0, level) * perLevel;

        /// <summary>
        /// <paramref name="seconds"/> more spent Hunted: the step fills and heat drops a level each time it is full
        /// (time left over carries into the next step). At heat 0 there is nothing to count.
        /// </summary>
        public static void Cool(ref int level, ref float progress, float seconds, float perLevel)
        {
            if (level <= 0 || perLevel <= 0f) { level = Mathf.Max(0, level); progress = 0f; return; }
            progress += seconds;
            while (level > 0 && progress >= StepSeconds(level, perLevel))
            {
                progress -= StepSeconds(level, perLevel);
                level--;
            }
            if (level == 0) progress = 0f;
        }

        /// <summary>Seconds of being Hunted until heat reaches 0 from <paramref name="level"/> with this much of the step done.</summary>
        public static float SecondsToCool(int level, float progress, float perLevel)
        {
            float total = 0f;
            for (int k = 1; k <= level; k++) total += StepSeconds(k, perLevel);
            return Mathf.Max(0f, total - progress);
        }

        /// <summary>
        /// The search circle around a Hunted robber's last known position: full size when they were lost, shrinking
        /// to nothing as their heat cools to 0.
        /// </summary>
        public static float SearchRadius(float secondsLeft, float secondsAtStart, float fullRadius) =>
            secondsAtStart <= 0f ? 0f : fullRadius * Mathf.Clamp01(secondsLeft / secondsAtStart);
    }
}

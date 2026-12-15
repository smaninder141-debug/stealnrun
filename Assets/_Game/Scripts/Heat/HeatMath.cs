using UnityEngine;

namespace StealAndRun.Heat
{
    /// <summary>The pure rules of heat (GDD §4.3), kept apart from the networked parts so they can be unit-tested.</summary>
    public static class HeatMath
    {
        /// <summary>A crime that makes heat "at least" something never lowers it.</summary>
        public static int AtLeast(int level, int minimum, int maxHeat) => Mathf.Clamp(Mathf.Max(level, minimum), 0, maxHeat);

        /// <summary>A crime that adds heat, capped.</summary>
        public static int Add(int level, int amount, int maxHeat) => Mathf.Clamp(level + amount, 0, maxHeat);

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

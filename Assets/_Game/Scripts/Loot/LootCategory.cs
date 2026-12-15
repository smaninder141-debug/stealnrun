using UnityEngine;

namespace StealAndRun.Loot
{
    /// <summary>What a bag holds (GDD §4.2). Fences pay differently per category from M5.5.</summary>
    public enum LootCategory : byte
    {
        Cash = 0,
        Jewelry = 1,
        Electronics = 2,
        Valuables = 3,
    }

    public static class LootColors
    {
        public static Color Of(LootCategory category)
        {
            switch (category)
            {
                case LootCategory.Cash: return new Color(0.25f, 0.7f, 0.3f);
                case LootCategory.Jewelry: return new Color(0.3f, 0.8f, 0.9f);
                case LootCategory.Electronics: return new Color(0.45f, 0.5f, 0.65f);
                default: return new Color(0.8f, 0.35f, 0.75f);
            }
        }
    }
}

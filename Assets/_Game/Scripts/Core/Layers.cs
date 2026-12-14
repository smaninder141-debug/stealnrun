namespace StealAndRun
{
    /// <summary>Physics layers (TECH §6.8). Created by the editor menu "Steal and Run/Setup/Layers".</summary>
    public static class Layers
    {
        public const int Player = 6;
        public const int Vehicle = 7;
        public const int Loot = 8;
        public const int Interactable = 9;
        public const int AI = 10;
        public const int World = 11;
        public const int VisionBlocker = 12;
        public const int Trigger = 13;
        /// <summary>Trigger volumes that only bullets see: the exact shape of a body (TECH §6.8).</summary>
        public const int Hitbox = 14;

        public static readonly (int index, string name)[] All =
        {
            (Player, "Player"), (Vehicle, "Vehicle"), (Loot, "Loot"), (Interactable, "Interactable"),
            (AI, "AI"), (World, "World"), (VisionBlocker, "VisionBlocker"), (Trigger, "Trigger"), (Hitbox, "Hitbox"),
        };

        /// <summary>Things a body or a camera cannot pass through.</summary>
        public const int SolidMask = (1 << 0) | (1 << World) | (1 << VisionBlocker) | (1 << Vehicle);
    }
}

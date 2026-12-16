using UnityEngine;

namespace StealAndRun.Match
{
    /// <summary>The two sides of a match (GDD §3.2). None = not assigned, or "no preference".</summary>
    public enum Team : byte
    {
        None = 0,
        Robbers = 1,
        Cops = 2,
    }

    /// <summary>The four states a match moves through (GDD §3.1).</summary>
    public enum MatchPhase : byte
    {
        Lobby = 0,
        Prep = 1,
        Play = 2,
        Results = 3,
    }

    /// <summary>
    /// Greybox team colours (GDD §12): robbers' orange and police blue, worn head to foot. A clean robber shows their
    /// outfit to the cops instead (<see cref="OutfitMath.SeenBy"/>).
    /// </summary>
    public static class TeamColors
    {
        public static readonly Color Robbers = new Color(0.95f, 0.55f, 0.15f);
        public static readonly Color Cops = new Color(0.25f, 0.5f, 0.95f);
        public static readonly Color Unassigned = new Color(0.7f, 0.7f, 0.7f);

        public static Color Of(Team team) => team == Team.Cops ? Cops : team == Team.Robbers ? Robbers : Unassigned;
        public static string Name(Team team) => team == Team.Cops ? "Cops" : team == Team.Robbers ? "Robbers" : "—";
    }

    /// <summary>
    /// GDD §12: colours that mean something, which outfits keep clear of (in shade and in sun; EditMode-tested). The
    /// team colours are <see cref="TeamColors"/>'; bags have their own per category (<c>LootColors</c>).
    /// </summary>
    public static class ReservedColours
    {
        /// <summary>Loot and money on the HUD.</summary>
        public static readonly Color Gold = new Color(1f, 0.82f, 0.25f);
        public static readonly Color HeatRed = new Color(1f, 0.25f, 0.2f);
        /// <summary>The outline of things you can use.</summary>
        public static readonly Color Interactable = Color.white;
        /// <summary>A witness's phone at their ear (GDD §9.1): it must stand out against any top.</summary>
        public static readonly Color Phone = new Color(0.3f, 0.95f, 1f);
    }
}

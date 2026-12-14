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

    /// <summary>Greybox team colours. Replaced by outfits in the art pass.</summary>
    public static class TeamColors
    {
        public static readonly Color Robbers = new Color(0.95f, 0.55f, 0.15f);
        public static readonly Color Cops = new Color(0.25f, 0.5f, 0.95f);
        public static readonly Color Unassigned = new Color(0.7f, 0.7f, 0.7f);

        public static Color Of(Team team) => team == Team.Cops ? Cops : team == Team.Robbers ? Robbers : Unassigned;
        public static string Name(Team team) => team == Team.Cops ? "Cops" : team == Team.Robbers ? "Robbers" : "—";
    }
}

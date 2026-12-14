using System.Collections.Generic;

namespace StealAndRun.Match
{
    /// <summary>Server: puts the players on teams using the split table (GDD §3.2).</summary>
    public static class TeamManager
    {
        static readonly List<Team> s_wishes = new List<Team>();

        /// <summary>Re-deals the teams from everyone's wishes. Only called while the line-up may still change.</summary>
        public static void AssignTeams(IReadOnlyList<MatchPlayer> players, IReadOnlyList<int> copsByPlayerCount)
        {
            s_wishes.Clear();
            foreach (var player in players) s_wishes.Add(player.Wish);
            Team[] teams = TeamMath.Assign(s_wishes, copsByPlayerCount);
            for (int i = 0; i < players.Count; i++) players[i].ServerSetTeam(teams[i]);
        }

        public static int Count(Team team)
        {
            int count = 0;
            foreach (var player in MatchPlayer.All)
                if (player.Team == team) count++;
            return count;
        }

        public static int ReadyCount()
        {
            int count = 0;
            foreach (var player in MatchPlayer.All)
                if (player.Ready) count++;
            return count;
        }
    }
}

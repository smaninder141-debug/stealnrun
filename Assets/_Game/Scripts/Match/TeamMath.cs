using System.Collections.Generic;

namespace StealAndRun.Match
{
    /// <summary>
    /// Pure rules for teams and the match (GDD §3.1, §3.2). No Unity objects, so it is unit-tested.
    /// </summary>
    public static class TeamMath
    {
        /// <summary>
        /// GDD §5: to a cop, a robber with no heat passes for a civilian. Cops see no team colour on them, and
        /// hurting one breaks the rules of engagement.
        /// </summary>
        public static bool LooksClean(Team viewer, Team team, int heat) =>
            viewer == Team.Cops && team == Team.Robbers && heat <= 0;

        /// <summary>
        /// How many of <paramref name="players"/> are cops. <paramref name="copsByPlayerCount"/> is the
        /// GDD table, indexed by the number of players; counts past its end use the last entry.
        /// </summary>
        public static int CopsFor(int players, IReadOnlyList<int> copsByPlayerCount)
        {
            if (players <= 0 || copsByPlayerCount == null || copsByPlayerCount.Count == 0) return 0;
            int index = players < copsByPlayerCount.Count ? players : copsByPlayerCount.Count - 1;
            int cops = copsByPlayerCount[index];
            return cops < 0 ? 0 : cops > players ? players : cops;
        }

        /// <summary>
        /// Gives every player a team so the split matches the table. Players are listed in the order
        /// they joined. A wish is granted while that team has room, earlier players first; everyone
        /// else fills what is left, robbers first.
        /// </summary>
        public static Team[] Assign(IReadOnlyList<Team> wishes, IReadOnlyList<int> copsByPlayerCount)
        {
            int count = wishes.Count;
            var result = new Team[count];
            int copsLeft = CopsFor(count, copsByPlayerCount);
            int robbersLeft = count - copsLeft;

            for (int i = 0; i < count; i++)
            {
                if (wishes[i] == Team.Cops && copsLeft > 0) { result[i] = Team.Cops; copsLeft--; }
                else if (wishes[i] == Team.Robbers && robbersLeft > 0) { result[i] = Team.Robbers; robbersLeft--; }
            }
            for (int i = 0; i < count; i++)
            {
                if (result[i] != Team.None) continue;
                if (robbersLeft > 0) { result[i] = Team.Robbers; robbersLeft--; }
                else { result[i] = Team.Cops; copsLeft--; }
            }
            return result;
        }

        /// <summary>The host may start once enough players are in and every one of them is ready.</summary>
        public static bool CanStart(int players, int ready, int minPlayers) =>
            players >= minPlayers && players > 0 && ready >= players;

        public static MatchPhase Next(MatchPhase phase) =>
            phase == MatchPhase.Results ? MatchPhase.Lobby : (MatchPhase)((int)phase + 1);

        /// <summary>
        /// Who wins when the clock runs out. Until the Crew Take exists (milestone 5) the robbers have
        /// no way to reach their target, so time running out is always a win for the cops (GDD §3.3).
        /// </summary>
        public static Team WinnerAtTimeUp() => Team.Cops;

        /// <summary>mm:ss for the match clock.</summary>
        public static string Clock(float seconds)
        {
            int total = seconds <= 0f ? 0 : (int)System.Math.Ceiling(seconds);
            return $"{total / 60}:{total % 60:00}";
        }
    }
}

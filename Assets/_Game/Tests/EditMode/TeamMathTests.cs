using NUnit.Framework;
using StealAndRun.Match;
using UnityEngine;

namespace StealAndRun.Tests
{
    /// <summary>Team split and match rules (GDD §3.1, §3.2).</summary>
    public class TeamMathTests
    {
        static readonly int[] Table = ScriptableObject.CreateInstance<Balance>().match.copsByPlayerCount;

        static int Count(Team[] teams, Team team)
        {
            int n = 0;
            foreach (var t in teams) if (t == team) n++;
            return n;
        }

        [TestCase(2, 1)] [TestCase(3, 1)] [TestCase(4, 1)] [TestCase(5, 2)]
        [TestCase(6, 2)] [TestCase(7, 3)] [TestCase(8, 3)]
        public void The_split_follows_the_design_table(int players, int cops)
        {
            Assert.AreEqual(cops, TeamMath.CopsFor(players, Table));
            var teams = TeamMath.Assign(new Team[players], Table);
            Assert.AreEqual(cops, Count(teams, Team.Cops));
            Assert.AreEqual(players - cops, Count(teams, Team.Robbers));
        }

        [Test]
        public void A_clean_robber_looks_like_a_civilian_to_cops_only()
        {
            Assert.AreEqual(TeamColors.Civilian, TeamColors.SeenBy(Team.Cops, Team.Robbers, 0), "clean robber, seen by a cop");
            Assert.AreEqual(TeamColors.Robbers, TeamColors.SeenBy(Team.Cops, Team.Robbers, 1), "heat 1: the cover is blown");
            Assert.AreEqual(TeamColors.Robbers, TeamColors.SeenBy(Team.Robbers, Team.Robbers, 0), "robbers know each other");
            Assert.AreEqual(TeamColors.Cops, TeamColors.SeenBy(Team.Cops, Team.Cops, 0));
            Assert.AreEqual(TeamColors.Cops, TeamColors.SeenBy(Team.Robbers, Team.Cops, 0));
            Assert.AreEqual(TeamColors.Robbers, TeamColors.SeenBy(Team.None, Team.Robbers, 0), "the lobby has no secrets");
            Assert.AreNotEqual(TeamColors.Robbers, TeamColors.Civilian);
            Assert.AreNotEqual(TeamColors.Cops, TeamColors.Civilian);
        }

        [Test]
        public void Only_a_robber_with_no_heat_looks_clean_and_only_to_cops()
        {
            Assert.IsTrue(TeamMath.LooksClean(Team.Cops, Team.Robbers, 0), "hurting one breaks the rules of engagement");
            Assert.IsFalse(TeamMath.LooksClean(Team.Cops, Team.Robbers, 1), "heat 1: fair game");
            Assert.IsFalse(TeamMath.LooksClean(Team.Cops, Team.Cops, 0), "another cop is not a clean robber");
            Assert.IsFalse(TeamMath.LooksClean(Team.Robbers, Team.Robbers, 0), "robbers know each other");
            Assert.IsFalse(TeamMath.LooksClean(Team.Robbers, Team.Cops, 0));
            Assert.IsFalse(TeamMath.LooksClean(Team.None, Team.Robbers, 0));
        }

        [Test]
        public void One_player_alone_is_a_robber()
        {
            Assert.AreEqual(0, TeamMath.CopsFor(1, Table));
            Assert.AreEqual(Team.Robbers, TeamMath.Assign(new[] { Team.Cops }, Table)[0]);
            Assert.AreEqual(0, TeamMath.Assign(new Team[0], Table).Length);
        }

        [Test]
        public void A_wish_is_granted_while_the_team_has_room()
        {
            var teams = TeamMath.Assign(new[] { Team.None, Team.Cops }, Table);
            Assert.AreEqual(Team.Robbers, teams[0]);
            Assert.AreEqual(Team.Cops, teams[1]);

            teams = TeamMath.Assign(new[] { Team.None, Team.None, Team.None, Team.Cops }, Table);
            Assert.AreEqual(Team.Cops, teams[3], "the last player asked for the only cop seat and gets it");
        }

        [Test]
        public void Too_many_wishes_for_one_team_go_to_whoever_joined_first()
        {
            // Four players, one cop seat, everybody wants it.
            var teams = TeamMath.Assign(new[] { Team.Cops, Team.Cops, Team.Cops, Team.Cops }, Table);
            Assert.AreEqual(Team.Cops, teams[0]);
            Assert.AreEqual(3, Count(teams, Team.Robbers));

            // Eight players who all want to rob: three are moved to the cops, the latest ones.
            var all = new Team[8];
            for (int i = 0; i < all.Length; i++) all[i] = Team.Robbers;
            teams = TeamMath.Assign(all, Table);
            Assert.AreEqual(5, Count(teams, Team.Robbers));
            for (int i = 0; i < 5; i++) Assert.AreEqual(Team.Robbers, teams[i]);
            for (int i = 5; i < 8; i++) Assert.AreEqual(Team.Cops, teams[i]);
        }

        [Test]
        public void Nobody_is_left_without_a_team()
        {
            for (int players = 1; players <= 8; players++)
                Assert.AreEqual(0, Count(TeamMath.Assign(new Team[players], Table), Team.None));
        }

        [Test]
        public void A_match_starts_only_when_everyone_is_ready()
        {
            Assert.IsFalse(TeamMath.CanStart(0, 0, 1));
            Assert.IsFalse(TeamMath.CanStart(3, 2, 2));
            Assert.IsTrue(TeamMath.CanStart(3, 3, 2));
            Assert.IsFalse(TeamMath.CanStart(1, 1, 2), "not enough players");
        }

        [Test]
        public void Phases_run_in_a_loop_and_the_clock_reads_minutes_and_seconds()
        {
            Assert.AreEqual(MatchPhase.Prep, TeamMath.Next(MatchPhase.Lobby));
            Assert.AreEqual(MatchPhase.Play, TeamMath.Next(MatchPhase.Prep));
            Assert.AreEqual(MatchPhase.Results, TeamMath.Next(MatchPhase.Play));
            Assert.AreEqual(MatchPhase.Lobby, TeamMath.Next(MatchPhase.Results));
            Assert.AreEqual("15:00", TeamMath.Clock(900f));
            Assert.AreEqual("0:30", TeamMath.Clock(29.2f));
            Assert.AreEqual("0:00", TeamMath.Clock(-1f));
            Assert.AreEqual(Team.Cops, TeamMath.WinnerAtTimeUp());
        }
    }
}

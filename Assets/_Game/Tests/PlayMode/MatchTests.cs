using System.Collections;
using NUnit.Framework;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using UnityEngine;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>
    /// Host-side checks of the match flow and the busted rules (GDD §3.1, §4.5). Arrests between two
    /// players over a real connection are checked with the bot client ("-bot match").
    /// </summary>
    public class MatchTests : SandboxTestBase
    {
        static readonly Vector3 Safehouse = new Vector3(-46f, 0f, 0f);

        IEnumerator WaitForMatch()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && PlayerAvatar.Local.Match.Team != Team.None);
            Assert.IsNotNull(MatchManager.Instance, "the host spawns the match object");
        }

        IEnumerator StartMatch()
        {
            yield return WaitForMatch();
            var mine = PlayerAvatar.Local.Match;
            mine.RequestReadyRpc(true);
            yield return null;
            MatchManager.Instance.RequestStartRpc();
            yield return WaitUntil(() => MatchManager.Instance.Phase == MatchPhase.Prep);
            Assert.AreEqual(MatchPhase.Prep, MatchManager.Instance.Phase);
            yield return new WaitForSeconds(0.5f);
        }

        [UnityTest]
        public IEnumerator The_lobby_is_a_warm_up_and_the_host_needs_everyone_ready()
        {
            yield return WaitForMatch();
            var match = MatchManager.Instance;
            var mine = PlayerAvatar.Local.Match;

            Assert.AreEqual(MatchPhase.Lobby, match.Phase);
            Assert.AreEqual(Team.Robbers, mine.Team, "one player alone is a robber");
            Assert.IsTrue(match.CombatAllowed, "the warm-up lets you shoot");
            Assert.IsFalse(match.CanStart, "nobody is ready yet");

            match.RequestStartRpc();
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(MatchPhase.Lobby, match.Phase, "start is refused until everyone is ready");

            mine.RequestTeamRpc(Team.Cops);
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(Team.Cops, mine.Wish);
            Assert.AreEqual(Team.Robbers, mine.Team, "with one player there is no cop seat to give");
        }

        [UnityTest]
        public IEnumerator A_match_runs_through_every_phase_and_can_be_started_again()
        {
            yield return StartMatch();
            var match = MatchManager.Instance;
            var avatar = PlayerAvatar.Local;
            var mine = avatar.Match;

            // ---- Prep
            Assert.AreEqual(1, match.MatchNumber);
            Assert.Greater(match.SecondsLeft, 25f);
            Assert.Less(Vector3.Distance(avatar.transform.position, Safehouse), 8f, "robbers start at the Safehouse");
            avatar.Weapons.Equip(0);
            yield return null;
            Assert.IsFalse(avatar.Weapons.TryFire(avatar.transform.position + avatar.transform.forward * 5f, false),
                "weapons are locked during Prep");

            mine.RequestTeamRpc(Team.None);
            mine.RequestReadyRpc(false);
            yield return new WaitForSeconds(0.2f);
            Assert.IsTrue(mine.Ready, "lobby choices cannot be changed once the match has started");

            // ---- Play
            match.ServerSkipPhase();
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(MatchPhase.Play, match.Phase);
            Assert.Greater(match.SecondsLeft, 890f, "fifteen minutes on the clock");
            Assert.IsTrue(avatar.Weapons.TryFire(avatar.transform.position + avatar.transform.forward * 5f, false));

            // ---- Results
            match.ServerSkipPhase();
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual(MatchPhase.Results, match.Phase);
            Assert.AreEqual(Team.Cops, match.Winner, "time ran out");
            Assert.IsFalse(match.CombatAllowed);

            // ---- back to the lobby
            match.ServerSkipPhase();
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(MatchPhase.Lobby, match.Phase);
            Assert.IsFalse(mine.Ready, "everyone has to ready up again");
            Assert.Less(Mathf.Abs(avatar.transform.position.z + 17f), 0.6f, "back on the lobby spawn ring");
            Assert.AreEqual(12, avatar.Weapons.Ammo, "magazines are refilled");

            // ---- and again
            yield return StartMatch();
            Assert.AreEqual(2, match.MatchNumber);
            Assert.AreEqual(MatchPhase.Prep, match.Phase);
        }

        [UnityTest]
        public IEnumerator Starting_a_match_puts_the_cars_back_and_empties_them()
        {
            yield return WaitForMatch();
            yield return WaitUntil(() => Vehicle.All.Count >= 4);
            yield return new WaitForSeconds(1f);
            var avatar = PlayerAvatar.Local;
            Vehicle sedan = null;
            foreach (var v in Vehicle.All) if (v.Def.id == "vehicle.sedan") sedan = v;
            Vector3 parked = sedan.transform.position;

            avatar.Motor.Teleport(sedan.ExitPosition(0), Quaternion.identity);
            yield return new WaitForSeconds(0.3f);
            PlayerAvatar.Local.Interactor.Use(sedan);
            yield return WaitUntil(() => avatar.CurrentVehicle == sedan);
            Assert.AreEqual(sedan, avatar.CurrentVehicle);
            sedan.Health.TakeHit(300f, PlayerHealth.NoOne, Vector3.up, out _);

            yield return StartMatch();
            Assert.IsNull(avatar.CurrentVehicle, "nobody starts the match sitting in a car");
            Assert.Less(Vector3.Distance(avatar.transform.position, Safehouse), 8f);
            Assert.AreEqual(8, Vehicle.All.Count);
            Vehicle fresh = null;
            foreach (var v in Vehicle.All) if (v.Def.id == "vehicle.sedan") fresh = v;
            Assert.AreEqual(fresh.Def.durability, fresh.Health.Current, 0.01f, "repaired");
            Assert.Less(Vector3.Distance(fresh.transform.position, parked), 1.5f, "parked where it started");
        }

        [UnityTest]
        [Timeout(90000)]
        public IEnumerator A_robber_left_on_the_ground_is_busted_and_returns_at_the_safehouse()
        {
            yield return StartMatch();
            var match = MatchManager.Instance;
            var avatar = PlayerAvatar.Local;
            var health = avatar.Health;
            match.ServerSkipPhase();
            yield return new WaitForSeconds(0.2f);

            avatar.Motor.Teleport(new Vector3(0f, 0.1f, -22f), Quaternion.identity);
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(health.ApplyDamage(500f));
            yield return new WaitForSeconds(0.3f);
            Assert.Greater(health.DownedSecondsLeft, 18f, "a robber has twenty seconds to be revived");

            yield return WaitUntil(() => health.IsBusted, 25f);
            Assert.IsTrue(health.IsBusted, "nobody came: busted");
            Assert.IsFalse(health.IsDowned);
            Assert.IsFalse(health.CanAct);
            Assert.IsFalse(health.CanBeHit, "a busted player cannot be hurt");
            Assert.AreEqual(1, avatar.Match.TimesBusted);
            Assert.Greater(health.BustedSecondsLeft, 12f, "fifteen seconds out");
            Vector3 lying = avatar.transform.position;
            Hold(UnityEngine.InputSystem.Key.W);
            yield return new WaitForSeconds(1f);
            Hold();
            Assert.Less(Vector3.Distance(lying, avatar.transform.position), 0.3f, "cuffed players do not move");

            yield return WaitUntil(() => !health.IsBusted, 20f);
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(health.IsBusted);
            Assert.AreEqual(100f, health.Current);
            Assert.Less(Vector3.Distance(avatar.transform.position, Safehouse), 8f, "back at the Safehouse");
        }
    }
}

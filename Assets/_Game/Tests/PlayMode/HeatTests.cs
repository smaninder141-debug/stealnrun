using System.Collections;
using NUnit.Framework;
using StealAndRun.Heat;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using UnityEngine;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>
    /// The crime table through <see cref="HeatSystem"/> (GDD §4.3), host side: crimes need a witness, alarms do not.
    /// Alone in the match there is no cop to witness anything; the bot (`dev.bot = crimes`) checks the witnessed
    /// crimes from a client against the host's cop.
    /// </summary>
    public class HeatTests : SandboxTestBase
    {
        IEnumerator StartPlay()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && HeatSystem.Instance != null
                && PlayerAvatar.Local.Match.Team != Team.None);
            var match = MatchManager.Instance;
            PlayerAvatar.Local.Match.RequestReadyRpc(true);
            yield return null;
            match.RequestStartRpc();
            yield return WaitUntil(() => match.Phase == MatchPhase.Prep);
            yield return new WaitForSeconds(0.5f);
            match.ServerSkipPhase();
            yield return WaitUntil(() => match.Phase == MatchPhase.Play);
            Assert.AreEqual(Team.Robbers, PlayerAvatar.Local.Match.Team);
            yield return new WaitForSeconds(0.5f);
        }

        [UnityTest]
        public IEnumerator Unwitnessed_gunfire_gives_no_heat_and_an_alarm_needs_no_witness()
        {
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var heat = HeatSystem.Instance;
            var weapons = avatar.Weapons;

            weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);
            int accepted = weapons.ServerShotsAccepted;
            float deadline = Time.time + 3f;
            while (weapons.ServerShotsAccepted < accepted + 2 && Time.time < deadline)
            {
                weapons.TryFire(avatar.transform.position + avatar.transform.forward * 10f + Vector3.up * 40f, true);
                yield return null;
            }
            yield return new WaitForSeconds(0.3f);
            Assert.GreaterOrEqual(weapons.ServerShotsAccepted, accepted + 2, "the shots went off");
            Assert.AreEqual(0, avatar.Heat.Level, "no cop saw it: no heat");

            Assert.IsFalse(heat.ServerReportCrime(avatar, Crime.FiredGun, avatar.transform.position), "not witnessed");
            Assert.IsFalse(heat.ServerReportCrime(avatar, Crime.ShotAtPolice, avatar.transform.position, witness: avatar),
                "a robber is not their own witness");
            Assert.AreEqual(0, avatar.Heat.Level);

            Assert.IsTrue(heat.ServerReportCrime(avatar, Crime.RobberyAlarm, avatar.transform.position, 2), "an alarm reports itself");
            yield return null;
            Assert.AreEqual(3, avatar.Heat.Level, "tier 2 alarm: at least 3");
            Assert.IsTrue(avatar.Heat.Hunted);
        }

        [UnityTest]
        public IEnumerator A_hot_car_stays_hot_where_it_was_last_seen_and_getting_in_with_no_cop_around_gives_no_heat()
        {
            yield return WaitUntil(() => Vehicle.All.Count >= 4);
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var heat = HeatSystem.Instance;
            Vehicle car = null;
            foreach (var v in Vehicle.All) if (v.Def.id == "vehicle.sedan") car = v;
            Assert.IsFalse(car.Hot, "cars start cold");

            heat.ServerMakeHot(car);
            yield return null;
            Assert.IsTrue(car.Hot);
            Assert.IsFalse(car.HotInSight, "no cop sees it");
            Assert.Less(Vector3.Distance(car.HotLastSeen, car.transform.position), 0.5f, "last seen where it is");

            avatar.Motor.Teleport(car.ExitPosition(0), Quaternion.identity);
            yield return new WaitForSeconds(0.5f);
            avatar.Interactor.Use(car);
            yield return WaitUntil(() => avatar.CurrentVehicle == car);
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(0, avatar.Heat.Level, "no cop sees the hot car: still clean");
            Assert.IsFalse(avatar.Heat.Spotted);

            var match = MatchManager.Instance;
            match.ServerSkipPhase(); // results
            yield return null;
            match.ServerSkipPhase(); // lobby
            yield return WaitUntil(() => match.Phase == MatchPhase.Lobby);
            yield return null;
            foreach (var v in Vehicle.All) Assert.IsFalse(v.Hot, "a new match: no hot cars");
        }
    }
}

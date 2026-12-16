using System.Collections;
using NUnit.Framework;
using StealAndRun.Heat;
using StealAndRun.Loot;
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
        public IEnumerator Changing_clothes_at_the_Safehouse_clears_all_heat_in_3_seconds()
        {
            Wardrobe wardrobe = null;
            yield return WaitUntil(() => (wardrobe = Object.FindAnyObjectByType<Wardrobe>()) != null && wardrobe.IsSpawned);
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            avatar.Motor.Teleport(wardrobe.Front + Vector3.up * 0.1f, Quaternion.LookRotation(wardrobe.transform.position - wardrobe.Front));
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(wardrobe.CanInteract(avatar, 0f, out _), "clean: nothing to change");

            Assert.IsTrue(HeatSystem.Instance.ServerReportCrime(avatar, Crime.RobberyAlarm, avatar.transform.position, 2));
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(3, avatar.Heat.Level);
            Assert.IsFalse(avatar.Heat.Spotted);
            Assert.IsTrue(ReferenceEquals(wardrobe, avatar.Interactor.Current), "a hunted robber at the wardrobe is offered a change");
            string into = avatar.Match.Outfits.NameOf(avatar.Match.WardrobePick);
            Assert.AreNotEqual(avatar.Match.Outfit, avatar.Match.WardrobePick, "never into the outfit worn");
            Assert.AreEqual($"Hold E — change into the {into} (clears heat 3) · scroll for other clothes", wardrobe.Prompt(avatar));

            avatar.Interactor.Hold(wardrobe, true);
            yield return new WaitForSeconds(1.5f);
            Assert.Greater(wardrobe.Progress, 0.3f);
            StringAssert.StartsWith($"Changing into the {into}…", wardrobe.Prompt(avatar));
            Assert.AreEqual(3, avatar.Heat.Level, "not done after 1.5 s");
            yield return new WaitForSeconds(2f);
            avatar.Interactor.Hold(wardrobe, false);
            Assert.AreEqual(0, avatar.Heat.Level, "all heat gone after 3 s");
            Assert.AreEqual(into, avatar.Match.Outfits.NameOf(avatar.Match.Outfit), "out in the outfit the prompt named");
            Assert.AreEqual(0f, wardrobe.Progress);
            Assert.IsFalse(wardrobe.CanInteract(avatar, 0f, out _));

            Assert.IsTrue(HeatSystem.Instance.ServerReportCrime(avatar, Crime.RobberyAlarm, avatar.transform.position, 1));
            yield return null;
            avatar.Match.ServerSetTeam(Team.Cops);
            yield return null;
            Assert.IsFalse(wardrobe.CanInteract(avatar, 0f, out _), "cops have no use for it");
            Assert.IsFalse(HeatSystem.Instance.ServerChangeClothes(avatar));
            avatar.Match.ServerSetTeam(Team.Robbers);
        }

        [UnityTest]
        public IEnumerator A_cop_searches_a_stopped_trunk_by_holding_interact_for_3_seconds()
        {
            yield return WaitUntil(() => Vehicle.All.Count >= 4 && LootBag.All.Count >= 4);
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var worn = avatar.Match.Outfits.Get(avatar.Match.Outfit).Look;
            Assert.AreEqual(worn, avatar.Look, "a clean robber sees themself as the cops do: in their outfit");
            Vehicle car = null;
            foreach (var v in Vehicle.All) if (v.Def.id == "vehicle.sedan") car = v;
            var search = car.GetComponent<TrunkSearch>();
            LootBag bag = null;
            foreach (var b in LootBag.All) if (b.IsLoose && b.Source == null) bag = b;
            Assert.IsTrue(car.Trunk.ServerLoad(bag), "a bag in the sedan's trunk");

            Vector3 behind = car.Trunk.LoadPoint - car.transform.forward * 1.0f;
            avatar.Motor.Teleport(new Vector3(behind.x, car.transform.position.y + 0.1f, behind.z), car.transform.rotation);
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(search.CanInteract(avatar, 0f, out _), "robbers do not search trunks");

            avatar.Match.ServerSetTeam(Team.Cops);
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(Look.Plain(TeamColors.Cops), avatar.Look, "cops wear blue, head to foot");
            Assert.IsTrue(ReferenceEquals(search, avatar.Interactor.Current), "a cop at the back of a stopped car is offered the search");
            StringAssert.Contains("search the Sedan's trunk", search.Prompt(avatar));

            avatar.Interactor.Hold(search, true);
            yield return new WaitForSeconds(1.5f);
            Assert.Greater(search.Progress, 0.3f);
            Assert.AreEqual(-1, search.LastFound, "not done after 1.5 s");
            yield return new WaitForSeconds(2f);
            avatar.Interactor.Hold(search, false);
            Assert.AreEqual(1, search.LastFound, "found the bag after 3 s");
            Assert.AreEqual(0f, search.Progress);
            StringAssert.Contains("searched: 1 bag", search.Prompt(avatar));
            Assert.AreEqual(1, car.Trunk.Count, "searching takes nothing out");
            avatar.Match.ServerSetTeam(Team.Robbers);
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

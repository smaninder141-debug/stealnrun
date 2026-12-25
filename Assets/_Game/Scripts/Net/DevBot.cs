using System;
using System.Collections;
using System.Collections.Generic;
using StealAndRun.AI;
using StealAndRun.Heat;
using StealAndRun.Loot;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.UI;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Net
{
    /// <summary>
    /// Development only: a scripted player for testing networking without a second human. Started with
    /// "-bot [mode]" on the command line; every step is logged with a "[Bot]" prefix.
    ///   drive      enter the sedan, drive north, stop, wait, bail out moving (default)
    ///   fight      shoot the other player down with the pistol, hold Interact on them (revive a
    ///              team-mate, cuff a robber), then stand as a target
    ///   match      ask to be a cop, ready up, and in the first match tase and cuff the other player;
    ///              then ready up again for a second match
    ///   loot       as a robber: pick up, carry, throw and drop a bag; load and unload the sports car's
    ///              trunk, throw the bag into the sedan's trunk, get into the sedan with a bag in hand
    ///   store      as a robber: hold up the convenience store clerk with the pistol, take the bag,
    ///              and check that an emptied store gives nothing more
    ///   fence      as a robber: ready up, and once the host starts the match sell the cash bag at the
    ///              laundromat counter and the jewelry bag from the sports car parked in the pawn broker's bay
    ///   recover    as a cop: ready up, and once the host starts the match hold Interact on the loose cash
    ///              bag until it is recovered for the department
    ///   crimes     as a robber against the host's cop: fire out of sight (no heat), fire in sight (2), shoot
    ///              the cop (3), down him (4), then drive the sedan into him once he is back up (5)
    ///   hotcar     as a robber against the host's cop: get Spotted in the sedan (it turns hot), drive off and
    ///              cool down to heat 0, get out and back in out of sight (nothing), then park it in the cop's
    ///              sight and get back in (heat 1, Spotted)
    ///   search     as a cop against the host's robber (dev.host = robber): see it as a civilian while it is clean,
    ///              in robber colours once it takes a gun out, then search the trunk of the sedan it sits in
    ///   roe        as a cop against the host's clean robber (dev.host = target): a pistol hit, then a taser dart,
    ///              each cost the department $500 and lock my weapons for 5 s; once it has a gun out, no penalty
    ///   clothes    as a robber against the host's cop (dev.host = guard): clean, see myself in the outfit I was
    ///              dealt; get heat (orange), try the Safehouse wardrobe while the cop watches it (refused), then
    ///              once the cop has gone pick the outfit before the default and change into it (heat cleared in 3 s)
    ///   heat       as a robber: hold up the store until the alarm (heat 2), wait to be Spotted by the host's
    ///              cop and lost again, then try the laundromat with a bag (it refuses)
    ///   peds       as a cop against the host's clean robber (dev.host = civilian): count the pedestrians and their
    ///              pose updates, see the robber with no name tag until it takes a gun out, panic a pedestrian
    ///              with a drawn gun, shoot one (fined), drive at one (it steps aside), run one down at 80 km/h
    ///              (fined again), and see it come back elsewhere
    ///   traffic    as a cop (dev.host = traffic): count the traffic cars, their pose rate and smoothness; watch one
    ///              light cycle (nobody crosses on red); drive the cruiser up behind a car with the siren on (it pulls
    ///              over and stops), try to get into it (refused), then switch the siren off (it drives on)
    ///   witness    as a robber (dev.host = cop): a gun out 15 m from a walker (they stop and phone; 4 s later
    ///              this robber has heat 1 and the cops a witness call), then point it at a second one on the
    ///              phone (scared off), then get out of range of a third (call dropped)
    ///   theft      as a robber (dev.host = theft): hotwire the locked Muscle (alarm quiet) and back it up; hotwire
    ///              the Compact while the host's cop watches (alarm goes off: heat at once); then stop an AI car by
    ///              standing in its lane, carjack it, and drive off before the driver's call goes through
    ///   watchcar   as a cop (dev.host = carjack): the host carjacks an AI car; watch that car on this machine,
    ///              which owns neither the car nor the robber, as it changes hands (it must not jump anywhere)
    ///   outfits    as a cop against the host's robber (dev.host = dresser): the pedestrians in their outfits as
    ///              this machine draws them; the clean robber drawn exactly like a pedestrian in its outfit, orange
    ///              with heat; after it changes clothes out of my sight, in the new outfit; and a pedestrian the host
    ///              knocks down back in other clothes
    ///   bust       as a robber against the host's cop (dev.host = cuffer): pick an outfit at the wardrobe without
    ///              changing, fire beside the cop and get cuffed; how it looks on its own screen while cuffed, where
    ///              it is when it gets up, and the clothes it comes back in
    ///   police     as a robber against AI police (dev.host = police): stand still in the open while the host gives me
    ///              heat 1, 2 and 3 with an officer put near me, then drops a bag; every second log each officer's
    ///              poses a second, job, weapon and tracers as this client sees them; log being hit, stunned, cuffed,
    ///              busted and back the moment it happens, and stand at the same spot again after each bust
    ///   cruiser    as a robber in the sedan against an AI cruiser (dev.host = cruiser): put the sedan on the north lane
    ///              of the ring road east of the Station and wait; at heat 2 drive north at 38 km/h keeping to the lane
    ///              until spun or rammed off it, then hands off; log every second the cruiser as this client sees it
    ///              (siren, gap, poses) and this car (speed, heading, health, rams pushing it), and each hit at once
    ///   passenger  wait for a driver in the sedan, ride along and shoot the sports car from the seat
    ///   runover    drive the sedan into the other player
    ///   idle       just stand there
    /// </summary>
    public sealed class DevBot : MonoBehaviour
    {
        /// <summary>
        /// Editor only: the bot mode for a Multiplayer Play Mode virtual player, from the PlayerPrefs key
        /// "dev.bot" (virtual players share the main editor's PlayerPrefs). The main editor never runs it,
        /// so it stays the human host. Null when there is no bot to run here.
        /// </summary>
        public static string VirtualPlayerMode
        {
            get
            {
#if UNITY_EDITOR
                if (Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor) return null;
                string mode = PlayerPrefs.GetString("dev.bot", "");
                return mode.Length > 0 ? mode : null;
#else
                return null;
#endif
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        PlayerAvatar _me;

        IEnumerator Start()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-bot");
            string mode = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : VirtualPlayerMode ?? "drive";

            while (PlayerAvatar.Local == null) yield return null;
            _me = PlayerAvatar.Local;
            Log($"spawned, mode={mode}");
            yield return new WaitForSeconds(2f);

            switch (mode)
            {
                case "fight": yield return Fight(); break;
                case "match": yield return PlayMatch(); break;
                case "loot": yield return Loot(); break;
                case "store": yield return Store(); break;
                case "fence": yield return FenceRun(); break;
                case "recover": yield return Recover(); break;
                case "heat": yield return HeatRun(); break;
                case "crimes": yield return Crimes(); break;
                case "hotcar": yield return HotCar(); break;
                case "search": yield return Search(); break;
                case "roe": yield return RulesOfEngagement(); break;
                case "clothes": yield return ChangeClothes(); break;
                case "peds": yield return Pedestrians(); break;
                case "passenger": yield return Passenger(); break;
                case "runover": yield return RunOver(); break;
                case "traffic": yield return Traffic(); break;
                case "witness": yield return Witnesses(); break;
                case "theft": yield return Theft(); break;
                case "watchcar": yield return WatchCarjack(); break;
                case "outfits": yield return Outfits(); break;
                case "bust": yield return Bust(); break;
                case "police": yield return Police(); break;
                case "cruiser": yield return CruiserChase(); break;
                case "idle": break;
                default: yield return Drive(); break;
            }
            Log("done");
        }

        // ------------------------------------------------------------ scenarios

        IEnumerator Drive()
        {
            var control = _me.GetComponent<PlayerVehicleControl>();
            Vehicle car = null;
            yield return FindCar("vehicle.sedan", c => car = c);
            yield return Enter(car);
            if (_me.CurrentVehicle != car) yield break;

            control.DriveOverride = new Vector2(0f, 1f);
            yield return new WaitForSeconds(4f);
            Log($"driving: speed={car.Motor.SpeedKmh:0} km/h pos={car.transform.position}");

            control.DriveOverride = new Vector2(0f, -1f);
            float deadline = Time.time + 6f;
            while (car.Motor.ForwardSpeed > 0.5f && Time.time < deadline) yield return null;
            control.DriveOverride = Vector2.zero;
            Log($"stopped: pos={car.transform.position}");

            // Wait here so a passenger can be tested, then leave.
            yield return new WaitForSeconds(12f);
            control.DriveOverride = new Vector2(0f, 1f);
            yield return new WaitForSeconds(2f);
            var body = car.Motor.Body;
            Log($"bailing out at {car.Motor.SpeedKmh:0} km/h");
            car.RequestExitRpc(body.linearVelocity, body.angularVelocity);
            control.DriveOverride = null;
            deadline = Time.time + 3f;
            while (_me.CurrentVehicle != null && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(0.5f);
            Log($"on foot={_me.CurrentVehicle == null} pos={_me.transform.position}");
        }

        IEnumerator Fight()
        {
            PlayerAvatar other = null;
            yield return FindOther(o => other = o);

            // Stand six metres to the side of them and let the server learn the new position.
            _me.TeleportTo(other.transform.position + new Vector3(6f, 0.1f, 0f), Quaternion.Euler(0f, -90f, 0f));
            yield return new WaitForSeconds(2.5f);

            var weapons = _me.Weapons;
            weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);
            Log($"equipped={weapons.Equipped?.displayName} owns all={weapons.Owns(3)}; target health={other.Health.Current:0}");

            int fired = 0;
            float deadline = Time.time + 8f;
            while (!other.Health.IsDowned && Time.time < deadline)
            {
                Vector3 chest = other.transform.position + Vector3.up * 1.0f;
                if (weapons.TryFire(chest, true)) fired++;
                yield return null;
            }
            yield return new WaitForSeconds(0.5f);
            Log($"fired={fired} hits confirmed={weapons.HitsConfirmed} target downed={other.Health.IsDowned} health={other.Health.Current:0} ammo={weapons.Ammo}");

            // Hold Interact on them: a team-mate is revived, a robber is cuffed by a cop.
            _me.TeleportTo(other.transform.position + new Vector3(1.2f, 0.1f, 0f), Quaternion.identity);
            yield return new WaitForSeconds(2.5f);
            Log($"holding on them would: {other.Health.HoldFor(_me)} (me={_me.Match.Team}, them={other.Match.Team})");
            _me.Interactor.Hold(other.Health, true);
            deadline = Time.time + 8f;
            while (other.Health.IsDowned && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(0.3f);
            Log($"revived={other.Health.CanAct} busted={other.Health.IsBusted} target health={other.Health.Current:0}");

            // Now be the target: report what happens to this player for a while.
            _me.TeleportTo(other.transform.position + new Vector3(6f, 0.1f, 0f), Quaternion.identity);
            float last = _me.Health.Current;
            bool wasDowned = false;
            deadline = Time.time + 40f;
            while (Time.time < deadline)
            {
                if (Mathf.Abs(_me.Health.Current - last) >= 1f && !_me.Health.IsDowned && _me.Health.Current < last)
                    Log($"took damage: health={_me.Health.Current:0}");
                last = _me.Health.Current;
                if (_me.Health.IsDowned != wasDowned)
                {
                    wasDowned = _me.Health.IsDowned;
                    Log(wasDowned
                        ? $"I am downed, {_me.Health.DownedSecondsLeft:0} s left, crawling={_me.Motor.Downed}"
                        : $"I am up again: health={_me.Health.Current:0} pos={_me.transform.position}");
                }
                yield return null;
            }
        }

        IEnumerator Loot()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            mine.RequestTeamRpc(Team.Robbers);
            yield return new WaitForSeconds(1f);
            Log($"team={mine.Team} bags in the world={LootBag.All.Count}");

            LootBag bag = null;
            foreach (var b in LootBag.All) if (b.Category == LootCategory.Cash) bag = b;
            _me.TeleportTo(bag.transform.position + new Vector3(0f, 0.1f, -1.2f), Quaternion.identity);
            yield return new WaitForSeconds(2.5f);
            var carry = _me.Carry;
            Log($"candidate={ReferenceEquals(_me.Interactor.Current, bag)} carrying={carry.IsCarrying}");
            _me.Interactor.Use(bag);
            float deadline = Time.time + 3f;
            while (!carry.IsCarrying && Time.time < deadline) yield return null;
            Log($"picked up: carrying={carry.IsCarrying} carrier={bag.Carrier} value={bag.Value} category={bag.Category}");

            var weapons = _me.Weapons;
            weapons.Equip(3);
            yield return new WaitForSeconds(0.3f);
            Log($"rifle with a bag allowed={weapons.EquippedIndex == 3}");
            weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);
            Log($"pistol with a bag allowed={weapons.EquippedIndex == 0}");
            weapons.Equip(-1);

            // Walk a few metres so the host can watch the bag follow.
            Vector3 start = _me.transform.position;
            yield return new WaitForSeconds(3f);
            Log($"bag follows the carrier: distance={Vector3.Distance(bag.transform.position, _me.transform.position):0.0} m");

            Vector3 from = _me.transform.position;
            carry.LetGo(true);
            yield return new WaitForSeconds(2.5f);
            Log($"thrown: carrying={carry.IsCarrying} bag moved {Vector3.Distance(from, bag.transform.position):0.0} m, at {bag.transform.position}");

            _me.Interactor.Use(bag);
            yield return new WaitForSeconds(2f);
            Log($"picked up again from far away: carrying={carry.IsCarrying}");
            _me.TeleportTo(bag.transform.position + new Vector3(0f, 0.1f, -1.0f), Quaternion.identity);
            yield return new WaitForSeconds(2.5f);
            _me.Interactor.Use(bag);
            yield return new WaitForSeconds(1f);
            carry.LetGo(false);
            yield return new WaitForSeconds(1.5f);
            Log($"dropped: carrying={carry.IsCarrying}, bag {Vector3.Distance(_me.transform.position, bag.transform.position):0.0} m from me");

            // ---- trunks (M5.2): load at the back, unload, throw in, get in with a bag
            Vehicle sports = null, sedan = null;
            yield return FindCar("vehicle.sports", c => sports = c);
            yield return FindCar("vehicle.sedan", c => sedan = c);
            _me.Interactor.Use(bag);
            yield return new WaitForSeconds(1f);
            yield return StandBehind(sports, 0.6f);
            Log($"at the sports car's back: trunk offered={ReferenceEquals(_me.Interactor.Current, sports.Trunk)} capacity={sports.Trunk.Capacity}");
            _me.Interactor.Use(sports.Trunk);
            yield return new WaitForSeconds(1f);
            Log($"loaded: carrying={carry.IsCarrying} stowed in sports={bag.StowedIn == sports.NetworkObjectId} trunk={sports.Trunk.Count}/{sports.Trunk.Capacity} visible={bag.GetComponentInChildren<Renderer>().enabled}");
            _me.Interactor.Use(sports.Trunk);
            yield return new WaitForSeconds(1f);
            Log($"unloaded: carrying={carry.IsCarrying} same bag={carry.Bag == bag} trunk={sports.Trunk.Count}");

            yield return StandBehind(sedan, 2f);
            carry.Throw(sedan.transform.forward - Vector3.up * 0.3f);
            yield return new WaitForSeconds(2f);
            Log($"thrown at the sedan's back: in its trunk={bag.StowedIn == sedan.NetworkObjectId} trunk={sedan.Trunk.Count}/{sedan.Trunk.Capacity}");

            _me.Interactor.Use(sedan.Trunk);
            yield return new WaitForSeconds(1f);
            Log($"taken out of the sedan: carrying={carry.IsCarrying}");
            yield return Enter(sedan);
            Log($"got in with the bag: seat={_me.SeatIndex} carrying={carry.IsCarrying} in sedan trunk={bag.StowedIn == sedan.NetworkObjectId}");
            yield return new WaitForSeconds(15f);
        }

        IEnumerator Store()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            mine.RequestTeamRpc(Team.Robbers);
            float wait = Time.time + 10f;
            while (RobberyTarget.All.Count == 0 && Time.time < wait) yield return null;
            yield return new WaitForSeconds(1f);
            var store = RobberyTarget.Find<ConvenienceStore>();
            Log($"team={mine.Team} store found={store != null} state={store?.State} alarm={store?.AlarmOn}");
            if (store == null) yield break;

            // Inside the door in the right-hand aisle (the middle shelf blocks the middle line), facing the clerk.
            var spot = store.transform.TransformPoint(new Vector3(1.5f, 0.1f, -1.5f));
            var look = store.ClerkChest - spot; look.y = 0f;
            _me.TeleportTo(spot, Quaternion.LookRotation(look));
            yield return new WaitForSeconds(2f);
            var weapons = _me.Weapons;
            weapons.Equip(-1);
            yield return new WaitForSeconds(0.3f);
            Log($"no gun out: can hold up={store.CanInteract(_me, 0f, out float d)} distance={d:0.0} m");
            weapons.Equip(0);
            yield return new WaitForSeconds(0.5f);
            Log($"pistol out, facing the clerk: can hold up={store.CanInteract(_me, 0f, out _)}");

            int bagsBefore = LootBag.All.Count;
            float start = Time.time, alarmAfter = -1f, emptiedAfter = -1f;
            bool sawHeldUp = false;
            _me.Interactor.Hold(store, true);
            float deadline = Time.time + 20f;
            while ((emptiedAfter < 0f || alarmAfter < 0f) && Time.time < deadline)
            {
                sawHeldUp |= store.HeldUp;
                if (alarmAfter < 0f && store.AlarmOn) alarmAfter = Time.time - start;
                if (emptiedAfter < 0f && store.State == TargetState.Emptied) emptiedAfter = Time.time - start;
                yield return null;
            }
            _me.Interactor.Hold(store, false);
            Log($"held up: clerk hands up={sawHeldUp} register emptied after {emptiedAfter:0.0} s, alarm after {alarmAfter:0.0} s, state={store.State}");

            yield return new WaitForSeconds(1f);
            LootBag bag = null;
            foreach (var b in LootBag.All)
                if (Vector3.Distance(b.transform.position, store.BagPoint) < 2f) bag = b;
            Log($"bags in the world {bagsBefore} -> {LootBag.All.Count}; store bag={(bag != null ? $"{bag.Category} ${bag.Value}" : "none")}");
            if (bag == null) yield break;
            _me.TeleportTo(store.transform.TransformPoint(new Vector3(0f, 0.1f, 0.5f)), Quaternion.LookRotation(look));
            yield return new WaitForSeconds(1.5f);
            _me.Interactor.Use(bag);
            deadline = Time.time + 3f;
            while (!_me.Carry.IsCarrying && Time.time < deadline) yield return null;
            Log($"picked up the store's bag: carrying={_me.Carry.IsCarrying} value={bag.Value}");

            // An emptied store gives nothing more until it re-arms.
            _me.Carry.LetGo(false);
            yield return new WaitForSeconds(0.5f);
            int count = LootBag.All.Count;
            _me.Interactor.Hold(store, true);
            yield return new WaitForSeconds(2f);
            _me.Interactor.Hold(store, false);
            Log($"held up again while emptied: can={store.CanInteract(_me, 0f, out _)} held up={store.HeldUp} new bags={LootBag.All.Count - count} alarm still on={store.AlarmOn}");
            weapons.Equip(-1);
        }

        IEnumerator FenceRun()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Robbers);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: team={mine.Team} ready={mine.Ready}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            Log($"play: team={mine.Team} target=${match.TakeTarget:N0} take=${match.CrewTake:N0} fences={Fence.All.Count}");

            Fence laundromat = null, pawn = null;
            foreach (var f in Fence.All)
            {
                if (f.DisplayName == "Laundromat") laundromat = f;
                if (f.DisplayName == "Pawn broker") pawn = f;
            }
            LootBag cash = null, jewelry = null;
            foreach (var b in LootBag.All)
            {
                if (b.Category == LootCategory.Cash && b.Source == null) cash = b;
                if (b.Category == LootCategory.Jewelry) jewelry = b;
            }

            // 1. A bag in hand, sold at the counter.
            yield return GrabBag(cash);
            _me.TeleportTo(laundromat.CounterPosition + Vector3.up * 0.1f, Quaternion.LookRotation(laundromat.transform.forward));
            yield return new WaitForSeconds(2.5f);
            Log($"at the laundromat: offered={ReferenceEquals(_me.Interactor.Current, laundromat)} prompt=\"{laundromat.Prompt(_me)}\"");
            float start = Time.time;
            _me.Interactor.Hold(laundromat, true);
            float deadline = Time.time + 6f;
            while (_me.Carry.IsCarrying && Time.time < deadline) yield return null;
            _me.Interactor.Hold(laundromat, false);
            yield return new WaitForSeconds(0.5f);
            Log($"sold in {Time.time - start - 0.5f:0.0} s: carrying={_me.Carry.IsCarrying} wallet=${mine.Wallet:N0} take=${match.CrewTake:N0} laundromat demand={laundromat.Demand:P0}");

            // 2. A bag in the trunk of a car parked in the pawn broker's bay.
            Vehicle sports = null;
            foreach (var v in Vehicle.All) if (v.Def.id == "vehicle.sports") sports = v;
            yield return GrabBag(jewelry);
            yield return Enter(sports);
            Log($"in the sports car with the bag: trunk={sports.Trunk.Count}");
            if (!sports.IsOwner) yield break;
            var body = sports.GetComponent<Rigidbody>();
            var pos = pawn.BayPosition + Vector3.up * 0.4f;
            sports.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(pos, pawn.BayRotation, sports.transform.localScale);
            body.position = pos;
            body.rotation = pawn.BayRotation;
            body.linearVelocity = Vector3.zero;
            yield return new WaitForSeconds(2f);
            sports.RequestExitRpc(Vector3.zero, Vector3.zero);
            deadline = Time.time + 3f;
            while (_me.CurrentVehicle != null && Time.time < deadline) yield return null;
            _me.TeleportTo(pawn.CounterPosition + Vector3.up * 0.1f, Quaternion.LookRotation(pawn.transform.forward));
            yield return new WaitForSeconds(2.5f);
            Log($"parked in the pawn broker's bay={pawn.InBay(sports.transform.position)}; offered={ReferenceEquals(_me.Interactor.Current, pawn)} prompt=\"{pawn.Prompt(_me)}\"");
            int before = mine.Wallet;
            _me.Interactor.Hold(pawn, true);
            deadline = Time.time + 6f;
            while (!sports.Trunk.IsEmpty && Time.time < deadline) yield return null;
            _me.Interactor.Hold(pawn, false);
            yield return new WaitForSeconds(0.5f);
            Log($"sold from the trunk: trunk={sports.Trunk.Count} paid=${mine.Wallet - before:N0} wallet=${mine.Wallet:N0} take=${match.CrewTake:N0} / ${match.TakeTarget:N0}");
        }

        IEnumerator Recover()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Cops);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish} ready={mine.Ready}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            Log($"play: team={mine.Team} budget=${match.DepartmentBudget:N0}");

            LootBag cash = null;
            foreach (var b in LootBag.All) if (b.Category == LootCategory.Cash && b.Source == null) cash = b;
            var recovery = cash.GetComponent<BagRecovery>();
            _me.TeleportTo(cash.transform.position + new Vector3(0f, -0.2f, -1.1f), Quaternion.identity);
            yield return new WaitForSeconds(2.5f);
            Log($"at the cash bag: offered={ReferenceEquals(_me.Interactor.Current, recovery)} prompt=\"{recovery.Prompt(_me)}\"");
            Log(Hud());
            float start = Time.time;
            _me.Interactor.Hold(recovery, true);
            float deadline = Time.time + 5f;
            while (cash != null && Time.time < deadline) yield return null;
            _me.Interactor.Hold(recovery, false);
            yield return new WaitForSeconds(0.5f);
            Log($"recovered in {Time.time - start - 0.5f:0.0} s: bag gone={cash == null} budget=${match.DepartmentBudget:N0} my recovered={mine.Recovered}");
            Log(Hud());
        }

        IEnumerator Crimes()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Robbers);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish} ready={mine.Ready}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            PlayerAvatar cop = null;
            yield return FindOther(o => cop = o);
            var heat = _me.Heat;
            var weapons = _me.Weapons;
            Log($"play: me={mine.Team} heat={heat.Level}, the other player is {cop.Match.Team}");

            // 1. Shots nobody sees: far from the cop.
            var away = cop.transform.position + (new Vector3(-90f, 0f, -50f) - cop.transform.position).normalized * 100f;
            _me.TeleportTo(new Vector3(away.x, 0.1f, away.z), Quaternion.identity);
            yield return new WaitForSeconds(2.5f);
            weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);
            yield return FireIntoTheSky(3);
            Log($"fired 3 shots {Vector3.Distance(_me.transform.position, cop.transform.position):0} m from the cop: heat={heat.Level} spotted={heat.Spotted}");

            // 2. Shots the cop sees.
            _me.TeleportTo(cop.transform.position + new Vector3(6f, 0.1f, 0f), Quaternion.Euler(0f, -90f, 0f));
            yield return new WaitForSeconds(2.5f);
            yield return FireIntoTheSky(1);
            Log($"fired 1 shot 6 m from the cop: heat={heat.Level} spotted={heat.Spotted}");

            // 3. Shoot the cop once, then down him.
            int before = weapons.HitsConfirmed;
            float deadline = Time.time + 4f;
            while (weapons.HitsConfirmed == before && Time.time < deadline)
            {
                weapons.TryFire(cop.transform.position + Vector3.up * 1.0f, true);
                yield return null;
            }
            yield return new WaitForSeconds(0.5f);
            Log($"hit the cop: hits={weapons.HitsConfirmed - before} cop health={cop.Health.Current:0} heat={heat.Level}");
            deadline = Time.time + 8f;
            while (!cop.Health.IsDowned && Time.time < deadline)
            {
                weapons.TryFire(cop.transform.position + Vector3.up * 1.0f, true);
                yield return null;
            }
            yield return new WaitForSeconds(0.5f);
            Log($"cop downed={cop.Health.IsDowned}: heat={heat.Level}");
            weapons.Equip(-1);

            // 4. Run him over once he is back up.
            Vehicle car = null;
            yield return FindCar("vehicle.sedan", c => car = c);
            yield return Enter(car);
            Log($"in the sedan: driver={_me.SeatIndex == 0}; waiting for the cop to stand in front of it");
            deadline = Time.time + 60f;
            while (Time.time < deadline)
            {
                var ahead = car.transform.InverseTransformPoint(cop.transform.position);
                if (cop.Health.CanAct && ahead.z > 4f && ahead.z < 20f && Mathf.Abs(ahead.x) < 1.5f) break;
                yield return null;
            }
            var control = _me.GetComponent<PlayerVehicleControl>();
            int heatBefore = heat.Level;
            float health = cop.Health.Current;
            control.DriveOverride = new Vector2(0f, 1f);
            deadline = Time.time + 8f;
            while (Time.time < deadline && !cop.Health.IsDowned && !cop.Health.IsStunned && cop.Health.Current >= health) yield return null;
            float speed = car.Motor.SpeedKmh;
            control.DriveOverride = new Vector2(0f, -1f);
            yield return new WaitForSeconds(1f);
            control.DriveOverride = Vector2.zero;
            Log($"ran into the cop at {speed:0} km/h: cop health={cop.Health.Current:0} downed={cop.Health.IsDowned} stunned={cop.Health.IsStunned}; heat {heatBefore} -> {heat.Level}");
            Log(Hud());
        }

        IEnumerator HotCar()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Robbers);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            PlayerAvatar cop = null;
            yield return FindOther(o => cop = o);
            var heat = _me.Heat;
            var weapons = _me.Weapons;
            Vehicle car = null;
            yield return FindCar("vehicle.sedan", c => car = c);
            yield return Enter(car);
            if (!car.IsOwner) yield break;

            // 1. Park 10 m from the cop, get out, fire a shot it sees, get back in: Spotted in the car.
            var near = cop.transform.position + new Vector3(10f, 0.4f, 0f);
            var faceAway = Quaternion.Euler(0f, 0f, 0f);
            yield return MoveCar(car, near, faceAway);
            yield return GetOut(car);
            weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);
            yield return FireIntoTheSky(1);
            weapons.Equip(-1);
            Log($"fired in the cop's sight: heat={heat.Level} spotted={heat.Spotted}; car hot={car.Hot}");
            yield return Enter(car);
            yield return new WaitForSeconds(1f);
            Log($"back in the sedan, Spotted={heat.Spotted}: car hot={car.Hot} in sight={car.HotInSight}");

            // 2. Drive off out of sight and cool down to 0.
            var far = cop.transform.position + (new Vector3(-90f, 0f, -50f) - cop.transform.position).normalized * 110f;
            far.y = near.y;
            yield return MoveCar(car, far, faceAway);
            float deadline = Time.time + 70f;
            while (heat.Level > 0 && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(0.5f);
            Log($"cooled: heat={heat.Level}; car hot={car.Hot} in sight={car.HotInSight}, last seen {Vector3.Distance(car.HotLastSeen, near):0.0} m from where it was parked by the cop, {Vector3.Distance(car.transform.position, cop.transform.position):0} m from the cop");

            // 3. Out of the cops' sight, getting back in gives nothing.
            yield return GetOut(car);
            yield return Enter(car);
            yield return new WaitForSeconds(0.5f);
            Log($"out of sight, got back in: heat={heat.Level} spotted={heat.Spotted}");

            // 4. In the cop's sight, clean, getting back in spots you.
            yield return MoveCar(car, near, faceAway);
            yield return GetOut(car);
            yield return new WaitForSeconds(1f);
            Log($"parked by the cop and got out: heat={heat.Level} car in sight={car.HotInSight}");
            yield return Enter(car);
            yield return new WaitForSeconds(0.5f);
            Log($"got back into the hot car in the cop's sight: heat={heat.Level} spotted={heat.Spotted}");
            yield return null;
            Log(Hud());
        }

        IEnumerator Search()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Cops);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            PlayerAvatar robber = null;
            yield return FindOther(o => robber = o);
            Log($"play: me={mine.Team}, the other player is {robber.Match.Team}");

            // 1. Stand 8 m from the clean robber: it looks like a civilian here.
            _me.TeleportTo(robber.transform.position + new Vector3(8f, 0.1f, 0f), Quaternion.Euler(0f, -90f, 0f));
            yield return new WaitForSeconds(2.5f);
            Log($"8 m from the robber: heat={robber.Heat.Level}, in its outfit like a pedestrian={WearsOwnOutfit(robber)}");

            // 2. It takes a gun out in front of me: spotted, in robber colours.
            float deadline = Time.time + 15f;
            while (robber.Heat.Level == 0 && Time.time < deadline) yield return null;
            yield return null;
            Log($"it took a gun out: heat={robber.Heat.Level} spotted={robber.Heat.Spotted}, in robber colours={robber.Look == Look.Plain(TeamColors.Robbers)}");

            // 3. It gets into the sedan with a bag in the trunk: search it.
            Vehicle car = null;
            yield return FindCar("vehicle.sedan", c => car = c);
            deadline = Time.time + 30f;
            while (robber.CurrentVehicle != car && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(1f);
            Vector3 behind = car.Trunk.LoadPoint - car.transform.forward * 1.0f;
            _me.TeleportTo(new Vector3(behind.x, car.transform.position.y + 0.1f, behind.z), car.transform.rotation);
            yield return new WaitForSeconds(2.5f);
            var search = car.GetComponent<TrunkSearch>();
            Log($"at the sedan's trunk (robber inside={robber.CurrentVehicle == car}, car {car.Motor.GroundSpeedKmh:0} km/h): offered={ReferenceEquals(_me.Interactor.Current, search)} prompt=\"{search.Prompt(_me)}\"");
            int heatBefore = robber.Heat.Level;
            float start = Time.time;
            _me.Interactor.Hold(search, true);
            deadline = Time.time + 8f;
            while (search.LastFound < 0 && Time.time < deadline) yield return null;
            _me.Interactor.Hold(search, false);
            yield return new WaitForSeconds(0.5f);
            Log($"searched in {Time.time - start - 0.5f:0.0} s: found {search.LastFound} bag(s); robber heat {heatBefore} -> {robber.Heat.Level}, spotted={robber.Heat.Spotted}; prompt now \"{search.Prompt(_me)}\"");
        }

        IEnumerator RulesOfEngagement()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Cops);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            PlayerAvatar robber = null;
            yield return FindOther(o => robber = o);
            Log($"play: me={mine.Team}, the other player is {robber.Match.Team}, budget {MoneyMath.Dollars(match.DepartmentBudget)}");

            var weapons = _me.Weapons;
            var hud = FindAnyObjectByType<GameHud>();
            _me.TeleportTo(robber.transform.position + new Vector3(8f, 0.1f, 0f), Quaternion.Euler(0f, -90f, 0f));
            yield return new WaitForSeconds(2f);

            // 1. Shoot the clean robber with the pistol.
            int budget = match.DepartmentBudget;
            yield return ShootAt(robber, 0);
            float lockedAt = Time.time;
            yield return new WaitForSeconds(0.5f);
            weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);
            bool fired = weapons.TryFire(robber.transform.position + Vector3.up, true);
            Log($"pistol hit on a clean robber (heat {robber.Heat.Level}, health {robber.Health.Current:0}): budget {MoneyMath.Dollars(budget)} -> {MoneyMath.Dollars(match.DepartmentBudget)}, "
                + $"locked={weapons.IsLocked} ({weapons.LockedSecondsLeft:0.0} s left), in hand={weapons.EquippedIndex}, could fire={fired}, HUD \"{hud.HeatText}\" / \"{hud.MoneyText}\"");
            while (weapons.IsLocked) yield return null;
            Log($"unlocked after {Time.time - lockedAt:0.0} s");

            // 2. The taser does no damage, but it is still a shot at a clean robber.
            budget = match.DepartmentBudget;
            yield return ShootAt(robber, 4);
            lockedAt = Time.time;
            yield return new WaitForSeconds(0.5f);
            Log($"taser dart on a clean robber (stunned={robber.Health.IsStunned}, heat {robber.Heat.Level}): budget {MoneyMath.Dollars(budget)} -> {MoneyMath.Dollars(match.DepartmentBudget)}, locked={weapons.IsLocked}");
            while (weapons.IsLocked) yield return null;
            Log($"unlocked after {Time.time - lockedAt:0.0} s");

            // 3. Now it has a gun out and heat: shooting it is fair.
            float deadline = Time.time + 12f;
            while (robber.Heat.Level == 0 && Time.time < deadline) yield return null;
            budget = match.DepartmentBudget;
            yield return ShootAt(robber, 0);
            yield return new WaitForSeconds(0.5f);
            weapons.Equip(-1);
            Log($"pistol hit on the robber at heat {robber.Heat.Level} (health {robber.Health.Current:0}): budget {MoneyMath.Dollars(budget)} -> {MoneyMath.Dollars(match.DepartmentBudget)}, locked={weapons.IsLocked}");
        }

        IEnumerator ChangeClothes()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Robbers);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            PlayerAvatar cop = null;
            yield return FindOther(o => cop = o);
            var heat = _me.Heat;
            var wardrobe = FindAnyObjectByType<StealAndRun.Heat.Wardrobe>();
            var pool = mine.Outfits;
            Log($"play: me={mine.Team}, the other player is {cop.Match.Team}; wardrobe found={wardrobe != null}");
            Log($"dealt the {pool.NameOf(mine.Outfit)}: clean (heat {heat.Level}), drawn in it on my own screen={WearsOwnOutfit(_me)}");

            // 1. Get some heat in front of the cop.
            _me.TeleportTo(cop.transform.position + new Vector3(6f, 0.1f, 0f), Quaternion.Euler(0f, -90f, 0f));
            yield return new WaitForSeconds(2.5f);
            _me.Weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);
            yield return FireIntoTheSky(1);
            _me.Weapons.Equip(-1);
            Log($"fired in front of the cop: heat={heat.Level} spotted={heat.Spotted}, in robber colours on my own screen={_me.Look == Look.Plain(TeamColors.Robbers)}");

            // 2. To the wardrobe, where the cop is waiting: no change while Spotted.
            yield return new WaitForSeconds(1.5f);
            var faceIt = Quaternion.LookRotation(wardrobe.transform.position - wardrobe.Front);
            _me.TeleportTo(wardrobe.Front + Vector3.up * 0.1f, faceIt);
            yield return new WaitForSeconds(1.5f);
            int before = heat.Level;
            Log($"at the wardrobe with the cop {Vector3.Distance(_me.transform.position, cop.transform.position):0} m away: spotted={heat.Spotted} offered={ReferenceEquals(_me.Interactor.Current, wardrobe)}");
            _me.Interactor.Hold(wardrobe, true);
            yield return new WaitForSeconds(1.5f);
            Log($"held E anyway: changing={wardrobe.User == _me.OwnerClientId} heat {before} -> {heat.Level}");
            _me.Interactor.Hold(wardrobe, false);

            // 3. The cop leaves: change clothes.
            float deadline = Time.time + 20f;
            while ((heat.Spotted || !ReferenceEquals(_me.Interactor.Current, wardrobe)) && Time.time < deadline) yield return null;
            before = heat.Level;
            int worn = mine.Outfit, offered = mine.WardrobePick;
            Log($"the cop is gone: spotted={heat.Spotted} heat={heat.Level}, prompt \"{wardrobe.Prompt(_me)}\"");
            // What the wheel does here (PlayerInteractor routes next / previous to the wardrobe): one step back.
            wardrobe.Step(_me, -1);
            int picked = mine.WardrobePick;
            Log($"wearing the {pool.NameOf(worn)}, offered the {pool.NameOf(offered)}; picked the previous one: the {pool.NameOf(picked)}, prompt \"{wardrobe.Prompt(_me)}\"");
            yield return new WaitForSeconds(0.5f);
            float start = Time.time;
            _me.Interactor.Hold(wardrobe, true);
            yield return new WaitForSeconds(1.5f);
            string halfway = wardrobe.Prompt(_me);
            deadline = Time.time + 6f;
            while (heat.Level > 0 && Time.time < deadline) yield return null;
            _me.Interactor.Hold(wardrobe, false);
            Log($"changed clothes: heat {before} -> {heat.Level} after {Time.time - start:0.0} s (halfway: \"{halfway}\"), spotted={heat.Spotted}, looks clean to cops={TeamMath.LooksClean(Team.Cops, mine.Team, heat.Level)}");
            yield return new WaitForSeconds(0.5f);
            Log($"now in the {pool.NameOf(mine.Outfit)} (picked the {pool.NameOf(picked)}, went in wearing the {pool.NameOf(worn)}): drawn in it on my own screen={WearsOwnOutfit(_me)}");
        }

        IEnumerator Bust()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Robbers);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            PlayerAvatar cop = null;
            yield return FindOther(o => cop = o);
            var heat = _me.Heat;
            var health = _me.Health;
            var pool = mine.Outfits;
            int worn = mine.Outfit;
            Log($"play: me={mine.Team}, the other player is {cop.Match.Team}; dealt the {pool.NameOf(worn)}, drawn in it on my own screen={WearsOwnOutfit(_me)}");

            // A pick at the wardrobe that is never used: it must not carry over to the clothes it comes back in.
            mine.StepWardrobePick(1);
            Log($"picked the {pool.NameOf(mine.WardrobePick)} at the wardrobe (the default was the {pool.NameOf(OutfitMath.ChangeInto(worn, -1, pool.Count))}), and did not change");

            // Heat in front of the cop, then wait to be downed and cuffed.
            _me.TeleportTo(cop.transform.position + new Vector3(6f, 0.1f, 0f), Quaternion.Euler(0f, -90f, 0f));
            yield return new WaitForSeconds(2.5f);
            _me.Weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);
            yield return FireIntoTheSky(1);
            _me.Weapons.Equip(-1);
            Log($"fired beside the cop: heat={heat.Level} spotted={heat.Spotted}");
            float deadline = Time.time + 40f;
            while (!health.IsBusted && Time.time < deadline) yield return null;
            yield return null;
            Vector3 lying = _me.transform.position;
            Log($"busted={health.IsBusted}, back in {health.BustedSecondsLeft:0.0} s: heat {heat.Level}, in robber colours on my own screen={_me.Look == Look.Plain(TeamColors.Robbers)}; "
                + $"dealt the {pool.NameOf(mine.Outfit)} for when I am back (I was caught in the {pool.NameOf(worn)})");

            int framesInOutfit = 0, frames = 0;
            deadline = Time.time + 40f;
            while (health.IsBusted && Time.time < deadline)
            {
                frames++;
                if (_me.Look != Look.Plain(TeamColors.Robbers)) framesInOutfit++;
                yield return null;
            }
            match.SpawnFor(mine, out Vector3 home, out _);
            Log($"up again (busted={health.IsBusted}) {Vector3.Distance(_me.transform.position, home):0.00} m from my spawn point at the Safehouse, "
                + $"{Vector3.Distance(_me.transform.position, lying):0} m from where I lay; drawn in an outfit on my own screen in {framesInOutfit} of {frames} frames cuffed");
            yield return null;
            yield return null;
            Log($"now in the {pool.NameOf(mine.Outfit)}, drawn in it on my own screen={WearsOwnOutfit(_me)}, heat {heat.Level}; the wardrobe would offer the {pool.NameOf(mine.WardrobePick)} "
                + $"(the next after it={mine.WardrobePick == OutfitMath.ChangeInto(mine.Outfit, -1, pool.Count)})");
        }

        /// <summary>
        /// Where the robber stands for the police check: in the open in the middle of the block, far outside the
        /// Safehouse's no-force zone (GDD §8.3), with room all round for an officer to come and look.
        /// </summary>
        internal static readonly Vector3 PoliceSpot = new Vector3(0f, 0.1f, -22f);

        /// <summary>
        /// As a robber (with dev.host = police): AI police on foot as this client sees them (M8.1). Stand still at
        /// <see cref="PoliceSpot"/> while the host gives this robber heat 1, 2 and 3 in turn with an officer put near it,
        /// and then drops a bag for one to recover. Every second: each officer's poses received, job, weapon and tracers
        /// drawn here, this robber's state and the loose bags here. Being hit, stunned, cuffed, busted and back, and an
        /// officer changing job or weapon, the moment it happens. Back from a bust, stand at the spot again. Ends with Play.
        /// </summary>
        IEnumerator Police()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Robbers);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            var health = _me.Health;
            var heat = _me.Heat;
            var facing = Quaternion.Euler(0f, 90f, 0f);
            var officers = SortedOfficers();
            int blue = 0;
            foreach (var o in officers) if (o.Look == Look.Plain(TeamColors.Cops)) blue++;
            var spawns = SpawnPoints.Instance;
            bool inBase = spawns != null && spawns.NearBase(Team.Robbers, PoliceSpot, match.Balance.police.baseNoForceRadius);
            Log($"play: me={mine.Team}; {officers.Count} AI officers here, {blue} drawn in police blue; standing still at {PoliceSpot} from now on "
                + $"(in the Safehouse's no-force zone={inBase})");
            _me.TeleportTo(PoliceSpot, facing);

            // Per officer: what it had at the last look (poses and tracers at the last sample, job and weapon now), and at the first.
            var seen = new Dictionary<PoliceUnit, (int poses, int shots, PoliceState state, PoliceWeapon weapon)>();
            var first = new Dictionary<PoliceUnit, (int poses, int shots, float at)>();
            bool wasStunned = false, wasDowned = false, wasCuffed = false, wasBusted = false;
            float lastHealth = health.Current, lowest = health.Current, lastCuff = 0f, lastStunLeft = 0f, moneyAt = -1f;
            float start = Time.time, sampledAt = start, nextSample = start + 1f, deadline = start + 420f;
            int hits = 0, stuns = 0, cuffs = 0, busts = 0, bags = LooseBags();
            while (match.Phase == MatchPhase.Play && Time.time < deadline)
            {
                yield return null;

                // 1. An officer changes job or weapon here.
                foreach (var o in PoliceUnit.All)
                {
                    if (o == null) continue;
                    if (!seen.TryGetValue(o, out var s))
                    {
                        seen[o] = (o.PosesReceived, o.ShotsSeen, o.State, o.Weapon);
                        first[o] = (o.PosesReceived, o.ShotsSeen, Time.time);
                        continue;
                    }
                    if (o.State == s.state && o.Weapon == s.weapon) continue;
                    Log($"{o.OfficerName}: {s.state}/{s.weapon} -> {o.State}/{o.Weapon}, {Flat(o.transform.position, _me.transform.position):0.0} m from me");
                    seen[o] = (s.poses, s.shots, o.State, o.Weapon);
                }

                // 2. What happens to me, the moment it happens.
                if (!health.IsBusted && health.Current < lastHealth - 0.5f)
                {
                    hits++;
                    lowest = Mathf.Min(lowest, health.Current);
                    Log($"hit: health {lastHealth:0} -> {health.Current:0}{(health.IsDowned ? ", down" : "")}; {NearestOfficer()}");
                }
                lastHealth = health.Current;

                bool stunned = health.IsStunned;
                if (stunned != wasStunned)
                {
                    wasStunned = stunned;
                    if (stunned) stuns++;
                    Log(stunned ? $"stunned: {health.StunSecondsLeft:0.0} s left; {NearestOfficer()}" : "no longer stunned" + (health.IsBusted ? " (busted)" : ""));
                }
                else if (stunned && health.StunSecondsLeft > lastStunLeft + 0.5f)
                    Log($"knocked over again: {health.StunSecondsLeft:0.0} s of stun left; {NearestOfficer()}");
                lastStunLeft = health.StunSecondsLeft;

                if (health.IsDowned != wasDowned)
                {
                    wasDowned = health.IsDowned;
                    Log(wasDowned ? $"downed: {health.DownedSecondsLeft:0} s on the clock; {NearestOfficer()}"
                        : health.IsBusted ? "no longer down (busted)" : "up again");
                }

                bool cuffed = health.BeingCuffed;
                if (cuffed != wasCuffed)
                {
                    wasCuffed = cuffed;
                    if (cuffed) cuffs++;
                    Log(cuffed ? $"being cuffed ({health.HoldProgress * 100f:0}%): {NearestOfficer()}"
                        : health.IsBusted ? $"cuffs on (last seen at {lastCuff * 100f:0}%)" : $"the cuffing stopped at {lastCuff * 100f:0}%");
                }
                if (cuffed) lastCuff = health.HoldProgress;

                if (health.IsBusted != wasBusted)
                {
                    wasBusted = health.IsBusted;
                    if (wasBusted)
                    {
                        busts++;
                        moneyAt = Time.time + 0.5f; // the rest of the bust arrives with it or just after
                        Log($"busted: back in {health.BustedSecondsLeft:0.0} s");
                    }
                    else
                    {
                        match.SpawnFor(mine, out Vector3 home, out _);
                        Log($"back from the bust: up {Flat(_me.transform.position, home):0.0} m from my spawn point, health {health.Current:0}, heat {heat.Level}; "
                            + "going back to my spot");
                        _me.TeleportTo(PoliceSpot, facing);
                    }
                }
                if (moneyAt >= 0f && Time.time >= moneyAt)
                {
                    moneyAt = -1f;
                    Log($"after the bust: heat {heat.Level}, my busts {mine.TimesBusted}, wallet {MoneyMath.Dollars(mine.Wallet)}, Crew Take {MoneyMath.Dollars(match.CrewTake)}");
                }

                // 3. Loose bags coming and going here.
                int loose = LooseBags();
                if (loose != bags)
                {
                    Log(loose < bags ? $"a loose bag is gone here: {loose} left{NearestBag()}" : $"another bag lies loose here: {loose} now{NearestBag()}");
                    bags = loose;
                }

                // 4. Once a second: every officer as this client sees it, and me.
                if (Time.time < nextSample) continue;
                float span = Mathf.Max(0.001f, Time.time - sampledAt);
                sampledAt = Time.time;
                nextSample = Time.time + 1f;
                var parts = new List<string>();
                foreach (var o in SortedOfficers())
                {
                    if (!seen.TryGetValue(o, out var s)) continue;
                    int tracers = o.ShotsSeen - s.shots;
                    parts.Add($"{o.OfficerName} {o.State}/{o.Weapon} {Flat(o.transform.position, _me.transform.position):0.0} m, {(o.PosesReceived - s.poses) / span:0.0} poses/s"
                        + (tracers > 0 ? $", {tracers} tracer(s)" : "") + (o.IsKnocked ? ", knocked over" : ""));
                    seen[o] = (o.PosesReceived, o.ShotsSeen, s.state, s.weapon);
                }
                Log($"{(parts.Count > 0 ? string.Join("; ", parts) : "no officers")} | me: {MyPoliceState()}; {bags} loose bags here{NearestBag()}");
            }

            var each = new List<string>();
            foreach (var o in SortedOfficers())
                if (first.TryGetValue(o, out var f))
                    each.Add($"{o.OfficerName} {(o.PosesReceived - f.poses) / Mathf.Max(0.001f, Time.time - f.at):0.0} poses/s on average, {o.ShotsSeen - f.shots} tracers");
            Log($"police check over (phase {match.Phase}) after {Time.time - start:0} s: hit {hits} times (lowest health {lowest:0}), stunned {stuns} times, "
                + $"cuffed {cuffs} times, busted {busts} times; {string.Join("; ", each)}");
        }

        /// <summary>The cruiser check's lane: link 84 of the Sandbox ring road, north at x 62.5; the sedan starts this far along it.</summary>
        internal const int CruiserLane = 84;
        internal const float CruiserStart = 14f;
        /// <summary>How fast the bot drives in the cruiser check: over PIT speed, slow enough to be caught on a 105 m lane.</summary>
        internal const float CruiserKmh = 38f;

        /// <summary>
        /// The bot's "cruiser": the robber in the sedan the host's AI cruiser chases (DevHost "cruiser"). Waits on the north
        /// lane; at heat 2 drives north at <see cref="CruiserKmh"/> until the car is spun or knocked off its heading, then lets go. Every
        /// second: the cruiser as this client draws it, and this car; a hit on this car or a ram pushing it, at once.
        /// </summary>
        IEnumerator CruiserChase()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Robbers);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);

            // The dev lot's sedan: traffic has sedans too, with an AI at the wheel.
            Vehicle car = null;
            while (car == null)
            {
                foreach (var v in Vehicle.All)
                    if (v != null && v.Def.id == "vehicle.sedan" && !v.HasDriver && (v.GetComponent<TrafficCar>() is var t && (t == null || !t.Driving)))
                        car = v;
                yield return null;
            }
            yield return Enter(car);
            if (_me.CurrentVehicle != car || !car.IsOwner) { Log("not at the wheel of the sedan: cruiser check over"); yield break; }
            var graph = LaneGraph.Instance;
            Vector3 start = graph.PointOn(CruiserLane, CruiserStart) + Vector3.up * 0.3f;
            float laneX = start.x, laneEnd = graph.PointOn(CruiserLane, graph.Length(CruiserLane) - 8f).z;
            yield return MoveCar(car, start, Quaternion.identity);
            Log($"play: in the sedan on the north lane at {car.transform.position}; heat {_me.Heat.Level}; waiting for heat 2");

            var control = _me.GetComponent<PlayerVehicleControl>();
            var heat = _me.Heat;
            PoliceCruiser cruiser = null;
            bool driving = false, spun = false;
            float spunAt = -1f, hp = car.Health.Current, firstHp = hp, fastest = 0f, closest = float.MaxValue;
            int shoves = car.ShovesReceived, cruiserPoses = 0;
            float sampleAt = Time.time + 1f, deadline = Time.time + 150f, posesFrom = Time.time;
            var cruiserTraffic = (TrafficCar)null;
            while (match.Phase == MatchPhase.Play && Time.time < deadline)
            {
                yield return null;
                if (cruiser == null)
                    foreach (var c in PoliceCruiser.All)
                        if (c != null && c.IsAI) { cruiser = c; cruiserTraffic = c.GetComponent<TrafficCar>(); cruiserPoses = cruiserTraffic.PosesReceived; posesFrom = Time.time; }

                float yaw = Mathf.DeltaAngle(0f, car.transform.eulerAngles.y);
                if (!driving && heat.Level >= 2)
                {
                    driving = true;
                    Log($"heat {heat.Level}: driving north at {CruiserKmh:0} km/h" + (cruiser != null ? $", the cruiser {Flat(cruiser.transform.position, car.transform.position):0.0} m away, siren {cruiser.Siren.IsOn}" : ""));
                }
                if (driving && !spun)
                {
                    if (Mathf.Abs(yaw) > 30f)
                    {
                        spun = true;
                        spunAt = Time.time;
                        control.DriveOverride = Vector2.zero;
                        Log($"spun: heading {yaw:0} deg at {car.Motor.SpeedKmh:0} km/h, {car.ShovesReceived} ram pushes so far; hands off");
                    }
                    else if (car.transform.position.z > laneEnd)
                    {
                        spun = true;
                        spunAt = Time.time;
                        control.DriveOverride = new Vector2(0f, -1f);
                        Log($"the end of the lane, not spun: braking ({car.ShovesReceived} ram pushes so far)");
                    }
                    else
                    {
                        float want = Mathf.Clamp(-(car.transform.position.x - laneX) * 6f, -12f, 12f);
                        float steer = Mathf.Clamp((want - yaw) / 10f, -1f, 1f);
                        control.DriveOverride = new Vector2(steer, car.Motor.SpeedKmh < CruiserKmh ? 1f : 0f);
                    }
                    fastest = Mathf.Max(fastest, car.Motor.SpeedKmh);
                }
                if (spun && Time.time - spunAt > 2f && control.DriveOverride != Vector2.zero) control.DriveOverride = Vector2.zero;
                if (cruiser != null) closest = Mathf.Min(closest, Flat(cruiser.transform.position, car.transform.position));

                if (car.ShovesReceived != shoves && shoves == 0) Log($"first ram push here at {car.Motor.SpeedKmh:0} km/h, heading {yaw:0} deg");
                shoves = car.ShovesReceived;
                if (car.Health.Current < hp - 0.5f)
                {
                    Log($"car hit: health {hp:0} -> {car.Health.Current:0}, the cruiser {(cruiser != null ? Flat(cruiser.transform.position, car.transform.position) : -1f):0.0} m away");
                    hp = car.Health.Current;
                }

                if (Time.time >= sampleAt)
                {
                    sampleAt = Time.time + 1f;
                    string cop = cruiser == null ? "no AI cruiser here" :
                        $"cruiser {Flat(cruiser.transform.position, car.transform.position):0.0} m, siren {cruiser.Siren.IsOn}, "
                        + $"{(cruiserTraffic.PosesReceived - cruiserPoses) / Mathf.Max(0.001f, Time.time - posesFrom):0.0} poses/s, its officer "
                        + OfficerOf(cruiser);
                    Log($"{cop} | me: {car.Motor.SpeedKmh:0} km/h heading {yaw:0} deg, health {car.Health.Current:0}, {car.ShovesReceived} ram pushes ({car.ShoveImpulseReceived:0} N s), {car.PitsReceived} PITs, turning {car.Motor.Body.angularVelocity.y * Mathf.Rad2Deg:0} deg/s, heat {heat.Level}");
                }
                if (spun && Time.time - spunAt > 12f) break;
            }
            control.DriveOverride = null;
            Log($"cruiser check over: fastest {fastest:0} km/h, closest the cruiser came {closest:0.0} m, {car.ShovesReceived} ram pushes taken here, "
                + $"health {firstHp:0} -> {car.Health.Current:0}, spun={spun}");
        }

        /// <summary>The AI officer nearest the cruiser as this machine has it: in the car (hidden) or out and where.</summary>
        static string OfficerOf(PoliceCruiser cruiser)
        {
            PoliceUnit best = null;
            float bestDistance = float.MaxValue;
            foreach (var o in PoliceUnit.All)
            {
                if (o == null) continue;
                float d = Flat(o.transform.position, cruiser.transform.position);
                if (d < bestDistance) { best = o; bestDistance = d; }
            }
            return best == null ? "none" : best.InCar ? $"{best.OfficerName} in the car ({best.State})" : $"{best.OfficerName} on foot {bestDistance:0.0} m from it ({best.State}/{best.Weapon})";
        }

        /// <summary>Every officer on this machine, by number.</summary>
        static List<PoliceUnit> SortedOfficers()
        {
            var list = new List<PoliceUnit>();
            foreach (var o in PoliceUnit.All) if (o != null) list.Add(o);
            list.Sort((a, b) => a.Index.CompareTo(b.Index));
            return list;
        }

        static int LooseBags()
        {
            int n = 0;
            foreach (var b in LootBag.All) if (b != null && b.IsLoose) n++;
            return n;
        }

        /// <summary>The officer nearest to me as this client draws it, for the log.</summary>
        string NearestOfficer()
        {
            PoliceUnit best = null;
            float bestDistance = float.MaxValue;
            foreach (var o in PoliceUnit.All)
            {
                if (o == null) continue;
                float d = Flat(o.transform.position, _me.transform.position);
                if (d < bestDistance) { best = o; bestDistance = d; }
            }
            return best == null ? "no officer here" : $"{best.OfficerName} ({best.State}/{best.Weapon}) {bestDistance:0.0} m away";
        }

        string NearestBag()
        {
            float best = float.MaxValue;
            foreach (var b in LootBag.All)
                if (b != null && b.IsLoose) best = Mathf.Min(best, Flat(b.transform.position, _me.transform.position));
            return best < float.MaxValue ? $", the nearest {best:0.0} m from me" : "";
        }

        string MyPoliceState()
        {
            var h = _me.Health;
            return $"health {h.Current:0}, stunned={h.IsStunned} downed={h.IsDowned} cuffed={h.BeingCuffed}" + (h.BeingCuffed ? $" {h.HoldProgress * 100f:0}%" : "")
                + $" busted={h.IsBusted}, heat {_me.Heat.Level} spotted={_me.Heat.Spotted}";
        }

        IEnumerator Outfits()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Cops);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            PlayerAvatar robber = null;
            yield return FindOther(o => robber = o);
            var pool = mine.Outfits;
            Vector3 station = _me.transform.position;
            Quaternion facing = _me.transform.rotation;
            Log($"play: me={mine.Team}, in police blue on my own screen={_me.Look == Look.Plain(TeamColors.Cops)}; the other player is {robber.Match.Team}");

            // 1. The pedestrians as this machine draws them.
            var peds = Pedestrian.All;
            var counts = new int[pool.Count];
            int drawn = 0;
            foreach (var p in peds)
            {
                if (p.Outfit < counts.Length) counts[p.Outfit]++;
                if (WearsOwnOutfit(p)) drawn++;
            }
            Log($"{peds.Count} pedestrians, {drawn} drawn in their outfits; wearers per outfit: {string.Join(", ", counts)}; "
                + $"the same pool as mine={peds.Count > 0 && peds[0].Outfits == pool}");

            // 2. The clean robber, 6 m away: drawn exactly like a pedestrian in the same outfit, and no name tag.
            _me.TeleportTo(robber.transform.position + new Vector3(6f, 0.1f, 0f), Quaternion.Euler(0f, -90f, 0f));
            yield return new WaitForSeconds(2f);
            Pedestrian twin = null;
            foreach (var p in peds) if (p.Outfit == robber.Match.Outfit) twin = p;
            Log($"the robber 6 m away, clean (heat {robber.Heat.Level}): in the {pool.NameOf(robber.Match.Outfit)}, drawn in it={WearsOwnOutfit(robber)}, "
                + $"exactly like a pedestrian in it={twin != null && twin.Look == robber.Look}, name tag shown={robber.NameTagShown}");

            // 3. It takes a gun out in front of me: orange, with a name tag.
            float deadline = Time.time + 15f;
            while (robber.Heat.Level == 0 && Time.time < deadline) yield return null;
            yield return null;
            Log($"it took a gun out: heat {robber.Heat.Level}, in robber colours={robber.Look == Look.Plain(TeamColors.Robbers)}, name tag shown={robber.NameTagShown}");

            // 4. I leave; it changes clothes out of my sight.
            yield return new WaitForSeconds(2f);
            _me.TeleportTo(station, facing);
            int before = robber.Match.Outfit;
            Log($"back at the Station; the robber still wears the {pool.NameOf(before)} under the orange");
            deadline = Time.time + 60f;
            while ((robber.Heat.Level > 0 || robber.Match.Outfit == before) && Time.time < deadline) yield return null;
            Log($"the robber changed clothes: heat {robber.Heat.Level}, the {pool.NameOf(before)} -> the {pool.NameOf(robber.Match.Outfit)}");

            // 5. Back near it: the new outfit, still no name tag.
            yield return new WaitForSeconds(1f);
            _me.TeleportTo(robber.transform.position + new Vector3(6f, 0.1f, 0f), Quaternion.Euler(0f, -90f, 0f));
            yield return new WaitForSeconds(2f);
            Log($"the robber 6 m away again: heat {robber.Heat.Level}, drawn in the {pool.NameOf(robber.Match.Outfit)}={WearsOwnOutfit(robber)}, "
                + $"name tag shown={robber.NameTagShown}");

            // 6. The host knocks a pedestrian down: it comes back as a new passer-by, in other clothes.
            Pedestrian downed = null;
            deadline = Time.time + 20f;
            while (downed == null && Time.time < deadline)
            {
                foreach (var p in peds) if (p.IsDown) downed = p;
                yield return null;
            }
            if (downed == null) { Log("no pedestrian went down"); yield break; }
            int was = downed.Outfit, life = downed.Life;
            Log($"a pedestrian is down, in the {pool.NameOf(was)}");
            deadline = Time.time + 40f;
            while (downed.Life == life && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(0.5f);
            Array.Clear(counts, 0, counts.Length);
            foreach (var p in peds) if (p.Outfit < counts.Length) counts[p.Outfit]++;
            Log($"it came back as a new passer-by: the {pool.NameOf(was)} -> the {pool.NameOf(downed.Outfit)}, drawn in it={WearsOwnOutfit(downed)}; "
                + $"wearers per outfit: {string.Join(", ", counts)}");
        }

        IEnumerator Pedestrians()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Cops);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            PlayerAvatar robber = null;
            yield return FindOther(o => robber = o);
            var weapons = _me.Weapons;
            var peds = Pedestrian.All;

            // 1. What this client sees: every pedestrian, a pose about 10 times a second, smoothed in between.
            int posesBefore = 0, civilian = 0;
            foreach (var p in peds) { posesBefore += p.PosesReceived; if (WearsOwnOutfit(p)) civilian++; }
            var watched = NearestPedestrian(_me.transform.position, 0f);
            Vector3 last = watched.transform.position;
            float t0 = Time.time, path = 0f, maxStep = 0f;
            int frames = 0, still = 0;
            while (Time.time - t0 < 3f)
            {
                yield return null;
                float step = Flat(last, watched.transform.position);
                last = watched.transform.position;
                path += step;
                maxStep = Mathf.Max(maxStep, step);
                frames++;
                if (step < 0.0005f) still++;
            }
            int posesAfter = 0;
            foreach (var p in peds) posesAfter += p.PosesReceived;
            Log($"I see {peds.Count} pedestrians, {civilian} drawn in their outfits; {(posesAfter - posesBefore) / (peds.Count * (Time.time - t0)):0.0} poses a second each; "
                + $"the nearest ({watched.Mood}) moved {path:0.0} m in 3 s, at most {maxStep:0.000} m in a frame, still in {still} of {frames} frames");

            // 2. A clean robber looks like one of them: no name tag. With a gun out it is a robber again.
            _me.TeleportTo(robber.transform.position + new Vector3(6f, 0.1f, 0f), Quaternion.Euler(0f, -90f, 0f));
            yield return new WaitForSeconds(2f);
            Log($"the robber 6 m away, clean: heat {robber.Heat.Level}, name tag shown={robber.NameTagShown}, in its outfit={WearsOwnOutfit(robber)}");
            float deadline = Time.time + 15f;
            while (robber.Heat.Level == 0 && Time.time < deadline) yield return null;
            yield return null;
            Log($"the robber took a gun out: heat {robber.Heat.Level}, name tag shown={robber.NameTagShown}, in its outfit={WearsOwnOutfit(robber)}, "
                + $"in robber colours={robber.Look == Look.Plain(TeamColors.Robbers)}");
            yield return new WaitForSeconds(3f);

            // 3. A drawn gun 5 m from a pedestrian: they panic and run (as seen here).
            var near = NearestPedestrian(_me.transform.position, 0f);
            Vector3 side = Vector3.Cross(Vector3.up, Flatten(near.transform.forward)).normalized;
            _me.TeleportTo(near.transform.position + side * 5f + Vector3.up * 0.1f, Quaternion.LookRotation(-side));
            yield return new WaitForSeconds(1f);
            weapons.Equip(0);
            float drawn = Time.time;
            deadline = Time.time + 2f;
            while (!near.IsPanicked && Time.time < deadline) yield return null;
            float panickedAfter = Time.time - drawn, d0 = Flat(near.transform.position, _me.transform.position);
            yield return new WaitForSeconds(1.5f);
            Log($"gun out {d0:0.0} m from a pedestrian: panicked={near.IsPanicked} after {panickedAfter:0.00} s, 1.5 s later {Flat(near.transform.position, _me.transform.position):0.0} m away");
            weapons.Equip(-1);

            // 4. Shooting a civilian is never allowed.
            var shot = NearestPedestrian(_me.transform.position, 15f);
            side = Vector3.Cross(Vector3.up, Flatten(shot.transform.forward)).normalized;
            _me.TeleportTo(shot.transform.position + side * 6f + Vector3.up * 0.1f, Quaternion.LookRotation(-side));
            yield return new WaitForSeconds(2f);
            int budget = match.DepartmentBudget;
            yield return ShootAtPedestrian(shot);
            yield return new WaitForSeconds(0.5f);
            Log($"pistol hit on a pedestrian (health {shot.Health:0}, {shot.Mood}): budget {MoneyMath.Dollars(budget)} -> {MoneyMath.Dollars(match.DepartmentBudget)}, locked={weapons.IsLocked} ({weapons.LockedSecondsLeft:0.0} s)");
            weapons.Equip(-1);
            while (weapons.IsLocked) yield return null;

            // 5. Cars: one coming makes a pedestrian step aside; 80 km/h from 10 m is too fast to dodge.
            Vehicle car = null;
            yield return FindCar("vehicle.sedan", c => car = c);
            yield return Enter(car);
            if (_me.CurrentVehicle != car) yield break;
            var control = _me.GetComponent<PlayerVehicleControl>();
            float carY = car.transform.position.y;

            var walker = MidSidewalkPedestrian(_me.transform.position);
            Vector3 along = Flatten(walker.transform.forward).normalized;
            Vector3 start = walker.transform.position - along * 22f;
            yield return MoveCar(car, new Vector3(start.x, carY, start.z), Quaternion.LookRotation(along));
            float health = walker.Health;
            bool dodged = false;
            control.DriveOverride = new Vector2(0f, 1f);
            deadline = Time.time + 6f;
            float topKmh = 0f, closest = float.MaxValue;
            while (Time.time < deadline && Vector3.Dot(walker.transform.position - car.transform.position, car.transform.forward) > -4f)
            {
                dodged |= walker.IsDodging;
                topKmh = Mathf.Max(topKmh, car.Motor.SpeedKmh);
                closest = Mathf.Min(closest, Flat(walker.transform.position, car.Centre));
                yield return null;
            }
            control.DriveOverride = new Vector2(0f, -1f);
            yield return new WaitForSeconds(1.5f);
            control.DriveOverride = Vector2.zero;
            Log($"drove at a pedestrian at up to {topKmh:0} km/h: stepped aside={dodged}, closest {closest:0.0} m from the car's middle, health {health:0} -> {walker.Health:0}, {walker.Mood}");

            var victim = MidSidewalkPedestrian(_me.transform.position);
            along = Flatten(victim.transform.forward).normalized;
            start = victim.transform.position - along * 6f;
            yield return MoveCar(car, new Vector3(start.x, carY, start.z), Quaternion.LookRotation(along));
            budget = match.DepartmentBudget;
            int life = victim.Life;
            control.DriveOverride = new Vector2(0f, 1f);
            car.Motor.Body.linearVelocity = Flatten(victim.transform.position - car.transform.position).normalized * 22.5f;
            deadline = Time.time + 2f;
            while (!victim.IsDown && Time.time < deadline) yield return null;
            float kmh = car.Motor.SpeedKmh;
            control.DriveOverride = new Vector2(0f, -1f);
            yield return new WaitForSeconds(0.5f);
            Log($"ran a pedestrian down at {kmh:0} km/h: down={victim.IsDown} (health {victim.Health:0}, lying={Mathf.Abs(Mathf.DeltaAngle(victim.transform.Find("Visual").localEulerAngles.x, 90f)) < 1f}), "
                + $"budget {MoneyMath.Dollars(budget)} -> {MoneyMath.Dollars(match.DepartmentBudget)}, locked={weapons.IsLocked}");
            yield return new WaitForSeconds(1.5f);
            control.DriveOverride = Vector2.zero;
            yield return GetOut(car);

            // 6. Some time later they are back on their feet, somewhere no player is.
            Vector3 downAt = victim.transform.position;
            deadline = Time.time + 30f;
            while (victim.Life == life && Time.time < deadline) yield return null;
            yield return null;
            float nearestPlayer = float.MaxValue;
            foreach (var p in PlayerAvatar.All) nearestPlayer = Mathf.Min(nearestPlayer, Flat(p.transform.position, victim.transform.position));
            Log($"the pedestrian is back: life {life} -> {victim.Life}, {victim.Mood}, health {victim.Health:0}, {Flat(downAt, victim.transform.position):0} m from where they fell, {nearestPlayer:0} m from the nearest player");
        }

        /// <summary>
        /// As a cop (with dev.host = traffic): the traffic, the lights and a siren as this client sees them (M7.2).
        /// </summary>
        IEnumerator Traffic()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Cops);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(2f);
            var graph = LaneGraph.Instance;
            var cars = TrafficCar.All;
            int stopCount = graph.StopCount;
            var linePoint = new Vector3[stopCount];
            var lineDir = new Vector3[stopCount];
            for (int s = 0; s < stopCount; s++)
            {
                int node = graph.Stop(s).node;
                linePoint[s] = graph.Point(node);
                for (int l = 0; l < graph.LinkCount; l++)
                    if (graph.Link(l).y == node) lineDir[s] = graph.Direction(l);
            }
            bool NearJunction(Vector3 p)
            {
                for (int s = 0; s < stopCount; s++)
                    if (Flat(p, linePoint[s]) < 15f) return true;
                return false;
            }

            // 1. Every traffic car: a pose 10 times a second (2 in far mode), shown on its lane, moving smoothly.
            var posesBefore = new System.Collections.Generic.Dictionary<TrafficCar, int>();
            foreach (var c in cars) posesBefore[c] = c.PosesReceived;
            TrafficCar watched = null;
            float best = float.MaxValue;
            foreach (var c in cars)
            {
                float d = Flat(c.transform.position, _me.transform.position);
                if (c.Mode == TrafficMode.Driving && c.Vehicle.Motor.GroundSpeedKmh > 20f && d < best) { best = d; watched = c; }
            }
            if (watched == null)
                foreach (var c in cars)
                    if (c.Mode == TrafficMode.Driving) { watched = c; break; }
            Vector3 last = watched.transform.position;
            float lastSpeed = -1f, t0 = Time.time, path = 0f, maxStep = 0f, maxOff = 0f;
            int frames = 0, jolts = 0;
            while (Time.time - t0 < 4f)
            {
                yield return null;
                float step = Flat(last, watched.transform.position);
                last = watched.transform.position;
                float speed = step / Mathf.Max(Time.deltaTime, 1e-4f);
                if (lastSpeed >= 0f && Mathf.Abs(speed - lastSpeed) > 3f) jolts++;
                lastSpeed = speed;
                path += step;
                maxStep = Mathf.Max(maxStep, step);
                frames++;
                foreach (var c in cars)
                    if (c.Mode == TrafficMode.Driving && !NearJunction(c.transform.position) &&
                        graph.NearestOnRoad(c.transform.position, out _, out _, out float off))
                        maxOff = Mathf.Max(maxOff, off);
            }
            float span = Time.time - t0;
            int driving = 0, fast = 0, slow = 0;
            float fastRate = 0f;
            foreach (var c in cars)
            {
                if (c.Mode != TrafficMode.Driving || !posesBefore.TryGetValue(c, out int before)) continue;
                driving++;
                float rate = (c.PosesReceived - before) / span;
                if (rate >= 5f) { fast++; fastRate += rate; }
                else slow++;
            }
            Log($"I see {driving} traffic cars driving: {fast} send {fastRate / Mathf.Max(1, fast):0.0} poses a second each, {slow} fewer (far mode or standing still); "
                + $"away from junctions they are shown at most {maxOff:0.00} m from a lane; the nearest ({watched.Vehicle.Def.displayName}) moved {path:0.0} m in {span:0.0} s, "
                + $"at most {maxStep:0.000} m in a frame, {jolts} jolts (speed jumping by 3 m/s) in {frames} frames");

            // 2. The lights as this client shows them, and what the cars it shows do at the stop lines over one cycle.
            int heads = 0, agree = 0;
            foreach (var head in UnityEngine.Object.FindObjectsByType<SignalHead>())
            {
                heads++;
                if (head.Shown == graph.LightAt(head.Stop)) agree++;
            }
            var lastAhead = new System.Collections.Generic.Dictionary<(TrafficCar, int), float>();
            var waitedAtRed = new System.Collections.Generic.HashSet<(TrafficCar, int)>();
            var waitedAtGreen = new System.Collections.Generic.HashSet<(TrafficCar, int)>();
            int crossedGreen = 0, crossedAmber = 0, ranRed = 0;
            t0 = Time.time;
            float nextSample = 0f;
            while (Time.time - t0 < 32f)
            {
                yield return null;
                if (Time.time < nextSample) continue;
                nextSample = Time.time + 0.1f;
                double now = LaneGraph.Now;
                foreach (var c in cars)
                {
                    if (c.Mode != TrafficMode.Driving) continue;
                    Vector3 forward = Flatten(c.transform.forward).normalized;
                    Vector3 front = c.transform.position + forward * c.Vehicle.Def.size.z * 0.5f;
                    for (int s = 0; s < stopCount; s++)
                    {
                        Vector3 rel = Flatten(front - linePoint[s]);
                        float ahead = Vector3.Dot(rel, lineDir[s]);
                        float side = Vector3.Dot(rel, Vector3.Cross(Vector3.up, lineDir[s]));
                        if (Mathf.Abs(side) > 2f || ahead < -12f || ahead > 6f || Vector3.Dot(forward, lineDir[s]) < 0.7f)
                        {
                            lastAhead.Remove((c, s));
                            continue;
                        }
                        var light = graph.LightAt(s, now);
                        if (lastAhead.TryGetValue((c, s), out float before) && before < 0f && ahead >= 0f)
                        {
                            if (light == TrafficLight.Green) crossedGreen++;
                            else if (light == TrafficLight.Amber || graph.LightAt(s, now - 1.0) != TrafficLight.Red) crossedAmber++;
                            else
                            {
                                ranRed++;
                                Log($"a {c.Vehicle.Def.displayName} crossed stop line {s} on red");
                            }
                        }
                        lastAhead[(c, s)] = ahead;
                        if (ahead < 0f && ahead > -3f && c.Vehicle.Motor.GroundSpeedKmh < 1f)
                        {
                            if (light != TrafficLight.Green) waitedAtRed.Add((c, s));
                            else if (graph.LightAt(s, now - 2.0) == TrafficLight.Green) waitedAtGreen.Add((c, s));
                        }
                    }
                }
            }
            Log($"lights: {agree} of {heads} heads show what the clock says; over {Time.time - t0:0} s, {waitedAtRed.Count} cars waited at a red or amber line, "
                + $"{crossedGreen} crossed a line on green, {crossedAmber} on amber (or just after), {ranRed} on red; {waitedAtGreen.Count} stood at a green line (giving way or the exit full)");

            // 3. The siren: a car ahead pulls over to the right and stops.
            Vehicle cruiser = null;
            yield return FindCar("vehicle.cruiser", c => cruiser = c);
            yield return Enter(cruiser);
            if (_me.CurrentVehicle != cruiser || !cruiser.IsOwner) yield break;
            var control = _me.GetComponent<PlayerVehicleControl>();
            var siren = cruiser.GetComponent<Siren>();
            TrafficCar target = null;
            int link = -1;
            float along = 0f, deadline = Time.time + 60f;
            while (target == null && Time.time < deadline)
            {
                foreach (var c in cars)
                {
                    if (c.Mode != TrafficMode.Driving || c.Vehicle.Motor.GroundSpeedKmh < 25f) continue;
                    if (!graph.NearestOnRoad(c.transform.position, out int l, out float a, out float off) || off > 0.8f) continue;
                    if (graph.Length(l) < 90f || a < 20f || a > 40f) continue;
                    target = c;
                    link = l;
                    along = a;
                    break;
                }
                yield return null;
            }
            if (target == null)
            {
                Log("no traffic car on a long straight to follow");
                yield break;
            }
            Vector3 dir = graph.Direction(link), right = Vector3.Cross(Vector3.up, dir);
            Vector3 lane = graph.PointOn(link, along - 18f);
            lane.y = cruiser.transform.position.y;
            var body = cruiser.Motor.Body;
            cruiser.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(lane, Quaternion.LookRotation(dir), cruiser.transform.localScale);
            body.position = lane;
            body.rotation = Quaternion.LookRotation(dir);
            body.linearVelocity = dir * (target.Vehicle.Motor.GroundSpeedKmh / 3.6f + 3f);
            body.angularVelocity = Vector3.zero;
            siren.RequestToggleRpc();
            float sirenAt = Time.time, pulledAfter = -1f, maxRight = 0f, gap = 0f;
            deadline = Time.time + 15f;
            while (Time.time < deadline)
            {
                Vector3 me = cruiser.transform.position;
                float v = cruiser.Motor.ForwardSpeed;
                gap = Vector3.Dot(target.transform.position - me, dir);
                float lateral = Vector3.Dot(Flatten(me - lane), right);
                float heading = Vector3.Dot(cruiser.transform.forward, right);
                float steer = Mathf.Clamp(-0.4f * lateral - 2f * heading, -1f, 1f);
                float throttle = gap > 9f + v * v / 14f ? 1f : (v > 0.5f ? -1f : 0f);
                control.DriveOverride = new Vector2(steer, throttle);
                float targetRight = Vector3.Dot(Flatten(target.transform.position - lane), right);
                maxRight = Mathf.Max(maxRight, targetRight);
                if (pulledAfter < 0f && targetRight > 1f && target.Vehicle.Motor.GroundSpeedKmh < 2f) pulledAfter = Time.time - sirenAt;
                if (pulledAfter >= 0f && cruiser.Motor.SpeedKmh < 1f) break;
                yield return null;
            }
            control.DriveOverride = Vector2.zero;
            Log($"siren on={siren.IsOn} behind a {target.Vehicle.Def.displayName} on a straight: it pulled over and stopped after {pulledAfter:0.0} s, "
                + $"{maxRight:0.0} m right of its lane, now {target.Vehicle.Motor.GroundSpeedKmh:0.0} km/h; the cruiser stopped {gap:0.0} m behind");

            // 4. Nobody gets into a car while an AI drives it.
            yield return GetOut(cruiser);
            bool offered = target.Vehicle.CanInteract(_me, 1000f, out _);
            yield return Enter(target.Vehicle);
            bool gotIn = _me.CurrentVehicle == target.Vehicle;
            Log($"tried to get into the {target.Vehicle.Def.displayName} while its AI drives: offered={offered}, got in={gotIn}");
            if (gotIn) yield return GetOut(target.Vehicle);

            // 5. Siren off: it drives on once the siren has been gone a moment.
            yield return Enter(cruiser);
            if (_me.CurrentVehicle != cruiser) yield break;
            siren.RequestToggleRpc();
            float offAt = Time.time, movedAfter = -1f;
            deadline = Time.time + 10f;
            while (Time.time < deadline && (movedAfter < 0f || target.Vehicle.Motor.GroundSpeedKmh < 15f))
            {
                if (movedAfter < 0f && target.Vehicle.Motor.GroundSpeedKmh > 2f) movedAfter = Time.time - offAt;
                yield return null;
            }
            yield return new WaitForSeconds(3f);
            graph.NearestOnRoad(target.transform.position, out _, out _, out float backOff);
            Log($"siren off (on={siren.IsOn}): the {target.Vehicle.Def.displayName} moved off after {movedAfter:0.0} s, "
                + $"{target.Vehicle.Motor.GroundSpeedKmh:0} km/h 3 s later, {backOff:0.0} m from its lane");
        }

        /// <summary>
        /// As a robber (with dev.host = cop, who stays at the Station out of sight): civilian witnesses as this client
        /// sees them (M7.3). Other passers-by may phone in the gun too; that only adds calls on the map.
        /// </summary>
        IEnumerator Witnesses()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Robbers);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            PlayerAvatar cop = null;
            yield return FindOther(o => cop = o);
            var weapons = _me.Weapons;
            var rules = match.Balance.civilians;
            var used = new System.Collections.Generic.List<Vector3>();

            // 1. A gun out 15 m from a walker, facing away from them.
            var witness = WitnessCandidate(cop, used, out Vector3 spot);
            if (witness == null) { Log("no walker with a clear 15 m behind them; giving up"); yield break; }
            yield return StandBehind(witness, spot);
            Log($"behind a walker: {Flat(witness.transform.position, _me.transform.position):0.0} m, {witness.Mood}, my heat {_me.Heat.Level}, "
                + $"{HeatSystem.Instance.WitnessReports.Count} witness calls on the map, cop {Flat(cop.transform.position, _me.transform.position):0} m away");
            weapons.Equip(0);
            float drawn = Time.time;
            float deadline = Time.time + 2f;
            while (!witness.IsCalling && Time.time < deadline) yield return null;
            float callSeen = Time.time;
            Vector3 standing = witness.transform.position;
            used.Add(standing);
            var phone = witness.transform.Find("Visual/Phone");
            Log($"gun out: the walker is calling={witness.IsCalling} after {callSeen - drawn:0.00} s, phone shown={phone != null && phone.gameObject.activeSelf}");
            yield return new WaitForSeconds(2f);
            Vector3 toMe = Flatten(_me.transform.position - witness.transform.position);
            Log($"2 s into the call: still calling={witness.IsCalling}, moved {Flat(standing, witness.transform.position):0.00} m, "
                + $"facing me within {Vector3.Angle(Flatten(witness.transform.forward), toMe):0} degrees, my heat {_me.Heat.Level}");
            deadline = Time.time + 5f;
            while (_me.Heat.Level == 0 && Time.time < deadline) yield return null;
            float through = Time.time - callSeen;
            yield return null;
            var heat = _me.Heat;
            Log($"heat {heat.Level} {through:0.00} s after the call was seen to start (call {rules.callSeconds:0} s); spotted={heat.Spotted} hunted={heat.Hunted}, "
                + $"last known {Flat(heat.LastKnown, _me.transform.position):0.0} m from me");
            var reports = HeatSystem.Instance.WitnessReports;
            double now = NetworkManager.Singleton.ServerTime.Time;
            string list = "";
            foreach (var r in reports)
                list += $" [{CopMarkers.Describe((Crime)r.Crime)}, {Flat(r.At, standing):0.0} m from the walker, radius {r.Radius:0} m, {r.Until - now:0} s left]";
            Log($"witness calls on the map: {reports.Count}:{list}");
            float before = Flat(witness.transform.position, _me.transform.position);
            yield return new WaitForSeconds(1.5f);
            Log($"then the walker: {witness.Mood}, phone shown={phone != null && phone.gameObject.activeSelf}, "
                + $"{before:0.0} -> {Flat(witness.transform.position, _me.transform.position):0.0} m from me");
            weapons.Equip(-1);
            yield return new WaitForSeconds(1f);

            // 2. A second one phones it in; walk up and point the gun at them from 6 m.
            witness = WitnessCandidate(cop, used, out spot);
            if (witness == null) { Log("no second walker; giving up"); yield break; }
            yield return StandBehind(witness, spot);
            weapons.Equip(0);
            deadline = Time.time + 2f;
            while (!witness.IsCalling && Time.time < deadline) yield return null;
            standing = witness.transform.position;
            used.Add(standing);
            Log($"a second walker {Flat(standing, _me.transform.position):0.0} m away: calling={witness.IsCalling}");
            yield return new WaitForSeconds(1f);
            Vector3 away = Flatten(_me.transform.position - standing).normalized;
            _me.TeleportTo(standing + away * 6f + Vector3.up * 0.1f, Quaternion.LookRotation(-away));
            float pointed = Time.time;
            deadline = Time.time + 1.5f;
            while (witness.IsCalling && Time.time < deadline) yield return null;
            Log($"gun pointed at them from 6 m: calling={witness.IsCalling}, {witness.Mood} after {Time.time - pointed:0.00} s");
            weapons.Equip(-1);
            int calls = CallsNear(standing);
            yield return new WaitForSeconds(rules.callSeconds + 1f);
            Log($"{rules.callSeconds + 1f:0} s later: calls on the map from where they stood {calls} -> {CallsNear(standing)}");

            // 3. A third phones it in; put the gun away (the call goes on), then get out of range.
            witness = WitnessCandidate(cop, used, out spot);
            if (witness == null) { Log("no third walker; giving up"); yield break; }
            yield return StandBehind(witness, spot);
            weapons.Equip(0);
            deadline = Time.time + 2f;
            while (!witness.IsCalling && Time.time < deadline) yield return null;
            standing = witness.transform.position;
            Log($"a third walker {Flat(standing, _me.transform.position):0.0} m away: calling={witness.IsCalling}");
            weapons.Equip(-1);
            yield return new WaitForSeconds(1.5f);
            Log($"gun away: still calling={witness.IsCalling}");
            away = Flatten(_me.transform.position - standing).normalized;
            _me.TeleportTo(standing + away * 35f + Vector3.up * 0.1f, Quaternion.LookRotation(away));
            float left = Time.time;
            deadline = Time.time + 1.5f;
            while (witness.IsCalling && Time.time < deadline) yield return null;
            Log($"35 m away: calling={witness.IsCalling}, {witness.Mood} after {Time.time - left:0.00} s");
            calls = CallsNear(standing);
            yield return new WaitForSeconds(rules.callSeconds + 1f);
            Log($"{rules.callSeconds + 1f:0} s later: calls on the map from where they stood {calls} -> {CallsNear(standing)}; my heat {_me.Heat.Level}");
        }

        /// <summary>As a robber, against the host's cop (dev.host = theft): stealing cars (M7.4) as this client sees it.</summary>
        IEnumerator Theft()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Robbers);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(2f);
            PlayerAvatar cop = null;
            yield return FindOther(o => cop = o);
            var control = _me.GetComponent<PlayerVehicleControl>();
            var rules = match.Balance;

            // 1. The Muscle, its alarm quiet: hotwire it and back it out of its space.
            var muscle = LockedCar("vehicle.muscle");
            if (muscle == null) { Log("no locked Muscle parked; giving up"); yield break; }
            Log($"{CarTheft.All.Count} stealable cars, {LockedCount()} of them locked; cop {Flat(cop.transform.position, muscle.transform.position):0} m from the Muscle");
            yield return Hotwire(muscle);
            var car = muscle.Vehicle;
            if (_me.CurrentVehicle != car) yield break;
            Vector3 from = car.transform.position;
            control.DriveOverride = new Vector2(0f, -1f);
            yield return new WaitForSeconds(2f);
            Log($"backing the Muscle out: {car.Motor.SpeedKmh:0} km/h, {Flat(from, car.transform.position):0.0} m so far");
            control.DriveOverride = Vector2.zero;
            yield return new WaitForSeconds(2f);
            control.DriveOverride = null;
            yield return GetOut(car);
            Log($"out of the Muscle {Flat(from, car.transform.position):0.0} m from its space; locked={muscle.Locked}, my heat {_me.Heat.Level}");

            // 2. The Compact, with the host's cop watching from 14 m: its alarm goes off.
            var compact = LockedCar("vehicle.compact");
            if (compact == null) { Log("no locked Compact parked; giving up"); yield break; }
            float deadline = Time.time + 20f;
            while (Flat(cop.transform.position, compact.transform.position) > 20f && Time.time < deadline) yield return null;
            Log($"the cop is {Flat(cop.transform.position, compact.transform.position):0} m from the Compact");
            yield return Hotwire(compact);
            if (_me.CurrentVehicle != compact.Vehicle) yield break;
            int calling = 0;
            foreach (var p in Pedestrian.All) if (p.IsCalling) calling++;
            Log($"in the Compact: heat {_me.Heat.Level} spotted={_me.Heat.Spotted}; {calling} pedestrians on the phone");
            yield return GetOut(compact.Vehicle);

            // 3. Carjacking: stand in the lane of an AI car on a straight, far from the cop; it stops; pull the driver out.
            deadline = Time.time + 20f;
            while (Flat(cop.transform.position, _me.transform.position) < 70f && Time.time < deadline) yield return null;
            TrafficCar target = null;
            Vector3 spot = Vector3.zero, along = Vector3.zero;
            deadline = Time.time + 30f;
            while (target == null && Time.time < deadline)
            {
                target = CarToStop(cop.transform.position, 80f, out spot, out along);
                yield return null;
            }
            if (target == null) { Log("no AI car on a long enough straight; giving up"); yield break; }
            var theft = target.GetComponent<CarTheft>();
            _me.TeleportTo(spot + Vector3.up * 0.1f, Quaternion.LookRotation(-along));
            Log($"standing in the lane of a {target.Vehicle.Def.displayName} coming at {target.Vehicle.Motor.GroundSpeedKmh:0} km/h, "
                + $"{Flat(spot, target.transform.position):0} m off");
            bool refusedFast = false;
            deadline = Time.time + 12f;
            while (Time.time < deadline && !(target.Vehicle.Motor.GroundSpeedKmh < 0.5f && Flat(target.transform.position, spot) < 12f))
            {
                if (Flat(target.transform.position, spot) < 10f && target.Vehicle.Motor.GroundVelocity.magnitude > rules.vehicles.carjackMaxSpeed + 1f
                    && theft.JobFor(_me) == TheftJob.None) refusedFast = true;
                yield return null;
            }
            float gap = Flat(target.transform.position, spot) - target.Vehicle.Def.size.z * 0.5f;
            Log($"the car stopped {gap:0.0} m short of me; refused while it was fast={refusedFast}; "
                + $"offered now={theft.CanInteract(_me, 0f, out _)} \"{theft.Prompt(_me)}\"");
            if (!theft.CanInteract(_me, 0f, out _))
            {
                // It stopped out of reach (a faster car brakes sooner): walk up to just in front of it, still in its lane.
                Transform body = target.transform;
                Vector3 front = body.position + body.forward * (target.Vehicle.Def.size.z * 0.5f + 1.5f);
                _me.TeleportTo(new Vector3(front.x, spot.y + 0.1f, front.z), Quaternion.LookRotation(-body.forward));
                yield return new WaitForSeconds(0.3f);
                Log($"walked up to 1.5 m in front of it: offered now={theft.CanInteract(_me, 0f, out _)}, its speed {target.Vehicle.Motor.GroundSpeedKmh:0.0} km/h");
            }
            float start = Time.time, fastest = 0f;
            string samples = "";
            float nextSample = start + 0.5f;
            _me.Interactor.Hold(theft, true);
            while (_me.CurrentVehicle != target.Vehicle && Time.time - start < rules.vehicles.carjackSeconds + 3f)
            {
                fastest = Mathf.Max(fastest, target.Vehicle.Motor.GroundSpeedKmh);
                if (Time.time >= nextSample) { samples += $" {theft.Progress * 100f:0}%"; nextSample += 0.5f; }
                yield return null;
            }
            float took = Time.time - start;
            _me.Interactor.Hold(theft, false);
            Log($"carjacking: progress{samples}; at the wheel={_me.CurrentVehicle == target.Vehicle} (seat {_me.SeatIndex}) after {took:0.00} s; "
                + $"the car went at most {fastest:0.0} km/h meanwhile; AI mode now {target.Mode}");
            if (_me.CurrentVehicle != target.Vehicle) yield break;
            deadline = Time.time + 3f;
            while (!target.Vehicle.IsOwner && Time.time < deadline) yield return null;
            Pedestrian driver = null;
            float best = 5f, seenAt = Time.time;
            deadline = Time.time + 1.5f;
            while (driver == null && Time.time < deadline)
            {
                foreach (var p in Pedestrian.All)
                {
                    float d = Flat(p.transform.position, target.Vehicle.ExitPosition(0));
                    if (d < best) { best = d; driver = p; seenAt = Time.time; }
                }
                if (driver == null) yield return null;
            }
            var driverPhone = driver != null ? driver.transform.Find("Visual/Phone") : null;
            bool phoneShown = driverPhone != null && driverPhone.gameObject.activeSelf;
            Log($"owns the car={target.Vehicle.IsOwner}; the driver: {(driver == null ? "none near the door" : $"{driver.Mood}, {best:0.0} m from the door, seen {seenAt - start - took:0.00} s after I was at the wheel")}; "
                + $"phone shown={phoneShown}; my heat {_me.Heat.Level}");

            // Straight off before the call goes through.
            Vector3 pulledOut = target.Vehicle.ExitPosition(0);
            control.DriveOverride = new Vector2(0f, 1f);
            float off2 = Time.time;
            while (Time.time - off2 < 3.5f) yield return null;
            Log($"driving off: {target.Vehicle.Motor.SpeedKmh:0} km/h, {Flat(pulledOut, target.transform.position):0} m from where the driver got out; "
                + $"driver {(driver == null ? "-" : driver.Mood.ToString())}");
            control.DriveOverride = new Vector2(0f, -1f);
            deadline = Time.time + 6f;
            while (target.Vehicle.Motor.ForwardSpeed > 0.5f && Time.time < deadline) yield return null;
            control.DriveOverride = null;
            yield return new WaitForSeconds(rules.civilians.callSeconds);
            Log($"stopped {Flat(pulledOut, target.transform.position):0} m on; driver {(driver == null ? "-" : driver.Mood.ToString())}, "
                + $"my heat {_me.Heat.Level}, witness calls about carjacking {CallsAbout(Crime.Carjacking)}");
            yield return GetOut(target.Vehicle);
        }

        /// <summary>
        /// An AI car driving over 20 km/h with a straight lane 35 m ahead of it, that far point at least
        /// <paramref name="minDistance"/> from <paramref name="awayFrom"/>: someone standing at <paramref name="spot"/>
        /// (facing against <paramref name="along"/>) makes it stop in time. Null when there is none now.
        /// </summary>
        public static TrafficCar CarToStop(Vector3 awayFrom, float minDistance, out Vector3 spot, out Vector3 along)
        {
            spot = along = Vector3.zero;
            var graph = LaneGraph.Instance;
            if (graph == null) return null;
            foreach (var c in TrafficCar.All)
            {
                if (c.Mode != TrafficMode.Driving || c.Vehicle.Motor.GroundSpeedKmh < 20f) continue;
                Vector3 fwd = Flatten(c.transform.forward).normalized;
                Vector3 ahead = c.transform.position + fwd * 35f;
                if (!graph.NearestOnRoad(ahead, out int link, out float a, out float off) || off > 1.5f || a < 40f) continue;
                if (Vector3.Dot(graph.Direction(link), fwd) < 0.97f || graph.Length(link) - a < 25f) continue;
                if (Flat(ahead, awayFrom) < minDistance) continue;
                spot = graph.PointOn(link, a);
                along = fwd;
                return c;
            }
            return null;
        }

        /// <summary>
        /// As a cop, watch a car the host carjacks from this machine, which owns neither the car nor the robber. While
        /// an AI drove it, this machine showed it from the AI's poses; afterwards its NetworkTransform places it. The
        /// host sits still at the wheel for 3 s, so the car should not move at all at first, and then drive off smoothly.
        /// </summary>
        IEnumerator WatchCarjack()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Cops);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            Log("watching the traffic for a car the host carjacks");
            var modes = new Dictionary<TrafficCar, TrafficMode>();
            TrafficCar taken = null;
            float deadline = Time.time + 120f;
            while (taken == null && Time.time < deadline)
            {
                foreach (var c in TrafficCar.All)
                {
                    if (modes.TryGetValue(c, out var was) && was == TrafficMode.Driving && c.Mode == TrafficMode.None) taken = c;
                    modes[c] = c.Mode;
                }
                if (taken == null) yield return null;
            }
            if (taken == null) { Log("no car was carjacked; giving up"); yield break; }

            // This frame it still stands where the AI's last pose put it (the host holds it still): from now on it must stay there.
            var car = taken.Vehicle;
            Vector3 at = car.transform.position, last = at;
            float start = Time.time, maxStep = 0f, maxFrom = 0f, maxFromAt = 0f;
            int frames = 0;
            while (Time.time - start < 2.5f)
            {
                yield return null;
                Vector3 p = car.transform.position;
                frames++;
                maxStep = Mathf.Max(maxStep, Vector3.Distance(p, last));
                float from = Vector3.Distance(p, at);
                if (from > maxFrom) { maxFrom = from; maxFromAt = Time.time - start; }
                last = p;
            }
            Log($"the {car.Def.displayName} changed hands at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}); in the next 2.5 s ({frames} frames) it was "
                + $"at most {maxFrom:0.00} m from there ({maxFromAt:0.00} s in), at most {maxStep:0.00} m in one frame; "
                + $"owner client {car.OwnerClientId}, a driver={car.HasDriver}, AI mode {taken.Mode}");

            // Then the host drives off: it should move smoothly.
            Vector3 parked = car.transform.position;
            deadline = Time.time + 8f;
            while (Vector3.Distance(car.transform.position, parked) < 0.5f && Time.time < deadline) yield return null;
            last = car.transform.position;
            start = Time.time;
            maxStep = 0f;
            frames = 0;
            float fastest = 0f;
            while (Time.time - start < 3f)
            {
                yield return null;
                Vector3 p = car.transform.position;
                frames++;
                maxStep = Mathf.Max(maxStep, Vector3.Distance(p, last));
                fastest = Mathf.Max(fastest, car.Motor.GroundSpeedKmh);
                last = p;
            }
            Log($"driving off: {Flat(parked, car.transform.position):0.0} m in 3 s ({frames} frames), at most {maxStep:0.00} m in one frame, "
                + $"up to {fastest:0} km/h as this machine measures it");
        }

        static CarTheft LockedCar(string id)
        {
            foreach (var t in CarTheft.All)
                if (t.Locked && t.Vehicle.Def.id == id) return t;
            return null;
        }

        static int LockedCount()
        {
            int n = 0;
            foreach (var t in CarTheft.All) if (t.Locked) n++;
            return n;
        }

        static int CallsAbout(Crime crime)
        {
            int n = 0;
            foreach (var r in HeatSystem.Instance.WitnessReports) if (r.Crime == (byte)crime) n++;
            return n;
        }

        /// <summary>Stand at the driver's door of a locked car and hold Interact until at the wheel; log what this client saw.</summary>
        IEnumerator Hotwire(CarTheft theft)
        {
            var car = theft.Vehicle;
            string name = car.Def.displayName;
            Vector3 door = car.ExitPosition(0);
            _me.TeleportTo(door, Quaternion.LookRotation(Flatten(car.Centre - door)));
            yield return new WaitForSeconds(2.5f); // the server checks reach against what it has received
            Log($"at the {name}'s door: locked={theft.Locked}, E gets in={car.CanInteract(_me, 0f, out _)}, "
                + $"hotwire offered={ReferenceEquals(_me.Interactor.Current, theft)} \"{theft.Prompt(_me)}\"");
            var lights = car.transform.Find("Visual/AlarmLights");
            float seconds = MatchManager.Instance.Balance.vehicles.hotwireSeconds;
            float start = Time.time, alarmAt = -1f, nextSample = start + 1f;
            bool lit = false;
            string samples = "";
            _me.Interactor.Hold(theft, true);
            while (_me.CurrentVehicle != car && Time.time - start < seconds + 3f)
            {
                if (alarmAt < 0f && theft.AlarmRinging) alarmAt = Time.time - start;
                lit |= lights != null && lights.gameObject.activeSelf;
                if (Time.time >= nextSample) { samples += $" {theft.Progress * 100f:0}%"; nextSample += 1f; }
                yield return null;
            }
            float took = Time.time - start;
            _me.Interactor.Hold(theft, false);
            Log($"hotwiring the {name}: progress{samples}; at the wheel={_me.CurrentVehicle == car} (seat {_me.SeatIndex}) after {took:0.00} s; "
                + (alarmAt >= 0f ? $"alarm seen {alarmAt:0.00} s in, lights flashing={lit}, {theft.AlarmLeft:0} s left" : "no alarm")
                + $"; locked now={theft.Locked}; my heat {_me.Heat.Level} spotted={_me.Heat.Spotted}");
            float deadline = Time.time + 3f;
            while (_me.CurrentVehicle == car && !car.IsOwner && Time.time < deadline) yield return null;
            Log($"owns the {name}={car.IsOwner}");
        }

        /// <summary>Stand at <paramref name="spot"/> facing away from <paramref name="walker"/>; give the server a moment to see it.</summary>
        IEnumerator StandBehind(Pedestrian walker, Vector3 spot)
        {
            Vector3 away = Flatten(spot - walker.transform.position).normalized;
            _me.TeleportTo(spot + Vector3.up * 0.1f, Quaternion.LookRotation(away));
            yield return new WaitForSeconds(1f);
        }

        static int CallsNear(Vector3 point)
        {
            int n = 0;
            double now = NetworkManager.Singleton.ServerTime.Time;
            foreach (var r in HeatSystem.Instance.WitnessReports)
                if (r.Until > now && Flat(r.At, point) < 4f) n++;
            return n;
        }

        /// <summary>
        /// A calm walker on a straight stretch of sidewalk with the sidewalk 15 m behind them in plain sight
        /// (<paramref name="spot"/>), at least 75 m from the cop and 40 m from earlier witnesses.
        /// </summary>
        Pedestrian WitnessCandidate(PlayerAvatar cop, System.Collections.Generic.List<Vector3> used, out Vector3 spot)
        {
            spot = default;
            Pedestrian best = null;
            float bestDistance = float.MaxValue;
            float eye = _me.EyePosition.y - _me.transform.position.y;
            foreach (var p in Pedestrian.All)
            {
                if (p.Mood != PedestrianMood.Walking) continue;
                Vector3 f = Flatten(p.transform.forward).normalized;
                if (Mathf.Max(Mathf.Abs(f.x), Mathf.Abs(f.z)) < 0.97f) continue;
                Vector3 behind = p.transform.position - f * 15f;
                if (ToSidewalk(behind) > 1.2f || ToSidewalk(p.transform.position + f * 3f) > 1.2f) continue;
                if (Flat(behind, cop.transform.position) < 75f || Flat(p.transform.position, cop.transform.position) < 75f) continue;
                bool fresh = true;
                foreach (var u in used) if (Flat(u, p.transform.position) < 40f) fresh = false;
                if (!fresh) continue;
                if (Physics.Linecast(p.transform.position + Vector3.up * eye, behind + Vector3.up * eye, Layers.SolidMask, QueryTriggerInteraction.Ignore)) continue;
                float d = Flat(_me.transform.position, behind);
                if (d < bestDistance) { best = p; bestDistance = d; spot = behind; }
            }
            return best;
        }

        static float ToSidewalk(Vector3 point)
        {
            var graph = SidewalkGraph.Instance;
            float best = float.MaxValue;
            for (int i = 0; i < graph.LinkCount; i++)
            {
                var link = graph.Link(i);
                Vector3 a = graph.Point(link.x), b = graph.Point(link.y);
                Vector3 ab = Flatten(b - a), ap = Flatten(point - a);
                float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
                best = Mathf.Min(best, (ap - ab * t).magnitude);
            }
            return best;
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        /// <summary>Drawn on this machine exactly in the outfit it wears (read back from the renderers).</summary>
        internal static bool WearsOwnOutfit(PlayerAvatar who)
        {
            var def = who.Match.Outfits != null ? who.Match.Outfits.Get(who.Match.Outfit) : null;
            return def != null && who.Look == def.Look;
        }

        internal static bool WearsOwnOutfit(Pedestrian who)
        {
            var def = who.Outfits != null ? who.Outfits.Get(who.Outfit) : null;
            return def != null && who.Look == def.Look;
        }
        static Vector3 Flatten(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The nearest pedestrian walking calmly at least <paramref name="minDistance"/> away.</summary>
        static Pedestrian NearestPedestrian(Vector3 from, float minDistance)
        {
            Pedestrian best = null;
            float bestDistance = float.MaxValue;
            foreach (var p in Pedestrian.All)
            {
                float d = Flat(from, p.transform.position);
                if (p.Mood != PedestrianMood.Walking || d < minDistance || d >= bestDistance) continue;
                best = p;
                bestDistance = d;
            }
            return best;
        }

        /// <summary>A calm pedestrian well along a straight stretch of sidewalk, walking along it: room to drive at them.</summary>
        static Pedestrian MidSidewalkPedestrian(Vector3 from)
        {
            var graph = SidewalkGraph.Instance;
            Pedestrian best = null;
            float bestDistance = float.MaxValue;
            foreach (var p in Pedestrian.All)
            {
                if (p.Mood != PedestrianMood.Walking) continue;
                Vector3 f = Flatten(p.transform.forward).normalized;
                if (Mathf.Max(Mathf.Abs(f.x), Mathf.Abs(f.z)) < 0.97f) continue;
                float toNode = float.MaxValue;
                for (int i = 0; i < graph.Count; i++) toNode = Mathf.Min(toNode, Flat(graph.Point(i), p.transform.position));
                if (toNode < 22f) continue;
                bool alone = true;
                foreach (var q in Pedestrian.All)
                    if (q != p && Flat(q.transform.position, p.transform.position) < 8f) alone = false;
                if (!alone) continue;
                float d = Flat(from, p.transform.position);
                if (d < bestDistance) { best = p; bestDistance = d; }
            }
            return best ?? NearestPedestrian(from, 0f);
        }

        IEnumerator ShootAtPedestrian(Pedestrian target)
        {
            var weapons = _me.Weapons;
            weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);
            int before = weapons.HitsConfirmed;
            float deadline = Time.time + 4f;
            while (weapons.HitsConfirmed == before && !weapons.IsLocked && Time.time < deadline)
            {
                weapons.TryFire(target.transform.position + Vector3.up * 1.2f, true);
                yield return null;
            }
            deadline = Time.time + 1f;
            while (weapons.HitsConfirmed == before && Time.time < deadline) yield return null;
            Log($"Pistol at a pedestrian: hits confirmed {weapons.HitsConfirmed - before}");
        }

        /// <summary>Draw weapon <paramref name="index"/> and fire at <paramref name="target"/> until a hit is confirmed.</summary>
        IEnumerator ShootAt(PlayerAvatar target, int index)
        {
            var weapons = _me.Weapons;
            weapons.Equip(index);
            yield return new WaitForSeconds(0.3f);
            int before = weapons.HitsConfirmed;
            float deadline = Time.time + 4f;
            while (weapons.HitsConfirmed == before && !weapons.IsLocked && Time.time < deadline)
            {
                weapons.TryFire(target.transform.position + Vector3.up * 1.0f, true);
                yield return null;
            }
            deadline = Time.time + 1f;
            while (weapons.HitsConfirmed == before && Time.time < deadline) yield return null;
            Log($"{weapons.Catalog.weapons[index].displayName}: hits confirmed {weapons.HitsConfirmed - before}");
        }

        IEnumerator MoveCar(Vehicle car, Vector3 position, Quaternion rotation)
        {
            var body = car.GetComponent<Rigidbody>();
            car.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(position, rotation, car.transform.localScale);
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            yield return new WaitForSeconds(2f);
        }

        IEnumerator GetOut(Vehicle car)
        {
            car.RequestExitRpc(Vector3.zero, Vector3.zero);
            float deadline = Time.time + 3f;
            while (_me.CurrentVehicle != null && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(1.5f); // let the server catch up with where we stand
        }

        IEnumerator FireIntoTheSky(int shots)
        {
            var weapons = _me.Weapons;
            int fired = 0;
            float deadline = Time.time + 5f;
            while (fired < shots && Time.time < deadline)
            {
                if (weapons.TryFire(_me.transform.position + _me.transform.forward * 10f + Vector3.up * 40f, true)) fired++;
                yield return null;
            }
            yield return new WaitForSeconds(0.8f);
        }

        IEnumerator HeatRun()
        {
            var mine = _me.Match;
            while (MatchManager.Instance == null) yield return null;
            var match = MatchManager.Instance;
            mine.RequestTeamRpc(Team.Robbers);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            Log($"lobby: wish={mine.Wish} ready={mine.Ready}; waiting for the host to start");
            while (match.Phase != MatchPhase.Play) yield return null;
            yield return new WaitForSeconds(1f);
            var heat = _me.Heat;
            var store = RobberyTarget.Find<ConvenienceStore>();
            Log($"play: team={mine.Team} heat={heat.Level}");

            // 1. Hold up the store until the clerk trips the alarm (from the right-hand aisle: the middle shelf blocks the middle line).
            var spot = store.transform.TransformPoint(new Vector3(1.5f, 0.1f, -1.5f));
            var look = store.ClerkChest - spot; look.y = 0f;
            _me.TeleportTo(spot, Quaternion.LookRotation(look));
            yield return new WaitForSeconds(2f);
            _me.Weapons.Equip(0);
            yield return new WaitForSeconds(0.5f);
            _me.Interactor.Hold(store, true);
            float deadline = Time.time + 15f;
            while (!store.AlarmOn && Time.time < deadline) yield return null;
            _me.Interactor.Hold(store, false);
            _me.Weapons.Equip(-1);
            yield return new WaitForSeconds(0.5f);
            Log($"alarm={store.AlarmOn}: heat={heat.Level} spotted={heat.Spotted} hunted={heat.Hunted} " +
                $"last known {Vector3.Distance(heat.LastKnown, store.transform.position):0.0} m from the store, circle {heat.SearchRadius:0} m, clean in {heat.SecondsToCool:0} s");

            // 2. The host's cop walks up: Spotted. Then leaves: Hunted again.
            Log(Hud());
            Log("waiting for a cop");
            deadline = Time.time + 30f;
            while (!heat.Spotted && Time.time < deadline) yield return null;
            Log($"spotted={heat.Spotted} heat={heat.Level} circle={heat.SearchRadius:0}");
            yield return null; // the HUD draws after this frame's updates
            Log(Hud());
            deadline = Time.time + 30f;
            while (heat.Spotted && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(0.3f);
            Log($"lost: spotted={heat.Spotted} hunted={heat.Hunted} heat={heat.Level} last known {Vector3.Distance(heat.LastKnown, _me.transform.position):0.0} m from me, circle {heat.SearchRadius:0} m, clean in {heat.SecondsToCool:0} s");

            // 3. Too hot for a fence.
            LootBag cash = null;
            foreach (var b in LootBag.All) if (b.Category == LootCategory.Cash && b.Source == null) cash = b;
            yield return GrabBag(cash);
            Fence laundromat = null;
            foreach (var f in Fence.All) if (f.DisplayName == "Laundromat") laundromat = f;
            _me.TeleportTo(laundromat.CounterPosition + Vector3.up * 0.1f, Quaternion.LookRotation(laundromat.transform.forward));
            yield return new WaitForSeconds(2.5f);
            Log($"at the laundromat with heat {heat.Level}: will deal={laundromat.WillDealWith(_me)} offered={ReferenceEquals(_me.Interactor.Current, laundromat)}");
            Log(Hud());
        }

        IEnumerator GrabBag(LootBag bag)
        {
            _me.TeleportTo(bag.transform.position + new Vector3(0f, 0.1f, -1.2f), Quaternion.identity);
            yield return new WaitForSeconds(2.5f);
            _me.Interactor.Use(bag);
            float deadline = Time.time + 3f;
            while (!_me.Carry.IsCarrying && Time.time < deadline) yield return null;
            Log($"picked up {bag.Category} ${bag.Value:N0}: carrying={_me.Carry.IsCarrying}");
        }

        IEnumerator PlayMatch()
        {
            var mine = _me.Match;
            float deadline = Time.time + 10f;
            while (MatchManager.Instance == null && Time.time < deadline) yield return null;
            if (MatchManager.Instance == null) { Log("no match object arrived"); yield break; }
            var match = MatchManager.Instance;

            mine.RequestTeamRpc(Team.Cops);
            yield return new WaitForSeconds(0.5f);
            mine.RequestReadyRpc(true);
            yield return new WaitForSeconds(0.5f);
            Log($"lobby: phase={match.Phase} team={mine.Team} asked={mine.Wish} ready={mine.Ready} players={MatchPlayer.All.Count}");

            for (int round = 1; round <= 2; round++)
            {
                deadline = Time.time + 180f;
                while (match.Phase != MatchPhase.Prep && Time.time < deadline) yield return null;
                yield return new WaitForSeconds(1f);
                Log($"match {match.MatchNumber}: phase={match.Phase} team={mine.Team} at {_me.transform.position} clock={TeamMath.Clock(match.SecondsLeft)}");
                _me.Weapons.Equip(0);
                yield return new WaitForSeconds(0.3f);
                Log($"prep: can fire={_me.Weapons.TryFire(_me.transform.position + _me.transform.forward * 5f, false)}");
                _me.Weapons.Equip(-1);

                while (match.Phase != MatchPhase.Play && Time.time < deadline) yield return null;
                Log($"play started, clock={TeamMath.Clock(match.SecondsLeft)}");
                if (round == 1) yield return Arrest();

                while (match.Phase != MatchPhase.Results && Time.time < deadline) yield return null;
                Log($"results: winner={match.Winner} my arrests={mine.Arrests}");
                while (match.Phase != MatchPhase.Lobby && Time.time < deadline) yield return null;
                yield return new WaitForSeconds(1f);
                Log($"back in the lobby: ready={mine.Ready} at {_me.transform.position}");
                mine.RequestReadyRpc(true);
            }
            yield return new WaitForSeconds(5f);
        }

        IEnumerator Arrest()
        {
            PlayerAvatar other = null;
            yield return FindOther(o => other = o);
            var weapons = _me.Weapons;

            _me.TeleportTo(other.transform.position + new Vector3(1.8f, 0.1f, 0f), Quaternion.Euler(0f, -90f, 0f));
            yield return new WaitForSeconds(2.5f);
            int taser = weapons.Catalog.IndexOf("weapon.taser");
            weapons.Equip(taser);
            yield return new WaitForSeconds(0.3f);
            Log($"taser owned={weapons.Owns(taser)} in hand={weapons.Equipped?.displayName}; robber owns taser={other.Weapons.Owns(taser)}");
            Log($"before the taser, holding on them would: {other.Health.HoldFor(_me)}");

            float deadline = Time.time + 3f;
            while (!other.Health.IsStunned && Time.time < deadline)
            {
                weapons.TryFire(other.transform.position + Vector3.up * 1.0f, true);
                yield return null;
            }
            Log($"tased: stunned={other.Health.IsStunned} health={other.Health.Current:0} would now: {other.Health.HoldFor(_me)}");

            _me.Interactor.Hold(other.Health, true);
            deadline = Time.time + 4f;
            while (!other.Health.IsBusted && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(0.5f);
            Log($"cuffed: busted={other.Health.IsBusted} back in {other.Health.BustedSecondsLeft:0} s; my arrests={_me.Match.Arrests} their busts={other.Match.TimesBusted}");

            deadline = Time.time + 25f;
            while (other.Health.IsBusted && Time.time < deadline) yield return null;
            yield return new WaitForSeconds(1f);
            Log($"robber is back: health={other.Health.Current:0} at {other.transform.position}");
        }

        IEnumerator Passenger()
        {
            // The sports car is parked right beside the sedan: a clear shot from the right-hand seat.
            Vehicle car = null, cruiser = null;
            yield return FindCar("vehicle.sedan", c => car = c);
            yield return FindCar("vehicle.sports", c => cruiser = c);
            float deadline = Time.time + 30f;
            while (!car.HasDriver && Time.time < deadline) yield return null;
            Log($"sedan has driver={car.HasDriver}");
            yield return Enter(car);
            if (_me.CurrentVehicle != car) yield break;

            var weapons = _me.Weapons;
            weapons.Equip(3);
            yield return new WaitForSeconds(0.3f);
            Log($"rifle in a car allowed={weapons.EquippedIndex == 3}");
            weapons.Equip(0);
            yield return new WaitForSeconds(0.3f);

            float before = cruiser.Health.Current;
            int fired = 0;
            deadline = Time.time + 3f;
            while (fired < 5 && Time.time < deadline)
            {
                if (weapons.TryFire(cruiser.transform.position + Vector3.up * 0.9f, true)) fired++;
                yield return null;
            }
            yield return new WaitForSeconds(0.6f);
            Log($"from seat {_me.SeatIndex}: fired={fired} hits={weapons.HitsConfirmed} target car health {before:0} -> {cruiser.Health.Current:0}");
            yield return new WaitForSeconds(20f);
        }

        IEnumerator RunOver()
        {
            var control = _me.GetComponent<PlayerVehicleControl>();
            PlayerAvatar other = null;
            Vehicle car = null;
            yield return FindOther(o => other = o);
            yield return FindCar("vehicle.sedan", c => car = c);
            yield return Enter(car);
            if (_me.CurrentVehicle != car) yield break;

            Log($"target at {other.transform.position}, health={other.Health.Current:0}");
            control.DriveOverride = new Vector2(0f, 1f);
            float deadline = Time.time + 8f;
            float startHealth = other.Health.Current;
            while (Time.time < deadline && !other.Health.IsDowned && other.Health.Current >= startHealth) yield return null;
            float speed = car.Motor.SpeedKmh;
            control.DriveOverride = new Vector2(0f, -1f);
            yield return new WaitForSeconds(1f);
            control.DriveOverride = Vector2.zero;
            Log($"after impact: car {speed:0} km/h, target health={other.Health.Current:0} downed={other.Health.IsDowned} stunned={other.Health.IsStunned}");
            yield return new WaitForSeconds(15f);
        }

        // ------------------------------------------------------------ helpers

        IEnumerator FindOther(Action<PlayerAvatar> found)
        {
            PlayerAvatar other = null;
            while (other == null)
            {
                foreach (var avatar in PlayerAvatar.All)
                    if (avatar != _me) other = avatar;
                yield return null;
            }
            found(other);
        }

        IEnumerator FindCar(string id, Action<Vehicle> found)
        {
            Vehicle car = null;
            while (car == null)
            {
                foreach (var v in Vehicle.All)
                    if (v.Def.id == id) car = v;
                yield return null;
            }
            found(car);
        }

        /// <summary>Stand behind a car facing it, <paramref name="gap"/> metres from its back.</summary>
        IEnumerator StandBehind(Vehicle car, float gap)
        {
            var t = car.transform;
            Vector3 at = t.position - t.forward * (car.Def.size.z * 0.5f + gap);
            at.y = t.position.y + 0.1f;
            _me.TeleportTo(at, Quaternion.LookRotation(t.forward));
            yield return new WaitForSeconds(2.5f); // the server checks reach against what it has received
        }

        IEnumerator Enter(Vehicle car)
        {
            int seat = car.HasDriver ? 1 : 0;
            _me.TeleportTo(car.ExitPosition(seat), Quaternion.identity);
            // The server validates range against the position it has received, so let it catch up.
            yield return new WaitForSeconds(2.5f);
            _me.Interactor.Use(car);
            float deadline = Time.time + 5f;
            while (_me.CurrentVehicle != car && Time.time < deadline) yield return null;
            Log($"entered={_me.CurrentVehicle == car} seat={_me.SeatIndex}");
            if (_me.CurrentVehicle != car || _me.SeatIndex != 0) yield break;
            deadline = Time.time + 3f;
            while (!car.IsOwner && Time.time < deadline) yield return null;
            Log($"owns car={car.IsOwner}");
        }

        static void Log(string message) => Debug.Log("[Bot] " + message);

        /// <summary>What this client's own HUD shows right now.</summary>
        static string Hud()
        {
            var hud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
            return hud == null ? "no HUD" : $"HUD clock=\"{hud.ClockText}\" take=\"{hud.TakeText}\" fill={hud.TakeFill:0.00} heat=\"{hud.HeatText}\" marks={hud.HeatMarksLit} money=\"{hud.MoneyText}\" prompt=\"{hud.PromptText}\"";
        }
#endif
    }
}

using System.Collections;
using StealAndRun.Match;
using StealAndRun.Loot;
using StealAndRun.Player;
using StealAndRun.Vehicles;
using UnityEngine;

namespace StealAndRun.Net
{
    /// <summary>
    /// Editor only: with the PlayerPrefs key "dev.host" set in the main editor, the host plays the other side of a
    /// bot check (TECH §8) by itself: it takes a team, readies, starts the match once another player is ready, and
    /// skips Prep. This saves driving the host through the Unity MCP, which can attach to the second editor while a
    /// Play Mode Scenario runs.
    ///   cop     take the cops, then just stand at the Station
    ///   robber  take the robbers; once a cop comes close, stay clean for a while, then take a gun out; then put a
    ///           bag in the sedan's trunk, get in, and wait to be searched (the bot's "search" mode)
    ///   guard   take the cops; once the robber has heat, stand 8 m from the Safehouse wardrobe for 8 s, then go
    ///           back to the Station; log how the robber looks here, clean, hot and changed (the bot's "clothes")
    ///   civilian take the robbers and stand still, clean, until the cop has been close for 4 s; then take a gun
    ///           out for 3 s (the bot's "peds" mode)
    ///   target  take the robbers and stand still, clean, while the cop's weapons are locked twice for hurting
    ///           this robber; then take a gun out, so the cop may shoot (the bot's "roe" mode)
    ///   traffic take the robbers and stand still; every 10 s log the traffic as the server sees it, and each car
    ///           that pulls over for a siren or drives on again (the bot's "traffic" mode)
    ///   witness take the cops and stay at the Station, out of sight; log each witness call the cops' markers show
    ///           (the bot's "witness" mode)
    ///   theft   take the cops; car alarms stay quiet until the robber has hotwired the Muscle, then always go off;
    ///           watch the Compact from 14 m while it is hotwired, then go back to the Station; log each car stolen,
    ///           car alarm and witness call, and where a carjacked car and its driver are for 8 s (the bot's "theft")
    ///   carjack take the robbers; stop an AI car by standing in its lane and carjack it, sit still at the wheel for
    ///           3 s, then drive off for 3 s; log where the car is as it changes hands (the bot's "watchcar")
    ///   dresser take the robbers; once the cop has been close for 3 s take a gun out; once it is 30 m away go to
    ///           the Safehouse wardrobe and change into the outfit two on from the default; then knock down the
    ///           pedestrian nearest the cop and log what it comes back in (the bot's "outfits")
    ///   cuffer  take the cops; once the robber has heat, knock it down and cuff it, and log how many passers-by
    ///           were phoning it in (their calls are dropped at the bust); then watch it every frame until it is up
    ///           again: when the bust ran out, when the server had it at the Safehouse, when it got up, how it was
    ///           drawn here meanwhile, and its heat all along (the bot's "bust")
    ///   police  take the cops; once the match is on turn robber (dev only: no human cop's eyes count) and wait in a far
    ///           corner. For heat 1, 2 and 3 in turn put an AI officer 15 m from the bot's robber in plain view and give
    ///           the robber that heat; log every second what the officers and the robber do, and a summary per stage;
    ///           then drop a bag in front of an officer and log until it is recovered; then end Play (the bot's "police")
    ///   cruiser take the cops; once the match is on turn robber (dev only) and wait in a far corner, the officers on
    ///           foot sent away. Once the bot's robber sits in its sedan on the north lane, put the AI cruiser 9 m
    ///           behind it; heat 1 for 8 s (it should follow, siren off), then heat 2 (siren, PIT once the robber drives
    ///           off, out of the car once the sedan has stood still). Log every second the cruiser's order, gap, speed,
    ///           siren and rams as the server has them, its officer, and the sedan; then end Play (the bot's "cruiser")
    /// </summary>
    public sealed class DevHost : MonoBehaviour
    {
        /// <summary>The host's part in a bot check, or null when there is none (always null outside the editor).</summary>
        public static string Mode
        {
            get
            {
#if UNITY_EDITOR
                if (!Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor) return null;
                string mode = PlayerPrefs.GetString("dev.host", "");
                return mode.Length > 0 ? mode : null;
#else
                return null;
#endif
            }
        }

#if UNITY_EDITOR
        IEnumerator Start()
        {
            while (PlayerAvatar.Local == null || MatchManager.Instance == null) yield return null;
            var me = PlayerAvatar.Local;
            var match = MatchManager.Instance;
            bool robber = Mode == "robber" || Mode == "target" || Mode == "civilian" || Mode == "traffic" || Mode == "carjack" || Mode == "dresser";
            me.Match.RequestTeamRpc(robber ? Team.Robbers : Team.Cops);
            yield return new WaitForSeconds(0.5f);
            me.Match.RequestReadyRpc(true);
            Debug.Log($"[Host] on the {(robber ? "robbers" : "cops")} and ready; waiting for another player to ready up");

            while (!EveryoneReady()) yield return null;
            match.RequestStartRpc();
            while (match.Phase != MatchPhase.Prep) yield return null;
            yield return new WaitForSeconds(1f);
            match.ServerSkipPhase();
            Debug.Log($"[Host] started the match and skipped Prep: phase={match.Phase} me={me.Match.Team}");
            if (Mode == "robber") yield return RobberSide(me);
            else if (Mode == "target") yield return TargetSide(me);
            else if (Mode == "guard") yield return GuardSide(me);
            else if (Mode == "civilian") yield return CivilianSide(me);
            else if (Mode == "traffic") yield return TrafficSide();
            else if (Mode == "witness") yield return WitnessSide(me);
            else if (Mode == "theft") yield return TheftSide(me);
            else if (Mode == "carjack") yield return CarjackSide(me);
            else if (Mode == "dresser") yield return DresserSide(me);
            else if (Mode == "cuffer") yield return CufferSide(me);
            else if (Mode == "police") yield return PoliceSide(me);
            else if (Mode == "cruiser") yield return CruiserSide(me);
        }

        /// <summary>The host stages the AI cruiser's chase of the bot's robber in a car, and logs it as the server has it.</summary>
        IEnumerator CruiserSide(PlayerAvatar me)
        {
            PlayerAvatar robber = null;
            while (robber == null)
            {
                foreach (var avatar in PlayerAvatar.All) if (avatar != me) robber = avatar;
                yield return null;
            }
            var match = MatchManager.Instance;
            var rules = match.Balance;
            me.Match.ServerSetTeam(Team.Robbers); // dev only: no human cop's eyes in this check
            me.TeleportTo(PoliceCorner, Quaternion.identity);
            AI.PoliceUnit officer = null;
            foreach (var o in AI.PoliceUnit.All) if (o != null && o.Cruiser != null) officer = o;
            if (officer == null)
            {
                Debug.Log("[Host] no AI cruiser this session: set dev.bot to \"cruiser\" too (DevAutoHost keeps police away for any other check)");
                yield break;
            }
            foreach (var o in new System.Collections.Generic.List<AI.PoliceUnit>(AI.PoliceUnit.All))
                if (o != officer) o.NetworkObject.Despawn(true); // dev only: the cruiser's officer alone
            var cruiser = officer.Cruiser;
            Debug.Log($"[Host] cruiser check: {officer.OfficerName} in its cruiser {(officer.InCar ? "at the wheel" : "out")}, the officers on foot sent away; waiting for the robber in the sedan on the north lane");

            var graph = AI.LaneGraph.Instance;
            Vector3 start = graph.PointOn(DevBot.CruiserLane, DevBot.CruiserStart);
            float deadline = Time.time + 90f;
            while (Time.time < deadline && !(robber.CurrentVehicle != null && Flat(robber.CurrentVehicle.transform.position, start) < 3f
                                             && robber.CurrentVehicle.Motor.GroundSpeedKmh < 1f))
                yield return null;
            var car = robber.CurrentVehicle;
            if (car == null) { Debug.Log("[Host] the robber never sat in a car on the lane: check over"); yield break; }
            yield return new WaitForSeconds(1.5f);
            cruiser.ServerPlaceOn(DevBot.CruiserLane, DevBot.CruiserStart - 9f);
            Debug.Log($"[Host] the robber's {car.Def.displayName} is on the lane, owned by client {car.OwnerClientId} (kinematic here: {car.Motor.Body.isKinematic}); "
                + $"the cruiser placed {Flat(cruiser.transform.position, car.transform.position):0.0} m behind it");
            yield return new WaitForSeconds(1f);

            Heat.HeatSystem.Instance.ServerSetLevel(robber, 1, car.transform.position);
            Debug.Log("[Host] heat 1: the cruiser should follow, siren off");
            yield return CruiserLog(officer, cruiser, car, 8f);

            Heat.HeatSystem.Instance.ServerSetLevel(robber, 2, car.transform.position);
            Debug.Log("[Host] heat 2: siren on, PIT once the robber drives off, out of the car once the sedan stands still");
            yield return CruiserLog(officer, cruiser, car, 30f, stopWhenOut: true);
            yield return CruiserLog(officer, cruiser, car, 4f);
            Debug.Log($"[Host] cruiser check done: {cruiser.RamContacts} ram contacts, {cruiser.PitsLanded} PITs, the sedan's health {car.Health.Current:0}/{car.Def.durability:0}, "
                + $"the officer {(officer.InCar ? "still in the car" : "out on foot")}; ending Play, so the bot stops too");
            match.ServerSkipPhase();
        }

        /// <summary>Once a second for <paramref name="seconds"/>: the cruiser, its officer and the robber's car as the server has them.</summary>
        static IEnumerator CruiserLog(AI.PoliceUnit officer, AI.PoliceCruiser cruiser, Vehicle car, float seconds, bool stopWhenOut = false)
        {
            float end = Time.time + seconds, next = Time.time;
            bool wasPitting = false, wasIn = officer.InCar;
            int contacts = cruiser.RamContacts;
            while (Time.time < end && cruiser != null && car != null)
            {
                if (cruiser.Pitting && !wasPitting)
                    Debug.Log($"[Host] PIT: the sedan at {car.Motor.GroundSpeedKmh:0} km/h, {Flat(cruiser.transform.position, car.transform.position):0.0} m");
                wasPitting = cruiser.Pitting;
                if (cruiser.RamContacts != contacts)
                {
                    contacts = cruiser.RamContacts;
                    Debug.Log($"[Host] ram contact #{contacts}: the sedan at {car.Motor.GroundSpeedKmh:0} km/h, health {car.Health.Current:0}");
                }
                if (officer.InCar != wasIn)
                {
                    wasIn = officer.InCar;
                    Debug.Log($"[Host] {officer.OfficerName} {(wasIn ? "got back in" : "got out")}, {Flat(officer.transform.position, car.transform.position):0.0} m from the sedan");
                    if (!wasIn && stopWhenOut) yield break;
                }
                if (Time.time >= next)
                {
                    next = Time.time + 1f;
                    Debug.Log($"[Host] cruiser {cruiser.Order} {Flat(cruiser.transform.position, car.transform.position):0.0} m from the sedan, {cruiser.Speed * 3.6f:0} km/h, "
                        + $"siren {cruiser.Siren.IsOn}, {cruiser.RamContacts} contacts, {cruiser.PitsLanded} PITs; {officer.OfficerName} {officer.State}{(officer.InCar ? " in the car" : $"/{officer.Weapon} on foot")}; "
                        + $"the sedan {car.Motor.GroundSpeedKmh:0} km/h heading {Mathf.DeltaAngle(0f, car.transform.eulerAngles.y):0} deg, health {car.Health.Current:0}");
                }
                yield return null;
            }
        }

        /// <summary>The host carjacks an AI car while the bot's cop watches it change hands from its own machine.</summary>
        static IEnumerator CarjackSide(PlayerAvatar me)
        {
            yield return new WaitForSeconds(2f);
            AI.TrafficCar target = null;
            Vector3 spot = Vector3.zero, along = Vector3.zero;
            float deadline = Time.time + 30f;
            while (target == null && Time.time < deadline)
            {
                target = DevBot.CarToStop(me.transform.position, 0f, out spot, out along);
                yield return null;
            }
            if (target == null) { Debug.Log("[Host] no AI car on a long enough straight; giving up"); yield break; }
            var theft = target.GetComponent<CarTheft>();
            var car = target.Vehicle;
            me.TeleportTo(spot + Vector3.up * 0.1f, Quaternion.LookRotation(-along));
            deadline = Time.time + 12f;
            while (Time.time < deadline && !(car.Motor.GroundSpeedKmh < 0.5f && Flat(car.transform.position, spot) < 12f)) yield return null;
            Debug.Log($"[Host] a {car.Def.displayName} stopped for me; offered: \"{theft.Prompt(me)}\"");
            me.Interactor.Hold(theft, true);
            deadline = Time.time + 5f;
            while (me.CurrentVehicle != car && Time.time < deadline) yield return null;
            me.Interactor.Hold(theft, false);
            Vector3 at = car.transform.position;
            Debug.Log($"[Host] carjacked the {car.Def.displayName}: at the wheel={me.CurrentVehicle == car}, the car at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}), "
                + $"AI mode {target.Mode}, owner client {car.OwnerClientId}");
            if (me.CurrentVehicle != car) yield break;
            yield return new WaitForSeconds(3f);
            Debug.Log($"[Host] still at the wheel after 3 s: the car {Flat(at, car.transform.position):0.00} m from where it changed hands; driving off");
            var control = me.GetComponent<PlayerVehicleControl>();
            control.DriveOverride = new Vector2(0f, 1f);
            yield return new WaitForSeconds(3f);
            control.DriveOverride = new Vector2(0f, -1f);
            Debug.Log($"[Host] drove {Flat(at, car.transform.position):0.0} m, {car.Motor.SpeedKmh:0} km/h; braking");
            deadline = Time.time + 6f;
            while (car.Motor.ForwardSpeed > 0.5f && Time.time < deadline) yield return null;
            control.DriveOverride = null;
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        IEnumerator TheftSide(PlayerAvatar me)
        {
            CarTheft.ForceAlarm = false; // the first hotwire is a quiet one
            CarTheft.Stolen += OnStolen;
            try
            {
                yield return new WaitForSeconds(1f);
                CarTheft muscle = null, compact = null;
                foreach (var t in CarTheft.All)
                {
                    if (!t.Locked) continue;
                    if (t.Vehicle.Def.id == "vehicle.muscle") muscle = t;
                    if (t.Vehicle.Def.id == "vehicle.compact") compact = t;
                }
                if (muscle == null || compact == null) { Debug.Log("[Host] no locked Muscle or Compact parked"); yield break; }
                Vector3 station = me.transform.position;
                Quaternion facing = me.transform.rotation;
                float end = Time.time + 240f;
                while (muscle.Locked && Time.time < end) yield return null;

                // Watch the Compact's driver's door from 14 m west of it, nothing in between.
                CarTheft.ForceAlarm = true;
                Vector3 door = compact.Vehicle.ExitPosition(0);
                Vector3 post = door + new Vector3(-13f, 0.1f, -5f);
                me.TeleportTo(post, Quaternion.LookRotation(new Vector3(door.x - post.x, 0f, door.z - post.z)));
                Debug.Log($"[Host] car alarms go off from now on; watching the Compact from {Vector3.Distance(post, door):0} m");
                while (!compact.AlarmRinging && Time.time < end) yield return null;
                var robber = Other(me);
                Debug.Log($"[Host] the Compact's alarm is ringing ({compact.AlarmLeft:0} s left); the robber {Vector3.Distance(robber.transform.position, door):0.0} m "
                    + $"from its door: heat {robber.Heat.Level}, spotted={robber.Heat.Spotted}");
                while (compact.Locked && Time.time < end) yield return null;
                yield return new WaitForSeconds(3f);
                me.TeleportTo(station, facing);
                Debug.Log($"[Host] back at the Station: the robber's heat={robber.Heat.Level} spotted={robber.Heat.Spotted}");

                var heat = Heat.HeatSystem.Instance;
                var shown = new System.Collections.Generic.HashSet<(double, Vector3)>();
                while (Time.time < end)
                {
                    double now = Unity.Netcode.NetworkManager.Singleton.ServerTime.Time;
                    foreach (var r in heat.WitnessReports)
                        if (r.Until > now && shown.Add((r.Until, r.At)))
                            Debug.Log($"[Host] the cops' map shows a witness call: {UI.CopMarkers.Describe((Heat.Crime)r.Crime)} within {r.Radius:0} m of {r.At}; "
                                + $"the robber's heat {robber.Heat.Level}");
                    yield return new WaitForSeconds(0.25f);
                }
            }
            finally
            {
                CarTheft.Stolen -= OnStolen;
                CarTheft.ForceAlarm = null;
            }
        }

        static PlayerAvatar Other(PlayerAvatar me)
        {
            foreach (var avatar in PlayerAvatar.All) if (avatar != me) return avatar;
            return null;
        }

        void OnStolen(CarTheft theft, PlayerAvatar thief, TheftJob job)
        {
            Debug.Log($"[Host] {thief.PlayerName.Value} {(job == TheftJob.Hotwire ? "hotwired" : "carjacked")} the {theft.Vehicle.Def.displayName} "
                + $"(alarm ringing={theft.AlarmRinging}); the car's owner is client {theft.Vehicle.OwnerClientId}, the thief is {thief.OwnerClientId}");
            if (job == TheftJob.Carjack) StartCoroutine(FollowCarjacked(theft.Vehicle));
        }

        IEnumerator FollowCarjacked(Vehicle car)
        {
            AI.Pedestrian driver = null;
            float best = 5f;
            foreach (var p in AI.Pedestrian.All)
            {
                float d = Vector3.Distance(p.transform.position, car.ExitPosition(0));
                if (d < best) { best = d; driver = p; }
            }
            for (int i = 0; i < 8; i++)
            {
                string who = driver == null ? "no driver near" : $"the driver {driver.Mood}, {Vector3.Distance(driver.transform.position, car.transform.position):0.0} m from the car";
                Debug.Log($"[Host] the carjacked {car.Def.displayName} at {car.transform.position}, {car.Motor.GroundSpeedKmh:0} km/h; {who}");
                yield return new WaitForSeconds(1f);
            }
        }

        static IEnumerator WitnessSide(PlayerAvatar me)
        {
            var heat = Heat.HeatSystem.Instance;
            var shown = new System.Collections.Generic.HashSet<(double, Vector3)>(); // calls can go through in the same frame
            float end = Time.time + 150f;
            while (Time.time < end)
            {
                double now = Unity.Netcode.NetworkManager.Singleton.ServerTime.Time;
                foreach (var r in heat.WitnessReports)
                {
                    if (r.Until <= now || !shown.Add((r.Until, r.At))) continue;
                    float nearest = float.MaxValue;
                    foreach (var p in PlayerAvatar.All)
                        if (p != me) nearest = Mathf.Min(nearest, Vector3.Distance(p.transform.position, r.At));
                    Debug.Log($"[Host] the cops' map shows a witness call: {UI.CopMarkers.Describe((Heat.Crime)r.Crime)} within {r.Radius:0} m of {r.At}, "
                        + $"{r.Until - now:0} s left; the robber is {nearest:0} m from it, {Vector3.Distance(me.transform.position, r.At):0} m from me");
                }
                yield return new WaitForSeconds(0.25f);
            }
        }

        static IEnumerator TrafficSide()
        {
            var pulling = new System.Collections.Generic.HashSet<AI.TrafficCar>();
            float end = Time.time + 180f, nextReport = 0f;
            while (Time.time < end)
            {
                foreach (var c in AI.TrafficCar.All)
                {
                    if (c.Mode != AI.TrafficMode.Driving) continue;
                    if (c.PullingOver && pulling.Add(c))
                    {
                        float d = float.MaxValue;
                        foreach (var s in Siren.All)
                            if (s.IsOn) d = Mathf.Min(d, Vector3.Distance(s.transform.position, c.transform.position));
                        Debug.Log($"[Host] a {c.Vehicle.Def.displayName} pulls over for a siren {d:0} m away, at {c.Vehicle.Motor.GroundSpeedKmh:0} km/h");
                    }
                    else if (!c.PullingOver && pulling.Remove(c))
                        Debug.Log($"[Host] the {c.Vehicle.Def.displayName} drives on ({c.Hold}, {c.OffLane:0.0} m off its lane)");
                }
                if (Time.time >= nextReport)
                {
                    nextReport = Time.time + 10f;
                    int driving = 0, far = 0, wrecked = 0, dented = 0, down = 0;
                    var holds = new int[8];
                    foreach (var c in AI.TrafficCar.All)
                    {
                        if (c.Mode == AI.TrafficMode.Wrecked) wrecked++;
                        if (c.Mode != AI.TrafficMode.Driving) continue;
                        driving++;
                        if (c.IsFar) far++;
                        holds[(int)c.Hold]++;
                        if (c.Vehicle.Health.Current < c.Vehicle.Health.Max) dented++;
                    }
                    foreach (var p in AI.Pedestrian.All)
                        if (p.IsDown) down++;
                    Debug.Log($"[Host] traffic: {driving} driving ({far} far), {wrecked} wrecked, {dented} dented; at a light {holds[(int)AI.TrafficHold.Light]}, "
                        + $"giving way {holds[(int)AI.TrafficHold.Yield]}, behind a car {holds[(int)AI.TrafficHold.Vehicle]}, for a person {holds[(int)AI.TrafficHold.Person]}, "
                        + $"for a siren {holds[(int)AI.TrafficHold.Siren]}; pedestrians down {down}");
                }
                yield return null;
            }
        }

        static IEnumerator CivilianSide(PlayerAvatar me)
        {
            PlayerAvatar cop = null;
            while (cop == null)
            {
                foreach (var avatar in PlayerAvatar.All) if (avatar != me) cop = avatar;
                yield return null;
            }
            while (Vector3.Distance(me.transform.position, cop.transform.position) > 12f) yield return null;
            yield return new WaitForSeconds(4f);
            me.Weapons.Equip(0);
            float start = Time.time;
            while (me.Heat.Level == 0 && Time.time - start < 6f) yield return null;
            Debug.Log($"[Host] gun out in front of the cop: heat {me.Heat.Level} after {Time.time - start:0.0} s; {AI.Pedestrian.All.Count} pedestrians, "
                + $"{FarCount()} in far mode");
            yield return new WaitForSeconds(3f);
            me.Weapons.Equip(-1);
            for (int i = 0; i < 6; i++)
            {
                yield return new WaitForSeconds(10f);
                Debug.Log($"[Host] {AI.Pedestrian.All.Count} pedestrians, {FarCount()} in far mode; budget {MoneyMath.Dollars(MatchManager.Instance.DepartmentBudget)}");
            }
        }

        static int FarCount()
        {
            int n = 0;
            foreach (var p in AI.Pedestrian.All) if (p.IsFar) n++;
            return n;
        }

        static IEnumerator GuardSide(PlayerAvatar me)
        {
            PlayerAvatar robber = null;
            while (robber == null)
            {
                foreach (var avatar in PlayerAvatar.All) if (avatar != me) robber = avatar;
                yield return null;
            }
            var wardrobe = FindAnyObjectByType<StealAndRun.Heat.Wardrobe>();
            var pool = robber.Match.Outfits;
            yield return new WaitForSeconds(1f);
            Debug.Log($"[Host] the robber, clean (heat {robber.Heat.Level}): in the {pool.NameOf(robber.Match.Outfit)}, drawn in it here={DevBot.WearsOwnOutfit(robber)}, "
                + $"name tag shown={robber.NameTagShown}");
            while (robber.Heat.Level == 0) yield return null;
            yield return null;
            Debug.Log($"[Host] the robber has heat {robber.Heat.Level}: in robber colours here={robber.Look == Look.Plain(TeamColors.Robbers)}, name tag shown={robber.NameTagShown}");
            int before = robber.Match.Outfit;
            Vector3 station = me.transform.position;
            Quaternion facing = me.transform.rotation;
            me.TeleportTo(wardrobe.Front + new Vector3(8f, 0.1f, 0f), Quaternion.Euler(0f, -90f, 0f));
            Debug.Log($"[Host] the robber has heat {robber.Heat.Level}: guarding the Safehouse wardrobe for 8 s");
            yield return new WaitForSeconds(8f);
            me.TeleportTo(station, facing);
            Debug.Log($"[Host] back at the Station: the robber's heat={robber.Heat.Level} spotted={robber.Heat.Spotted}");
            float start = Time.time;
            while (robber.Heat.Level > 0 && Time.time - start < 40f) yield return null;
            Debug.Log($"[Host] the robber's heat is {robber.Heat.Level} {Time.time - start:0.0} s after I left, spotted={robber.Heat.Spotted}");
            yield return new WaitForSeconds(0.5f);
            Debug.Log($"[Host] the robber went in wearing the {pool.NameOf(before)} and is now in the {pool.NameOf(robber.Match.Outfit)}: drawn in it here={DevBot.WearsOwnOutfit(robber)}, "
                + $"name tag shown={robber.NameTagShown}");
        }

        /// <summary>The host robber disguises itself and changes clothes while the bot's cop watches from its own machine.</summary>
        static IEnumerator DresserSide(PlayerAvatar me)
        {
            PlayerAvatar cop = null;
            while (cop == null)
            {
                foreach (var avatar in PlayerAvatar.All) if (avatar != me) cop = avatar;
                yield return null;
            }
            var pool = me.Match.Outfits;
            yield return new WaitForSeconds(0.5f);
            Debug.Log($"[Host] dealt the {pool.NameOf(me.Match.Outfit)} for this match: drawn in it on my own screen={DevBot.WearsOwnOutfit(me)}");

            while (Vector3.Distance(me.transform.position, cop.transform.position) > 12f) yield return null;
            yield return new WaitForSeconds(3f);
            me.Weapons.Equip(0);
            float start = Time.time;
            while (me.Heat.Level == 0 && Time.time - start < 6f) yield return null;
            Debug.Log($"[Host] gun out in front of the cop: heat {me.Heat.Level} after {Time.time - start:0.0} s");
            yield return new WaitForSeconds(1f);
            me.Weapons.Equip(-1);

            var wardrobe = FindAnyObjectByType<StealAndRun.Heat.Wardrobe>();
            while (Vector3.Distance(me.transform.position, cop.transform.position) < 30f) yield return null;
            me.TeleportTo(wardrobe.Front + Vector3.up * 0.1f, Quaternion.LookRotation(wardrobe.transform.position - wardrobe.Front));
            float deadline = Time.time + 40f;
            while ((me.Heat.Spotted || !ReferenceEquals(me.Interactor.Current, wardrobe)) && Time.time < deadline) yield return null;
            int worn = me.Match.Outfit, offered = me.Match.WardrobePick;
            wardrobe.Step(me, 1);
            wardrobe.Step(me, 1);
            int picked = me.Match.WardrobePick;
            Debug.Log($"[Host] at the wardrobe (spotted={me.Heat.Spotted}) in the {pool.NameOf(worn)}, offered the {pool.NameOf(offered)}; picked two on, the {pool.NameOf(picked)}: \"{wardrobe.Prompt(me)}\"");
            yield return new WaitForSeconds(0.5f);
            me.Interactor.Hold(wardrobe, true);
            deadline = Time.time + 6f;
            while (me.Heat.Level > 0 && Time.time < deadline) yield return null;
            me.Interactor.Hold(wardrobe, false);
            yield return null;
            Debug.Log($"[Host] changed: heat {me.Heat.Level}, now in the {pool.NameOf(me.Match.Outfit)} (picked the {pool.NameOf(picked)}), drawn in it on my own screen={DevBot.WearsOwnOutfit(me)}");

            // Once the cop has had a look at the new clothes, a pedestrian near it goes down.
            yield return new WaitForSeconds(6f);
            AI.Pedestrian victim = null;
            float best = float.MaxValue;
            foreach (var p in AI.Pedestrian.All)
            {
                float d = Vector3.Distance(p.transform.position, cop.transform.position);
                if (!p.IsDown && d < best) { best = d; victim = p; }
            }
            if (victim == null) yield break;
            int was = victim.Outfit, life = victim.Life;
            victim.TakeHit(10000f, AI.Pedestrian.NoOne, Vector3.up, out _);
            Debug.Log($"[Host] knocked down the pedestrian {best:0} m from the cop, in the {pool.NameOf(was)}: down={victim.IsDown}");
            deadline = Time.time + 40f;
            while (victim.Life == life && Time.time < deadline) yield return null;
            var counts = new int[pool.Count];
            foreach (var p in AI.Pedestrian.All) if (p.Outfit < counts.Length) counts[p.Outfit]++;
            Debug.Log($"[Host] it came back in the {pool.NameOf(victim.Outfit)}; wearers per outfit: {string.Join(", ", counts)}");
        }

        /// <summary>The host's cop busts the bot's robber, and the server lets it up only once it has it at the Safehouse.</summary>
        static IEnumerator CufferSide(PlayerAvatar me)
        {
            PlayerAvatar robber = null;
            while (robber == null)
            {
                foreach (var avatar in PlayerAvatar.All) if (avatar != me) robber = avatar;
                yield return null;
            }
            var pool = robber.Match.Outfits;
            var health = robber.Health;
            while (robber.Heat.Level == 0) yield return null;
            yield return new WaitForSeconds(1f);
            Debug.Log($"[Host] the robber has heat {robber.Heat.Level}: in robber colours here={robber.Look == Look.Plain(TeamColors.Robbers)}, in the {pool.NameOf(robber.Match.Outfit)} underneath");

            health.ApplyDamage(500f, me.OwnerClientId);
            while (!health.IsDowned) yield return null;
            Vector3 lying = robber.transform.position;
            me.TeleportTo(lying + new Vector3(1.2f, 0.1f, 0f), Quaternion.LookRotation(Vector3.left));
            yield return new WaitForSeconds(0.3f);
            me.Interactor.Hold(health, true);
            float deadline = Time.time + 8f;
            int phoningIn = 0;
            while (!health.IsBusted && Time.time < deadline)
            {
                phoningIn = PhoningIn(robber);
                yield return null;
            }
            me.Interactor.Hold(health, false);
            yield return null;
            Debug.Log($"[Host] cuffed it: busted={health.IsBusted}, heat {robber.Heat.Level}; here it lies in robber colours={robber.Look == Look.Plain(TeamColors.Robbers)}, "
                + $"name tag shown={robber.NameTagShown}; dealt the {pool.NameOf(robber.Match.Outfit)} for when it is back; "
                + $"{phoningIn} passers-by were phoning it in");

            MatchManager.Instance.SpawnFor(robber.Match, out Vector3 home, out _);
            float runOut = -1f, arrived = -1f, up = -1f;
            int frames = 0, inOutfitCuffed = 0, inOutfitAway = 0, highestHeat = 0, callsTaken = 0;
            var reports = Heat.HeatSystem.Instance.WitnessReports;
            int reportCount = reports.Count;
            float stillPhoning = Time.time + 1f; // every call about it should be dropped within a look or two
            int phoningAfter = 0;
            deadline = Time.time + 40f;
            while (Time.time < deadline)
            {
                bool there = Vector3.Distance(robber.transform.position, home) < 2f;
                bool inOutfit = robber.Look != Look.Plain(TeamColors.Robbers);
                frames++;
                highestHeat = Mathf.Max(highestHeat, robber.Heat.Level);
                if (reports.Count > reportCount) callsTaken += reports.Count - reportCount;
                reportCount = reports.Count;
                if (Time.time >= stillPhoning) phoningAfter = Mathf.Max(phoningAfter, PhoningIn(robber));
                if (inOutfit && health.IsBusted) inOutfitCuffed++;
                if (inOutfit && !there) inOutfitAway++;
                if (runOut < 0f && health.IsBusted && health.BustedSecondsLeft <= 0f) runOut = Time.time;
                if (arrived < 0f && there) arrived = Time.time;
                if (!health.IsBusted) { up = Time.time; break; }
                yield return null;
            }
            Debug.Log($"[Host] the bust ran out; {arrived - runOut:0.000} s later the server had the robber at its spawn point, and it got up {up - runOut:0.000} s after the run-out, "
                + $"{Vector3.Distance(robber.transform.position, home):0.00} m from it and {Vector3.Distance(robber.transform.position, lying):0} m from where it was caught. "
                + $"Drawn here in an outfit: {inOutfitCuffed} of {frames} frames while cuffed, {inOutfitAway} away from the Safehouse. "
                + $"While cuffed: highest heat {highestHeat}, {callsTaken} witness calls taken, at most {phoningAfter} passers-by phoning it in after the first second");
            yield return null;
            yield return null;
            Debug.Log($"[Host] up at the Safehouse in the {pool.NameOf(robber.Match.Outfit)}: drawn in it here={DevBot.WearsOwnOutfit(robber)}, name tag shown={robber.NameTagShown}, heat {robber.Heat.Level}");
            yield return new WaitForSeconds(5f);
            Debug.Log($"[Host] 5 s later: the robber's heat {robber.Heat.Level}, {PhoningIn(robber)} passers-by phoning it in");
        }

        /// <summary>How many pedestrians are on the phone about <paramref name="robber"/> (server).</summary>
        static int PhoningIn(PlayerAvatar robber)
        {
            int n = 0;
            foreach (var p in AI.Pedestrian.All) if (p.CallingAbout == robber.OwnerClientId) n++;
            return n;
        }

        // The police check (server): the darts and shots the AI officers have fired in the current stage.
        int _darts, _shots;

        /// <summary>Where the host waits during the police check: a far corner, out of the line of fire and well beyond the officers' sight of the robber.</summary>
        static readonly Vector3 PoliceCorner = new Vector3(90f, 0.1f, 90f);

        /// <summary>
        /// AI police on foot against the bot's robber, who stands still in the open (M8.1). The host turns robber too (dev
        /// only), so no human cop's eyes count, and waits in a far corner. For heat 1, 2 and 3 in turn an officer is put
        /// 15 m from the robber in plain view and the robber is given that heat; every second, what each officer and the
        /// robber are doing, until the bust or the stage's time; then a summary. Last, a bag is dropped in front of an
        /// officer until it is recovered. Ends Play, so the bot's log ends too.
        /// </summary>
        IEnumerator PoliceSide(PlayerAvatar me)
        {
            PlayerAvatar robber = null;
            while (robber == null)
            {
                foreach (var avatar in PlayerAvatar.All) if (avatar != me) robber = avatar;
                yield return null;
            }
            var match = MatchManager.Instance;
            me.Match.ServerSetTeam(Team.Robbers); // dev only: no human cop's eyes in this check
            me.TeleportTo(PoliceCorner, Quaternion.LookRotation(new Vector3(-PoliceCorner.x, 0f, -PoliceCorner.z)));
            yield return new WaitForSeconds(1f);
            if (AI.PoliceUnit.All.Count == 0)
            {
                Debug.Log("[Host] no AI officers this session: set dev.bot to \"police\" too (DevAutoHost keeps them away for any other check)");
                yield break;
            }
            // Something to take bail and the bust's share of the wallet from: as if the robber had sold a bag (dev only).
            match.ServerFenced(robber.Match, 10000);
            Debug.Log($"[Host] on the {me.Match.Team} myself now (dev), in the far corner {Flat(me.transform.position, DevBot.PoliceSpot):0} m from the robber's spot; "
                + $"{AI.PoliceUnit.All.Count} officers (m to the robber): {Officers(robber.transform.position, robber)}; "
                + $"seeded the Crew Take {MoneyMath.Dollars(match.CrewTake)} and the robber's wallet {MoneyMath.Dollars(robber.Match.Wallet)}");

            AI.PoliceUnit.Fired += OnOfficerFired;
            try
            {
                for (int level = 1; level <= 3 && robber != null; level++) yield return PoliceStage(robber, level);
                if (robber != null) yield return BagStage(robber);
            }
            finally
            {
                AI.PoliceUnit.Fired -= OnOfficerFired;
            }
            yield return new WaitForSeconds(2f);
            Debug.Log("[Host] the police check is done: ending Play, so the bot stops too");
            match.ServerSkipPhase();
        }

        void OnOfficerFired(AI.PoliceUnit officer, Vector3 muzzle)
        {
            if (officer != null && officer.Weapon == AI.PoliceWeapon.Taser) _darts++;
            else _shots++;
        }

        /// <summary>
        /// One stage of the police check: an officer 15 m from the robber in plain view, and the robber given
        /// <paramref name="level"/> heat. Logs every second until the bust or the stage's time, then a summary; after a
        /// bust, waits until the robber is up again.
        /// </summary>
        IEnumerator PoliceStage(PlayerAvatar robber, int level)
        {
            yield return WaitForRobberAtSpot(robber);
            if (robber == null) yield break;
            var match = MatchManager.Instance;
            var rules = match.Balance;
            var p = rules.police;
            var health = robber.Health;
            var officer = StageOfficer(robber, out Vector3 spot);
            if (officer == null)
            {
                Debug.Log($"[Host] heat {level}: no officer on its feet, or no spot 15 m from the robber from which one sees it; skipped");
                yield break;
            }
            Vector3 look = robber.transform.position - spot;
            look.y = 0f;
            officer.ServerTeleport(spot, Quaternion.LookRotation(look));
            Heat.HeatSystem.Instance.ServerSetLevel(robber, level, robber.transform.position);
            string force = level >= p.gunsFromHeat ? "guns" : level >= p.taserFromHeat ? "taser and tackle" : "watch";
            int take = match.CrewTake, wallet = robber.Match.Wallet, budget = match.DepartmentBudget, busts = robber.Match.TimesBusted, arrests = Arrests();
            Debug.Log($"[Host] heat {level} ({force}): {officer.OfficerName} put {Flat(spot, robber.transform.position):0.0} m from the robber in plain view; "
                + $"the robber's heat {robber.Heat.Level}");

            _darts = _shots = 0;
            float seconds = level >= p.taserFromHeat ? 25f : 20f;
            float start = Time.time, nextLog = start;
            float fired = -1f, stunnedAt = -1f, downedAt = -1f, cuffedAt = -1f, bustedAt = -1f, lowest = health.Current;
            float nearest = float.MaxValue, farthest = 0f;
            int stuns = 0, mostAfter = 0;
            bool wasStunned = false;
            string cuffedBy = "nobody";
            while (robber != null && Time.time - start < seconds)
            {
                float t = Time.time - start;
                if (fired < 0f && _darts + _shots > 0) fired = t;
                if (health.IsStunned && !wasStunned)
                {
                    stuns++;
                    if (stunnedAt < 0f) stunnedAt = t;
                }
                wasStunned = health.IsStunned;
                if (downedAt < 0f && health.IsDowned) downedAt = t;
                if (health.BeingCuffed)
                {
                    if (cuffedAt < 0f) cuffedAt = t;
                    var by = health.CuffingOfficer;
                    if (by != null) cuffedBy = by.OfficerName;
                }
                if (health.IsBusted)
                {
                    bustedAt = t;
                    break;
                }
                lowest = Mathf.Min(lowest, health.Current);

                // At watch heat: how many officers are after it, and how far the nearest of them keeps.
                int after = 0;
                float closest = float.MaxValue;
                foreach (var o in AI.PoliceUnit.All)
                {
                    if (o == null || o.State != AI.PoliceState.Pursue || o.Target != robber) continue;
                    after++;
                    closest = Mathf.Min(closest, Flat(o.transform.position, robber.transform.position));
                }
                mostAfter = Mathf.Max(mostAfter, after);
                if (after > 0 && t >= 5f)
                {
                    nearest = Mathf.Min(nearest, closest);
                    farthest = Mathf.Max(farthest, closest);
                }

                if (Time.time >= nextLog)
                {
                    nextLog += 1f;
                    Debug.Log($"[Host] heat {level} +{t:0} s: {Officers(robber.transform.position, robber)} | {RobberState(robber)}");
                }
                yield return null;
            }
            if (robber == null)
            {
                Debug.Log("[Host] the robber left; the police check stops");
                yield break;
            }

            string what = bustedAt >= 0f ? $"busted after {bustedAt:0.0} s, cuffed by {cuffedBy}" : $"not busted in {seconds:0} s";
            string follow = level >= p.taserFromHeat ? ""
                : $"; at most {mostAfter} officer(s) after it at once; from 5 s on the nearest of them kept "
                  + (nearest < float.MaxValue ? $"{nearest:0.0} to {farthest:0.0} m away" : "nowhere (none after it)")
                  + $" (follows at {p.followDistance:0} m, walks until {p.followDistance + p.followSlack:0} m)";
            Debug.Log($"[Host] heat {level} summary: {what}; {_darts} darts and {_shots} shots fired (the first after {Secs(fired)}); "
                + $"stunned {stuns} times (first after {Secs(stunnedAt)}), downed after {Secs(downedAt)}, cuffs on from {Secs(cuffedAt)}; lowest health {lowest:0}{follow}");
            if (bustedAt < 0f)
            {
                Heat.HeatSystem.Instance.ServerClear(robber);
                Debug.Log($"[Host] heat {level}: the robber's heat cleared for the next stage");
                yield break;
            }

            int bail = MoneyMath.Bail(level, rules.economy.bailPerHeat);
            Debug.Log($"[Host] heat {level} bust: Crew Take {MoneyMath.Dollars(take)} -> {MoneyMath.Dollars(match.CrewTake)} "
                + $"(bail {MoneyMath.Dollars(bail)}: expected {MoneyMath.Dollars(MoneyMath.TakeAfterBail(take, bail))}), wallet {MoneyMath.Dollars(wallet)} -> {MoneyMath.Dollars(robber.Match.Wallet)}, "
                + $"department budget {MoneyMath.Dollars(budget)} -> {MoneyMath.Dollars(match.DepartmentBudget)} (an AI arrest pays nothing), "
                + $"the robber's busts {busts} -> {robber.Match.TimesBusted}, player arrests {arrests} -> {Arrests()}; heat now {robber.Heat.Level}");
            yield return new WaitForSeconds(1f);
            if (robber == null) yield break;
            Debug.Log($"[Host] heat {level}, 1 s after the bust: {Officers(robber.transform.position, robber)}");
            float deadline = Time.time + rules.match.robberRespawnSeconds * 2f + 10f;
            while (robber != null && robber.Health.IsBusted && Time.time < deadline) yield return null;
            if (robber != null)
                Debug.Log($"[Host] the robber is up again {Time.time - start - bustedAt:0.0} s after the bust (busted={robber.Health.IsBusted}), "
                    + $"{Flat(robber.transform.position, DevBot.PoliceSpot):0} m from its spot, heat {robber.Heat.Level}");
        }

        /// <summary>The last part of the police check: a practice bag dropped in front of an officer, who recovers it for no pay.</summary>
        static IEnumerator BagStage(PlayerAvatar robber)
        {
            yield return WaitForRobberAtSpot(robber);
            if (robber == null) yield break;
            var match = MatchManager.Instance;
            LootBag bag = null;
            foreach (var b in LootBag.All)
                if (b != null && b.IsLoose && b.Source == null) { bag = b; break; }
            var officer = StageOfficer(robber, out Vector3 spot);
            if (bag == null || officer == null)
            {
                Debug.Log($"[Host] bag: a practice bag lying loose={bag != null}, an officer on its feet with a spot={officer != null}; skipped");
                yield break;
            }
            Vector3 toRobber = robber.transform.position - spot;
            toRobber.y = 0f;
            officer.ServerTeleport(spot, Quaternion.LookRotation(toRobber));
            Vector3 drop = spot + toRobber.normalized * 5f + Vector3.up * 0.4f;
            bag.ServerRelease(drop, Vector3.zero);
            var recovery = bag.GetComponent<BagRecovery>();
            string label = $"the {bag.Category} ${bag.Value:N0} bag";
            int take = match.CrewTake, budget = match.DepartmentBudget, recovered = Recovered();
            Debug.Log($"[Host] bag: dropped {label} 5 m in front of {officer.OfficerName}, {Flat(drop, robber.transform.position):0.0} m from the robber; "
                + $"a practice bag at home={bag.IsPracticeAtHome}");

            float start = Time.time, nextLog = start, heldAt = -1f;
            string by = "nobody";
            while (bag != null && bag.IsSpawned && Time.time - start < 30f)
            {
                if (recovery != null && recovery.Held)
                {
                    if (heldAt < 0f) heldAt = Time.time - start;
                    var o = recovery.Officer;
                    if (o != null) by = o.OfficerName;
                }
                if (Time.time >= nextLog)
                {
                    nextLog += 1f;
                    string progress = recovery != null && recovery.Held ? $"recovering {recovery.Progress * 100f:0}%" : "nobody recovering it";
                    Debug.Log($"[Host] bag +{Time.time - start:0} s: officers (m to the bag): {Officers(bag.transform.position, null)} | {label} loose={bag.IsLoose}, {progress}");
                }
                yield return null;
            }
            bool gone = bag == null || !bag.IsSpawned;
            Debug.Log("[Host] bag summary: "
                + (gone ? $"{label} recovered by {by} after {Time.time - start:0.0} s (recovering from {Secs(heldAt)})" : $"{label} still here after 30 s (recovering: {by})")
                + $"; department budget {MoneyMath.Dollars(budget)} -> {MoneyMath.Dollars(match.DepartmentBudget)}, Crew Take {MoneyMath.Dollars(take)} -> {MoneyMath.Dollars(match.CrewTake)}, "
                + $"cops' recoveries {recovered} -> {Recovered()} (an AI recovery pays nothing)");
            yield return new WaitForSeconds(1f);
            if (robber != null) Debug.Log($"[Host] bag, 1 s later: {Officers(robber.transform.position, robber)}");
        }

        /// <summary>Until the robber stands at its spot, up and clean (back from a bust, say), or a minute has gone; then a moment to settle.</summary>
        static IEnumerator WaitForRobberAtSpot(PlayerAvatar robber)
        {
            float deadline = Time.time + 60f;
            while (robber != null && Time.time < deadline
                   && !(Flat(robber.transform.position, DevBot.PoliceSpot) < 3f && robber.Health.CanAct && robber.Heat.Level == 0))
                yield return null;
            if (robber == null) yield break;
            if (Time.time >= deadline)
                Debug.Log($"[Host] the robber is not standing clean at its spot after 60 s ({Flat(robber.transform.position, DevBot.PoliceSpot):0} m from it, "
                    + $"heat {robber.Heat.Level}, busted={robber.Health.IsBusted}): going on anyway");
            yield return new WaitForSeconds(1.5f); // the server has the robber where it stands
        }

        /// <summary>
        /// The lowest-numbered officer on its feet, and a spot on the NavMesh 15 m from <paramref name="robber"/> (east
        /// first, then round) from which its eyes would see them.
        /// </summary>
        static AI.PoliceUnit StageOfficer(PlayerAvatar robber, out Vector3 spot)
        {
            spot = default;
            AI.PoliceUnit officer = null;
            foreach (var o in AI.PoliceUnit.All)
                if (o != null && o.CanAct && (officer == null || o.Index < officer.Index)) officer = o;
            if (officer == null) return null;
            var rules = MatchManager.Instance.Balance;
            float eye = rules.onFoot.standHeight * rules.combat.eyeHeightFraction;
            Vector3 at = robber.transform.position;
            for (int i = 0; i < 8; i++)
            {
                Vector3 away = Quaternion.Euler(0f, 90f + i * 45f, 0f) * Vector3.forward;
                if (!UnityEngine.AI.NavMesh.SamplePosition(at + away * 15f, out var hit, 1.5f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                if (!Heat.HeatSystem.LineOfSight(hit.position + Vector3.up * eye, robber, rules.heat.spotRange)) continue;
                spot = hit.position;
                return officer;
            }
            return null;
        }

        /// <summary>Each officer's job, weapon and flat distance to <paramref name="from"/> as the server has them; whether it sees <paramref name="robber"/>.</summary>
        static string Officers(Vector3 from, PlayerAvatar robber)
        {
            var rules = MatchManager.Instance.Balance;
            var parts = new System.Collections.Generic.List<string>();
            foreach (var o in AI.PoliceUnit.All)
            {
                if (o == null) continue;
                string flags = (robber != null && o.CanSee && Heat.HeatSystem.LineOfSight(o.EyePosition, robber, rules.heat.spotRange) ? ", sees it" : "")
                    + (o.IsKnocked ? ", knocked over" : "") + (o.IsFar ? ", far" : "") + (o.Health < rules.police.health ? $", health {o.Health:0}" : "");
                parts.Add($"{o.OfficerName} {o.State}/{o.Weapon} {Flat(o.transform.position, from):0.0} m{flags}");
            }
            return parts.Count > 0 ? string.Join("; ", parts) : "no officers";
        }

        static string RobberState(PlayerAvatar robber)
        {
            var h = robber.Health;
            string cuffed = "False";
            if (h.BeingCuffed)
            {
                var by = h.CuffingOfficer;
                cuffed = $"True ({h.HoldProgress * 100f:0}%, {(by != null ? by.OfficerName : "a player")})";
            }
            return $"the robber: health {h.Current:0}, stunned={h.IsStunned} downed={h.IsDowned} cuffed={cuffed} busted={h.IsBusted}, "
                + $"heat {robber.Heat.Level} spotted={robber.Heat.Spotted}";
        }

        static int Arrests()
        {
            int n = 0;
            foreach (var player in MatchPlayer.All) n += player.Arrests;
            return n;
        }

        static int Recovered()
        {
            int n = 0;
            foreach (var player in MatchPlayer.All) n += player.Recovered;
            return n;
        }

        static string Secs(float t) => t < 0f ? "never" : $"{t:0.0} s";

        static IEnumerator TargetSide(PlayerAvatar me)
        {
            PlayerAvatar cop = null;
            while (cop == null)
            {
                foreach (var avatar in PlayerAvatar.All) if (avatar != me) cop = avatar;
                yield return null;
            }
            var match = MatchManager.Instance;
            for (int lockNumber = 1; lockNumber <= 2; lockNumber++)
            {
                while (!cop.Weapons.IsLocked) yield return null;
                Debug.Log($"[Host] the cop's weapons are locked ({lockNumber}): my heat={me.Heat.Level} health={me.Health.Current:0}, budget {MoneyMath.Dollars(match.DepartmentBudget)}");
                while (cop.Weapons.IsLocked) yield return null;
            }

            me.Weapons.Equip(0);
            float start = Time.time;
            while (me.Heat.Level == 0 && Time.time - start < 6f) yield return null;
            Debug.Log($"[Host] gun out in front of the cop: heat {me.Heat.Level} after {Time.time - start:0.0} s");
            yield return new WaitForSeconds(8f);
            me.Weapons.Equip(-1);
            Debug.Log($"[Host] done: heat={me.Heat.Level} health={me.Health.Current:0}, budget {MoneyMath.Dollars(match.DepartmentBudget)}, cop locked={cop.Weapons.IsLocked}");
        }

        static IEnumerator RobberSide(PlayerAvatar me)
        {
            PlayerAvatar cop = null;
            while (cop == null)
            {
                foreach (var avatar in PlayerAvatar.All) if (avatar != me) cop = avatar;
                yield return null;
            }

            // 1. Clean and empty-handed with a cop close by: nothing to see.
            while (Vector3.Distance(me.transform.position, cop.transform.position) > 15f) yield return null;
            yield return new WaitForSeconds(4f);
            Debug.Log($"[Host] clean and empty-handed, a cop {Vector3.Distance(me.transform.position, cop.transform.position):0} m away for 4 s: heat={me.Heat.Level}");

            // 2. A gun out in front of the cop.
            me.Weapons.Equip(0);
            float start = Time.time;
            while (me.Heat.Level == 0 && Time.time - start < 6f) yield return null;
            Debug.Log($"[Host] gun out: heat {me.Heat.Level} after {Time.time - start:0.0} s, spotted={me.Heat.Spotted}");
            me.Weapons.Equip(-1);

            // 3. A bag in the sedan's trunk, and sit in the sedan.
            Vehicle car = null;
            foreach (var v in Vehicle.All) if (v.Def.id == "vehicle.sedan") car = v;
            LootBag bag = null;
            foreach (var b in LootBag.All) if (b.IsLoose && b.Source == null) bag = b;
            car.Trunk.ServerLoad(bag);
            me.TeleportTo(car.ExitPosition(0), Quaternion.identity);
            yield return new WaitForSeconds(0.5f);
            me.Interactor.Use(car);
            start = Time.time;
            while (me.CurrentVehicle != car && Time.time - start < 3f) yield return null;
            Debug.Log($"[Host] in the sedan={me.CurrentVehicle == car} with {car.Trunk.ContentsLine()}: heat={me.Heat.Level}");

            start = Time.time;
            while (me.Heat.Level < 3 && Time.time - start < 90f) yield return null;
            Debug.Log($"[Host] heat {me.Heat.Level} after {Time.time - start:0.0} s in the car");
        }

        static bool EveryoneReady()
        {
            if (PlayerAvatar.All.Count < 2) return false;
            foreach (var avatar in PlayerAvatar.All)
                if (!avatar.Match.Ready) return false;
            return true;
        }
#endif
    }
}

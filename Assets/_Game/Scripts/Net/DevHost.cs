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

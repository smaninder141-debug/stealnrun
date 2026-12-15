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
    ///           back to the Station (the bot's "clothes" mode)
    ///   civilian take the robbers and stand still, clean, until the cop has been close for 4 s; then take a gun
    ///           out for 3 s (the bot's "peds" mode)
    ///   target  take the robbers and stand still, clean, while the cop's weapons are locked twice for hurting
    ///           this robber; then take a gun out, so the cop may shoot (the bot's "roe" mode)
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
            bool robber = Mode == "robber" || Mode == "target" || Mode == "civilian";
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
            while (robber.Heat.Level == 0) yield return null;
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

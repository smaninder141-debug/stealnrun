using System.Collections;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Net
{
    /// <summary>
    /// Lets a gameplay scene be played directly from the editor (TECH §4). If no network session exists,
    /// it creates the NetworkManager and hosts; if the port is taken (a second editor instance from
    /// Multiplayer Play Mode), it joins the local host instead. A Play Mode bot (<see cref="DevBot.VirtualPlayerMode"/>)
    /// always joins, whichever editor starts first.
    /// </summary>
    public sealed class DevAutoHost : MonoBehaviour
    {
        [SerializeField] GameObject networkPrefab;

        /// <summary>
        /// Set by PlayMode tests for the whole test: the test decides what the session has (police, traffic, witnesses),
        /// so this editor's dev keys (<c>dev.host</c>, <c>dev.bot</c>), perhaps left from a manual check, change nothing.
        /// </summary>
        public static bool UnderTest;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        IEnumerator Start()
        {
            if (NetworkManager.Singleton != null) yield break; // arrived here through Boot

            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-bot") >= 0 || DevBot.VirtualPlayerMode != null)
                gameObject.AddComponent<DevBot>();

            Instantiate(networkPrefab);
            yield return null; // let ConnectionManager.Start run

            var connection = ConnectionManager.Instance;
            // A Multiplayer Play Mode bot is always the client: if it got here before the main editor, hosting
            // would swap the roles. The transport keeps trying to connect until the main editor hosts.
            if (DevBot.VirtualPlayerMode != null)
            {
                connection.StartClient("127.0.0.1");
                yield break;
            }
            // Only ever switches them off, and never under a PlayMode test, which sets the flag itself.
            if (!UnderTest && !DevPoliceAllowed())
            {
                StealAndRun.AI.PoliceSpawner.Enabled = false;
                Debug.Log("[Police] None this session: a dev check other than \"police\" or \"cruiser\" is set (dev.host, dev.bot or -bot)");
            }
            // The police check stages officers on foot: no cruiser then (GDD §9.3's cruisers have a check of their own).
            if (!UnderTest) StealAndRun.AI.PoliceSpawner.Cruisers = DevHost.Mode != "police";
            // The dev checks (dev.host, dev.bot) were written with every gun in hand, before the gun shop existed.
            if (!UnderTest) StealAndRun.Combat.WeaponHandler.AllWeaponsForDev =
                DevHost.Mode != null || !string.IsNullOrEmpty(PlayerPrefs.GetString("dev.bot", ""));
            // The police and cruiser checks stage the patrols alone: no dispatcher then (it has a check of its own).
            if (!UnderTest) StealAndRun.AI.PoliceDispatcher.Enabled = !DevCheckOfPatrols();
            if (connection.StartHost())
            {
                if (DevHost.Mode != null && !UnderTest) gameObject.AddComponent<DevHost>();
                yield break;
            }

            connection.Leave();
            while (connection.IsBusy) yield return null;
            connection.StartClient("127.0.0.1");
        }

        /// <summary>
        /// Whether this dev session may have AI police (GDD §9.3). Every bot check but "police" was written for a world in
        /// which only the host's cop has eyes, so a host mode (<see cref="DevHost.Mode"/>), a Play Mode bot mode (the
        /// PlayerPrefs key "dev.bot", which virtual players share with this editor) or this process's own "-bot" mode set
        /// to anything else keeps them away. A standalone dev client's "-bot" is in that client's command line, not the
        /// hosting editor's: set "dev.bot" to the same mode in the hosting editor (TECH §8).
        /// </summary>
        static bool DevPoliceAllowed()
        {
            if (!AllowsPolice(DevHost.Mode)) return false;
#if UNITY_EDITOR
            if (!AllowsPolice(PlayerPrefs.GetString("dev.bot", ""))) return false;
#endif
            string[] args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-bot");
            if (i < 0) return true;
            // As DevBot reads it: the word after "-bot", or its default mode.
            return AllowsPolice(i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : "drive");
        }

        /// <summary>No dev mode set, or the police checks' own.</summary>
        static bool AllowsPolice(string mode) => string.IsNullOrEmpty(mode) || mode == "police" || mode == "cruiser" || mode == "dispatch";

        static bool DevCheckOfPatrols()
        {
            string bot = PlayerPrefs.GetString("dev.bot", "");
            return DevHost.Mode == "police" || DevHost.Mode == "cruiser" || bot == "police" || bot == "cruiser";
        }
#endif
    }
}

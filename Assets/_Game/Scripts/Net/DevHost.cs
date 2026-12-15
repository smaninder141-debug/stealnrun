using System.Collections;
using StealAndRun.Match;
using StealAndRun.Player;
using UnityEngine;

namespace StealAndRun.Net
{
    /// <summary>
    /// Editor only: with the PlayerPrefs key "dev.host" set to "cop" in the main editor, the host plays the other
    /// side of a bot check (TECH §8) by itself: it takes the cops, readies, starts the match once another player is
    /// ready, and skips Prep. Then it just stands at the Station. This saves driving the host through the Unity MCP,
    /// which can attach to the second editor while a Play Mode Scenario runs.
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
            me.Match.RequestTeamRpc(Team.Cops);
            yield return new WaitForSeconds(0.5f);
            me.Match.RequestReadyRpc(true);
            Debug.Log("[Host] on the cops and ready; waiting for another player to ready up");

            while (!EveryoneReady()) yield return null;
            match.RequestStartRpc();
            while (match.Phase != MatchPhase.Prep) yield return null;
            yield return new WaitForSeconds(1f);
            match.ServerSkipPhase();
            Debug.Log($"[Host] started the match and skipped Prep: phase={match.Phase} me={me.Match.Team}");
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

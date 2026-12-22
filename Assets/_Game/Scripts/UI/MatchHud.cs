using StealAndRun.Match;
using StealAndRun.Player;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.UI
{
    /// <summary>
    /// Greybox match interface: the phase hint under the HUD's clock, the lobby panel (team, ready, start), the
    /// scoreboard and the results screen (GDD §11). The clock, Crew Take, heat and money are <see cref="GameHud"/>'s.
    /// Local presentation only. Tab opens and closes the panel.
    /// </summary>
    public sealed class MatchHud : MonoBehaviour
    {
        [SerializeField] MatchManager match;

        bool _open, _cursorFreed;
        GUIStyle _label, _cell, _title, _header;

        void OnDisable() => FreeCursor(false);

        void Update()
        {
            var me = PlayerAvatar.Local;
            if (me == null || !match.IsSpawned) { _open = false; return; }

            if (me.Input.enabled && me.Input.ScoreboardPressed) _open = !_open;
            // Only the lobby panel has buttons, so only it needs the mouse.
            FreeCursor(_open && match.Phase == MatchPhase.Lobby);
        }

        void FreeCursor(bool free)
        {
            if (free == _cursorFreed) return;
            _cursorFreed = free;
            var me = PlayerAvatar.Local;
            if (me != null && me.View.enabled) me.View.SetPanelOpen(free);
        }

        void OnGUI()
        {
            var me = PlayerAvatar.Local;
            if (me == null || !match.IsSpawned) return;

            _label ??= new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.UpperCenter };
            _cell ??= new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleLeft };
            _header ??= new GUIStyle(_cell) { fontStyle = FontStyle.Bold };
            _title ??= new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };

            float w = Screen.width;
            var phase = match.Phase;
            var team = me.Match.Team;

            // ---- what to do now, under the HUD's clock and Crew Take bar
            string hint;
            switch (phase)
            {
                case MatchPhase.Lobby:
                    hint = $"Warm-up · {TeamManager.ReadyCount()}/{MatchPlayer.All.Count} ready · Tab: team, ready, start";
                    break;
                case MatchPhase.Prep:
                    hint = team == Team.Cops ? "You start at the Station. Weapons are locked until the match begins."
                        : "You start at the Safehouse. Weapons are locked until the match begins.";
                    hint = match.TimeOfDay + " · " + hint;
                    break;
                case MatchPhase.Play:
                    hint = team == Team.Cops ? "Tase or down a robber, then hold E to cuff · Tab: scoreboard"
                        : "Rob, then sell the bags at a fence before the clock runs out · Tab: scoreboard";
                    break;
                default:
                    hint = "Back to the lobby in " + TeamMath.Clock(match.SecondsLeft);
                    break;
            }
            float top = Screen.height / 1080f * 108f; // below the clock and the bar (GameHud scales with the screen)
            Shadowed(new Rect(0, top, w, 24), hint, _label, Color.white);
            if (team != Team.None)
                Shadowed(new Rect(0, top + 22, w, 24), "You are with the " + TeamColors.Name(team).ToUpperInvariant(), _label, TeamColors.Of(team));

            if (_open || phase == MatchPhase.Results) DrawPanel(me, phase);
        }

        void DrawPanel(PlayerAvatar me, MatchPhase phase)
        {
            bool lobby = phase == MatchPhase.Lobby;
            var players = MatchPlayer.All;
            float width = 700f, row = 26f;
            float height = 70f + row * (players.Count + 1) + (lobby ? 90f : 16f);
            var area = new Rect((Screen.width - width) * 0.5f, 150f, width, height);

            var saved = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.75f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = saved;

            string title = lobby ? "Lobby" : phase == MatchPhase.Results ? "Results" : "Scoreboard";
            GUI.Label(new Rect(area.x, area.y + 8, width, 34), title, _title);

            float y = area.y + 50f;
            float x = area.x + 20f;
            string[] columns = lobby
                ? new[] { "Player", "Team", "Asked for", "Ready" }
                : new[] { "Player", "Team", "Arrests", "Busted", "Downs", "Fenced / recovered" };
            float[] offsets = lobby ? new[] { 0f, 190f, 300f, 430f } : new[] { 0f, 190f, 300f, 380f, 460f, 540f };
            for (int i = 0; i < columns.Length; i++) GUI.Label(new Rect(x + offsets[i], y, 180, row), columns[i], _header);
            y += row;

            foreach (var player in players)
            {
                string name = player.Avatar.PlayerName.Value.ToString();
                if (player.Avatar == me) name += " (you)";
                var colour = TeamColors.Of(player.Team);
                Cell(x + offsets[0], y, name, Color.white);
                Cell(x + offsets[1], y, TeamColors.Name(player.Team), colour);
                if (lobby)
                {
                    Cell(x + offsets[2], y, player.Wish == Team.None ? "Any" : TeamColors.Name(player.Wish), Color.white);
                    Cell(x + offsets[3], y, player.Ready ? "READY" : "…", player.Ready ? Color.green : Color.gray);
                }
                else
                {
                    Cell(x + offsets[2], y, player.Arrests.ToString(), Color.white);
                    Cell(x + offsets[3], y, player.TimesBusted.ToString(), Color.white);
                    Cell(x + offsets[4], y, player.Downs.ToString(), Color.white);
                    Cell(x + offsets[5], y, player.Team == Team.Cops ? $"{player.Recovered} bags" : "$" + player.Fenced.ToString("N0"), Color.white);
                }
                y += row;
            }

            if (!lobby) return;

            y += 12f;
            var mine = me.Match;
            if (GUI.Button(new Rect(x, y, 110, 30), "Robbers") && StealAndRun.Audio.Sfx.Click()) mine.RequestTeamRpc(Team.Robbers);
            if (GUI.Button(new Rect(x + 120, y, 110, 30), "Cops") && StealAndRun.Audio.Sfx.Click()) mine.RequestTeamRpc(Team.Cops);
            if (GUI.Button(new Rect(x + 240, y, 110, 30), "Any team") && StealAndRun.Audio.Sfx.Click()) mine.RequestTeamRpc(Team.None);
            if (GUI.Button(new Rect(x + 380, y, 140, 30), mine.Ready ? "Not ready" : "Ready") && StealAndRun.Audio.Sfx.Click()) mine.RequestReadyRpc(!mine.Ready);

            y += 40f;
            var network = NetworkManager.Singleton;
            if (network != null && network.IsHost)
            {
                GUI.enabled = match.CanStart;
                if (GUI.Button(new Rect(x, y, 500, 30), match.CanStart ? "Start match" : "Start match (waiting for everyone to be ready)") && StealAndRun.Audio.Sfx.Click())
                    match.RequestStartRpc();
                GUI.enabled = true;
            }
            else GUI.Label(new Rect(x, y, 500, 30), "The host starts the match when everyone is ready.", _cell);
        }

        void Cell(float x, float y, string text, Color colour)
        {
            var saved = GUI.color;
            GUI.color = colour;
            GUI.Label(new Rect(x, y, 200, 26), text, _cell);
            GUI.color = saved;
        }

        static void Shadowed(Rect rect, string text, GUIStyle style, Color colour)
        {
            var saved = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, style);
            GUI.color = colour;
            GUI.Label(rect, text, style);
            GUI.color = saved;
        }
    }
}

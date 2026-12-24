using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StealAndRun.Net
{
    /// <summary>
    /// The main menu, basic (GDD §11): Host · Join with code · Settings · Quit, and a direct-IP row for a LAN. While in a session,
    /// a small panel shows the join code (with copy) and, when the cursor is free, Leave. When a session that began
    /// here ends — you left, the host left, you were refused or the connection dropped — everyone comes back to this
    /// menu with a message saying why. Greybox (IMGUI) until the UI skin; lives on the NetworkManager object.
    /// </summary>
    public sealed class ConnectUI : MonoBehaviour
    {
        public const string MenuScene = "Boot";

        [Tooltip("Scene the host moves everyone to after starting. Empty = stay in the current scene.")]
        [SerializeField] string sceneOnHost = "";

        string _address = "127.0.0.1";
        string _code = "";
        string _message = "";
        bool _settingsOpen;  // the Settings section is showing (menu or in-session panel)
        bool _fromMenu;      // the current session was started from this menu (not by a dev tool or a test)
        bool _wasOnline;
        bool _loadWhenHosting;
        bool _leftOnPurpose;   // this player pressed Leave // load the game scene as soon as this machine is the server
        ConnectionManager _connection;
        SessionService _sessions;
        GUIStyle _title, _big, _note;

        void Start()
        {
            _connection = GetComponent<ConnectionManager>();
            _sessions = GetComponent<SessionService>();
        }

        void Update()
        {
            if (_connection == null) return;
            bool online = _connection.IsOnline;
            var network = NetworkManager.Singleton;
            if (_loadWhenHosting && network != null && network.IsServer && network.IsListening)
            {
                _loadWhenHosting = false;
                if (!string.IsNullOrEmpty(sceneOnHost)) _connection.LoadScene(sceneOnHost);
            }
            if (_wasOnline && !online && !_connection.IsBusy) SessionEnded();
            _wasOnline = online;
        }

        /// <summary>Back to the menu with the reason, if the session began here.</summary>
        void SessionEnded()
        {
            if (!_fromMenu) return;
            _fromMenu = false;
            _loadWhenHosting = false;
            string status = _connection.Status;
            _message = _leftOnPurpose ? "You left the session."
                : status == "Disconnected" ? "The host ended the session."
                : status;
            _leftOnPurpose = false;
            if (_sessions != null) _sessions.Forget();
            if (SceneManager.GetActiveScene().name != MenuScene) SceneManager.LoadScene(MenuScene);
        }

        // Each starts a session and returns at once; Update loads the game when hosting begins, and the menu shows
        // the connection's status (or why it failed) meanwhile.
        void HostOnline()
        {
            Begin(true);
            _ = _sessions.HostOnline();
        }

        void JoinOnline()
        {
            Begin(false);
            _ = _sessions.JoinOnline(_code);
        }

        void HostLan()
        {
            Begin(true);
            _connection.StartHost();
        }

        void JoinLan()
        {
            Begin(false);
            _connection.StartClient(_address);
        }

        void Begin(bool host)
        {
            _fromMenu = true;
            _leftOnPurpose = false;
            _loadWhenHosting = host;
            _message = "";
        }

        void Leave()
        {
            _leftOnPurpose = true;
            if (_sessions != null && _sessions.Code.Length > 0) _sessions.Leave();
            else _connection.Leave();
        }

        void OnGUI()
        {
            if (_connection == null) return;
            if (_connection.IsOnline) InSession();
            else Menu();
        }

        void Styles()
        {
            if (_title != null) return;
            _title = new GUIStyle(GUI.skin.label) { fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Overflow };
            _big = new GUIStyle(GUI.skin.button) { fontSize = 22, fixedHeight = 48 };
            _note = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        }

        void Menu()
        {
            Styles();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            bool busy = _connection.IsBusy || (_sessions != null && _sessions.Busy);
            float w = 420f;
            GUILayout.BeginArea(new Rect((Screen.width - w) * 0.5f, Screen.height * 0.18f, w, Screen.height * 0.8f));
            GUILayout.Label("STEAL AND RUN", _title, GUILayout.Height(80f));
            GUILayout.Space(20f);
            GUI.enabled = !busy;
            if (_sessions != null)
            {
                if (GUILayout.Button("Host", _big) && StealAndRun.Audio.Sfx.Click()) HostOnline();
                GUILayout.Space(8f);
                GUILayout.BeginHorizontal();
                _code = GUILayout.TextField(_code, 12, new GUIStyle(GUI.skin.textField) { fontSize = 22, fixedHeight = 48, alignment = TextAnchor.MiddleCenter }, GUILayout.Width(200f));
                if (GUILayout.Button("Join with code", _big) && StealAndRun.Audio.Sfx.Click()) JoinOnline();
                GUILayout.EndHorizontal();
                GUILayout.Space(8f);
            }
            if (GUILayout.Button("Settings", _big) && StealAndRun.Audio.Sfx.Click()) _settingsOpen = !_settingsOpen;
            if (_settingsOpen)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GameSettings.DrawSliders();
                GUILayout.EndVertical();
            }
            GUILayout.Space(8f);
            if (GUILayout.Button("Quit", _big) && StealAndRun.Audio.Sfx.Click()) Application.Quit();
            GUILayout.Space(24f);
            GUILayout.Label("Same network (LAN):");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Host LAN", GUILayout.Width(100f)) && StealAndRun.Audio.Sfx.Click()) HostLan();
            _address = GUILayout.TextField(_address, GUILayout.Width(180f));
            if (GUILayout.Button("Join IP") && StealAndRun.Audio.Sfx.Click()) JoinLan();
            GUILayout.EndHorizontal();
            GUI.enabled = true;
            GUILayout.Space(16f);
            string status = _connection.Status;
            string line = busy || _message.Length == 0 ? (status == "Offline" ? "" : status) : _message;
            if (!string.IsNullOrEmpty(line)) GUILayout.Label(line, _note);
            GUILayout.EndArea();
        }

        void InSession()
        {
            var network = NetworkManager.Singleton;
            string code = _sessions != null ? _sessions.Code : "";
            bool free = Cursor.lockState != CursorLockMode.Locked;
            if (!free) _settingsOpen = false;
            float height = 46 + (code.Length > 0 ? 26 : 0) + (free ? 52 : 0) + (_settingsOpen ? GameSettings.PanelHeight : 0);
            GUILayout.BeginArea(new Rect(12, 12, 300, height), GUI.skin.box);
            GUILayout.Label(_connection.Status);
            if (code.Length > 0 && GUILayout.Button($"Code {code} · copy") && StealAndRun.Audio.Sfx.Click()) GUIUtility.systemCopyBuffer = code;
            if (free && GUILayout.Button(_settingsOpen ? "Close settings" : "Settings") && StealAndRun.Audio.Sfx.Click()) _settingsOpen = !_settingsOpen;
            if (_settingsOpen) GameSettings.DrawSliders();
            if (free && GUILayout.Button(network != null && network.IsHost ? "Leave (ends the session)" : "Leave") && StealAndRun.Audio.Sfx.Click()) Leave();
            GUILayout.EndArea();
        }
    }
}

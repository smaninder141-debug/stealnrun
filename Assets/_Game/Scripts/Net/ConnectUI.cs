using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Net
{
    /// <summary>
    /// Connect panel: host online (a join code over Relay) or join with a code; host or join by IP on a LAN or for
    /// development; leave. Replaced by the real main menu in M12.2.
    /// </summary>
    public sealed class ConnectUI : MonoBehaviour
    {
        [Tooltip("Scene the host moves everyone to after starting. Empty = stay in the current scene.")]
        [SerializeField] string sceneOnHost = "";

        string _address = "127.0.0.1";
        string _code = "";
        ConnectionManager _connection;
        SessionService _sessions;

        void Start()
        {
            _connection = GetComponent<ConnectionManager>();
            _sessions = GetComponent<SessionService>();
        }

        async void HostOnline()
        {
            if (await _sessions.HostOnline() && !string.IsNullOrEmpty(sceneOnHost))
                _connection.LoadScene(sceneOnHost);
        }

        void OnGUI()
        {
            if (_connection == null) return;
            var network = NetworkManager.Singleton;
            bool online = _connection.IsOnline;

            string code = _sessions != null ? _sessions.Code : "";
            GUILayout.BeginArea(new Rect(12, 12, 300, online ? (code.Length > 0 ? 100 : 70) : 220), GUI.skin.box);
            GUILayout.Label("Steal and Run — network");
            GUILayout.Label(_connection.Status);

            if (!online)
            {
                GUI.enabled = !_connection.IsBusy && (_sessions == null || !_sessions.Busy);
                if (_sessions != null)
                {
                    if (GUILayout.Button("Host online (join code)")) HostOnline();
                    GUILayout.BeginHorizontal();
                    _code = GUILayout.TextField(_code, 12, GUILayout.Width(180));
                    if (GUILayout.Button("Join code")) _ = _sessions.JoinOnline(_code);
                    GUILayout.EndHorizontal();
                    GUILayout.Label("LAN / development:");
                }
                if (GUILayout.Button("Host"))
                {
                    if (_connection.StartHost() && !string.IsNullOrEmpty(sceneOnHost))
                        _connection.LoadScene(sceneOnHost);
                }
                GUILayout.BeginHorizontal();
                _address = GUILayout.TextField(_address, GUILayout.Width(180));
                if (GUILayout.Button("Join")) _connection.StartClient(_address);
                GUILayout.EndHorizontal();
                GUI.enabled = true;
            }
            else
            {
                if (code.Length > 0 && GUILayout.Button($"Code {code} · copy")) GUIUtility.systemCopyBuffer = code;
                if (Cursor.lockState != CursorLockMode.Locked)
                {
                    string role = network != null && network.IsHost ? "Leave (ends match)" : "Leave";
                    if (GUILayout.Button(role))
                    {
                        if (code.Length > 0) _sessions.Leave();
                        else _connection.Leave();
                    }
                }
            }
            GUILayout.EndArea();
        }
    }
}

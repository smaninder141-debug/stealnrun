using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Net
{
    /// <summary>
    /// Developer connect panel (host / join by IP / leave). Replaced by the real main menu and lobby in
    /// milestones 4 and 12.
    /// </summary>
    public sealed class ConnectUI : MonoBehaviour
    {
        [Tooltip("Scene the host moves everyone to after starting. Empty = stay in the current scene.")]
        [SerializeField] string sceneOnHost = "";

        string _address = "127.0.0.1";
        ConnectionManager _connection;

        void Start() => _connection = GetComponent<ConnectionManager>();

        void OnGUI()
        {
            if (_connection == null) return;
            var network = NetworkManager.Singleton;
            bool online = _connection.IsOnline;

            GUILayout.BeginArea(new Rect(12, 12, 300, online ? 70 : 150), GUI.skin.box);
            GUILayout.Label("Steal and Run — dev network");
            GUILayout.Label(_connection.Status);

            if (!online)
            {
                GUI.enabled = !_connection.IsBusy;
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
            else if (Cursor.lockState != CursorLockMode.Locked)
            {
                string role = network != null && network.IsHost ? "Leave (ends match)" : "Leave";
                if (GUILayout.Button(role)) _connection.Leave();
            }
            GUILayout.EndArea();
        }
    }
}

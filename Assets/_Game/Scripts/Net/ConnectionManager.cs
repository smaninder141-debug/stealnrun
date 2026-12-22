using System;
using StealAndRun.Match;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StealAndRun.Net
{
    /// <summary>
    /// Starts and stops network sessions. Lives on the NetworkManager object.
    /// Direct IP (LAN and development) here; online sessions with a join code go through <see cref="SessionService"/>.
    /// </summary>
    [RequireComponent(typeof(NetworkManager), typeof(UnityTransport))]
    public sealed class ConnectionManager : MonoBehaviour
    {
        [SerializeField] Balance balance;
        [Tooltip("Spawned once per session by the server: owns the match state.")]
        [SerializeField] NetworkObject matchPrefab;

        NetworkManager _network;
        UnityTransport _transport;

        public static ConnectionManager Instance { get; private set; }
        public string Status { get; private set; } = "Offline";
        public event Action StatusChanged;

        public bool IsOnline => _network != null && (_network.IsListening || _network.IsConnectedClient);
        public bool IsBusy => _network != null && _network.ShutdownInProgress;
        public ushort Port => DevPortOverride() ?? balance.network.port;

        /// <summary>
        /// Development only: "-port N" on the command line, or the PlayerPrefs key "dev.port" in the
        /// editor, moves the session to another port (for example when a crashed session left 7777 busy).
        /// </summary>
        static ushort? DevPortOverride()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-port");
            if (i >= 0 && i + 1 < args.Length && ushort.TryParse(args[i + 1], out ushort fromArgs)) return fromArgs;
            int fromPrefs = PlayerPrefs.GetInt("dev.port", 0);
            if (fromPrefs > 0 && fromPrefs <= ushort.MaxValue) return (ushort)fromPrefs;
#endif
            return null;
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _network = GetComponent<NetworkManager>();
            _transport = GetComponent<UnityTransport>();
            _transport.DisconnectTimeoutMS = Mathf.RoundToInt(balance.network.disconnectTimeoutSeconds * 1000f);
            _transport.MaxPacketQueueSize = balance.network.packetQueueSize;
        }

        void Start()
        {
            if (Instance != this) return;
            _network.ConnectionApprovalCallback = Approve;
            _network.OnClientConnectedCallback += OnClientConnected;
            _network.OnClientDisconnectCallback += OnClientDisconnected;
            _network.OnTransportFailure += OnTransportFailure;
            _network.OnServerStarted += OnServerStarted;
        }

        void OnServerStarted()
        {
            if (matchPrefab == null || MatchManager.Instance != null) return;
            // Not tied to a scene: it lives as long as the session.
            Instantiate(matchPrefab).Spawn(false);
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            if (_network == null) return;
            _network.OnClientConnectedCallback -= OnClientConnected;
            _network.OnClientDisconnectCallback -= OnClientDisconnected;
            _network.OnTransportFailure -= OnTransportFailure;
            _network.OnServerStarted -= OnServerStarted;
        }

        public bool StartHost()
        {
            if (IsOnline || IsBusy) return false;
            _transport.SetConnectionData("127.0.0.1", Port, "0.0.0.0");
            bool ok = _network.StartHost();
            SetStatus(ok ? $"Hosting on port {Port}" : "Could not host (is the port in use?)");
            return ok;
        }

        public bool StartClient(string address)
        {
            if (IsOnline || IsBusy) return false;
            if (string.IsNullOrWhiteSpace(address)) address = "127.0.0.1";
            _transport.SetConnectionData(address.Trim(), Port);
            bool ok = _network.StartClient();
            SetStatus(ok ? $"Joining {address}..." : "Could not start client");
            return ok;
        }

        public void Leave()
        {
            if (_network == null) return;
            _network.Shutdown();
            SetStatus("Offline");
        }

        /// <summary>Server only: moves every connected player to another scene.</summary>
        public void LoadScene(string sceneName)
        {
            if (!_network.IsServer) return;
            var status = _network.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
            if (status != SceneEventProgressStatus.Started)
                Debug.LogWarning($"[Net] Could not load scene '{sceneName}': {status}");
        }

        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            bool full = _network.ConnectedClientsIds.Count >= balance.network.maxPlayers;
            // Joining is for the lobby only (TECH §2.4).
            bool running = MatchManager.Instance != null && MatchManager.Instance.Phase != MatchPhase.Lobby;
            response.Approved = !full && !running;
            response.CreatePlayerObject = response.Approved;
            response.Reason = full ? "The match is full." : running ? "A match is in progress. Try again when it ends." : null;
            response.Pending = false;
        }

        void OnClientConnected(ulong clientId)
        {
            if (_network.IsServer) SetStatus($"Hosting on port {Port} — {_network.ConnectedClientsIds.Count} player(s)");
            else if (clientId == _network.LocalClientId) SetStatus("Connected");
        }

        void OnClientDisconnected(ulong clientId)
        {
            if (_network.IsServer)
            {
                // Called before the id is removed from the list - and also for someone who was refused
                // and never got onto it.
                int remaining = 0;
                foreach (ulong id in _network.ConnectedClientsIds)
                    if (id != clientId || clientId == _network.LocalClientId) remaining++;
                SetStatus($"Hosting on port {Port} — {remaining} player(s)");
                return;
            }
            string reason = _network.DisconnectReason;
            SetStatus(string.IsNullOrEmpty(reason) ? "Disconnected" : $"Disconnected: {reason}");
            Debug.Log("[Net] " + Status);
        }

        void OnTransportFailure() => SetStatus("Connection lost");

        internal void SetStatus(string status)
        {
            Status = status;
            StatusChanged?.Invoke();
        }
    }
}

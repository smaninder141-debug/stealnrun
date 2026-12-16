using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>
    /// Server: puts <c>police.footUnits</c> AI officers on foot (GDD §9.3) on the Station points once the server is
    /// listening. They stay all session; at Prep and Lobby (<see cref="ServerRespawnAll"/>) they are back at their points,
    /// whole and patrolling. Until the dispatcher (M8.3) the number is fixed.
    /// </summary>
    public sealed class PoliceSpawner : MonoBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] PoliceUnit prefab;
        [Tooltip("Station points the AI officers start from and come back to (children of the spawner).")]
        [SerializeField] Transform[] points;

        /// <summary>PlayMode tests and dev modes that are not about AI police switch it off before the scene loads.</summary>
        public static bool Enabled = true;

        public static PoliceSpawner Instance { get; private set; }

        readonly List<PoliceUnit> _units = new List<PoliceUnit>();
        bool _spawned;

        /// <summary>Server: the officers this spawner put in the world.</summary>
        public IReadOnlyList<PoliceUnit> Units => _units;

        void OnEnable() => Instance = this;
        void OnDisable() { if (Instance == this) Instance = null; }

        void Update()
        {
            var network = NetworkManager.Singleton;
            bool serverRunning = network != null && network.IsServer && network.IsListening && !network.ShutdownInProgress;
            if (!serverRunning)
            {
                _spawned = false;
                _units.Clear();
                return;
            }
            if (!Enabled || _spawned || balance == null || prefab == null || points == null || points.Length == 0) return;
            _spawned = true;
            SpawnAll();
        }

        void SpawnAll()
        {
            int count = balance.police.footUnits;
            for (int i = 0; i < count; i++)
            {
                var point = points[i % points.Length];
                if (point == null) continue;
                var unit = Instantiate(prefab, point.position, point.rotation);
                unit.ServerPlace(i, point.position, point.rotation);
                unit.NetworkObject.Spawn(true);
                _units.Add(unit);
            }
            Debug.Log($"[Police] {_units.Count} officer(s) on foot at the Station");
        }

        /// <summary>Server, match reset (Prep, Lobby): every officer whole at its Station point, patrolling.</summary>
        public void ServerRespawnAll()
        {
            var network = NetworkManager.Singleton;
            if (network == null || !network.IsServer) return;
            _units.RemoveAll(u => u == null || !u.IsSpawned);
            foreach (var unit in _units) unit.ServerReset();
        }
    }
}

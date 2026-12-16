using System.Collections.Generic;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>
    /// Server: puts <c>police.footUnits</c> AI officers on foot (GDD §9.3) on the Station points once the server is
    /// listening, and <c>police.cruiserUnits</c> more in their own cruisers, on the road nearest the Station, one behind
    /// the other. They stay all session; at Prep and Lobby (<see cref="ServerRespawnAll"/>) they are back at the Station,
    /// whole and patrolling, the cruisers too (made again: the vehicle spawner clears every car first). Until the
    /// dispatcher (M8.3) the numbers are fixed.
    /// </summary>
    public sealed class PoliceSpawner : MonoBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] PoliceUnit prefab;
        [Tooltip("Station points the AI officers start from and come back to (children of the spawner).")]
        [SerializeField] Transform[] points;
        [Tooltip("The AI officers' cruiser (a police car prefab with a PoliceCruiser).")]
        [SerializeField] PoliceCruiser cruiserPrefab;

        // Cruisers stand this far apart on the Station road (m).
        const float CruiserSpacing = 9f;

        /// <summary>PlayMode tests and dev modes that are not about AI police switch it off before the scene loads.</summary>
        public static bool Enabled = true;
        /// <summary>PlayMode tests of officers on foot switch the cruisers off before the scene loads.</summary>
        public static bool Cruisers = true;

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
            int onFoot = _units.Count;
            int cruisers = cruiserPrefab != null && Cruisers ? balance.police.cruiserUnits : 0;
            if (Cruisers && balance.police.cruiserUnits > 0 && cruiserPrefab == null) Debug.LogError("[Police] no cruiser prefab: no officers in cruisers");
            for (int i = 0; i < cruisers; i++)
            {
                var point = points[(count + i) % points.Length];
                if (point == null) continue;
                var unit = Instantiate(prefab, point.position, point.rotation);
                unit.ServerPlace(count + i, point.position, point.rotation);
                unit.NetworkObject.Spawn(true);
                _units.Add(unit);
                unit.ServerGiveCruiser(this, i);
            }
            Debug.Log($"[Police] {onFoot} officer(s) on foot and {_units.Count - onFoot} in cruisers at the Station");
        }

        /// <summary>
        /// Server: where cruiser <paramref name="slot"/> stands at the Station (GDD §9.3): on the road lane nearest the
        /// first Station point, going its way, one car length and a gap behind the one before.
        /// </summary>
        public bool CruiserPlace(int slot, out int link, out float along)
        {
            link = -1;
            along = 0f;
            var graph = LaneGraph.Instance;
            if (graph == null || points == null || points.Length == 0 || points[0] == null) return false;
            if (!graph.NearestOnRoad(points[0].position, out link, out along, out _)) return false;
            along = Mathf.Clamp(along - slot * CruiserSpacing, 3f, Mathf.Max(3f, graph.Length(link) - 3f));
            return true;
        }

        /// <summary>
        /// Server: officer <paramref name="unit"/>'s cruiser at its Station place, <paramref name="old"/> if it can still
        /// drive, else a new one (a burned one is cleared away first).
        /// </summary>
        public PoliceCruiser ServerCruiserFor(PoliceUnit unit, int slot, PoliceCruiser old)
        {
            if (!CruiserPlace(slot, out int link, out float along)) return old;
            if (old != null && old.IsSpawned && !old.Wrecked)
            {
                old.ServerPlaceOn(link, along);
                return old;
            }
            if (old != null && old.IsSpawned) old.NetworkObject.Despawn(true);
            if (cruiserPrefab == null) return null;
            var graph = LaneGraph.Instance;
            Vector3 at = graph.PointOn(link, along) + Vector3.up * 0.6f;
            var car = Instantiate(cruiserPrefab, at, Quaternion.LookRotation(graph.Direction(link)));
            car.NetworkObject.Spawn(true);
            car.ServerClaim(unit, link, along);
            return car;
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

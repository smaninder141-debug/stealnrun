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
    /// whole and patrolling, the cruisers too (made again: the vehicle spawner clears every car first). These are the
    /// patrols; the <see cref="PoliceDispatcher"/> adds and removes units on top of them by the heat.
    /// </summary>
    public sealed class PoliceSpawner : MonoBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] PoliceUnit prefab;
        [Tooltip("Station points the AI officers start from and come back to (children of the spawner).")]
        [SerializeField] Transform[] points;
        [Tooltip("The AI officers' cruiser (a police car prefab with a PoliceCruiser).")]
        [SerializeField] PoliceCruiser cruiserPrefab;

        // Cruisers stand this far apart on the Station road (m); a place is free with no car this near it (m); places tried.
        const float CruiserSpacing = 9f, PlaceClearance = 7f;
        const int CruiserPlaces = 12;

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
            if (!FreeCruiserPlace(slot, old, out int link, out float along)) return old;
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

        /// <summary>
        /// Server: a place on the Station road with no car on it: place <paramref name="preferred"/> if it is free, else
        /// the next free one. <paramref name="self"/>'s own car does not count (it is about to be moved there).
        /// </summary>
        public bool FreeCruiserPlace(int preferred, PoliceCruiser self, out int link, out float along)
        {
            link = -1;
            along = 0f;
            var graph = LaneGraph.Instance;
            if (graph == null) return false;
            for (int k = 0; k < CruiserPlaces; k++)
            {
                int slot = (Mathf.Max(0, preferred) + k) % CruiserPlaces;
                if (!CruiserPlace(slot, out link, out along)) return false;
                Vector3 at = graph.PointOn(link, along);
                bool free = true;
                foreach (var car in Vehicle.All)
                {
                    if (car == null || !car.IsSpawned || (self != null && car == self.Vehicle)) continue;
                    if (PoliceMath.Flat(car.transform.position, at) < PlaceClearance) { free = false; break; }
                }
                if (free) return true;
            }
            return false;
        }

        // ------------------------------------------------------------ the dispatcher's units (GDD §9.3)

        /// <summary>The lowest officer number nobody has.</summary>
        int FreeIndex()
        {
            for (int i = 0; ; i++)
            {
                bool used = false;
                foreach (var u in _units)
                    if (u != null && u.Index == i) { used = true; break; }
                if (!used) return i;
            }
        }

        PoliceUnit Add(Vector3 position, Quaternion rotation)
        {
            int index = FreeIndex();
            var unit = Instantiate(prefab, position, rotation);
            unit.ServerPlace(index, position, rotation);
            unit.NetworkObject.Spawn(true);
            _units.Add(unit);
            return unit;
        }

        /// <summary>
        /// Server: one more officer from the Station, at the wheel of a cruiser on the Station road (on foot when
        /// cruisers are off). Null when the road by the Station has no free place yet.
        /// </summary>
        internal PoliceUnit ServerAddCruiserUnit()
        {
            if (!_spawned || prefab == null || points == null || points.Length == 0) return null;
            bool byCar = Cruisers && cruiserPrefab != null;
            if (byCar && !FreeCruiserPlace(0, null, out _, out _)) return null;
            var point = points[_units.Count % points.Length];
            var unit = Add(point.position, point.rotation);
            if (byCar) unit.ServerGiveCruiser(this, 0);
            return unit;
        }

        /// <summary>
        /// Server: one more officer standing at <paramref name="post"/> facing <paramref name="look"/>, its cruiser
        /// parked at <paramref name="carAt"/> (a roadblock, GDD §9.3). Null without a cruiser prefab or a road there.
        /// </summary>
        internal PoliceUnit ServerAddRoadblockUnit(Vector3 carAt, Quaternion carFacing, Vector3 post, Vector3 look)
        {
            var graph = LaneGraph.Instance;
            if (!_spawned || prefab == null || cruiserPrefab == null || graph == null) return null;
            if (!graph.NearestOnRoad(carAt, out int link, out float along, out _)) return null;
            if (UnityEngine.AI.NavMesh.SamplePosition(post, out var hit, 4f, UnityEngine.AI.NavMesh.AllAreas)) post = hit.position;
            Vector3 flat = look - post;
            flat.y = 0f;
            var facing = flat.sqrMagnitude > 0.01f ? Quaternion.LookRotation(flat) : carFacing;
            var unit = Add(post, facing);
            var car = Instantiate(cruiserPrefab, carAt + Vector3.up * 0.6f, carFacing);
            car.NetworkObject.Spawn(true);
            car.ServerClaimParked(unit, link, along, carAt, carFacing);
            unit.ServerTakeCar(this, car);
            unit.ServerPost(post, look);
            return unit;
        }

        /// <summary>Server: this officer and its cruiser leave the world.</summary>
        internal void ServerRemove(PoliceUnit unit)
        {
            _units.Remove(unit);
            if (unit == null || !unit.IsSpawned) return;
            var car = unit.Cruiser;
            if (car != null && car.IsSpawned) car.NetworkObject.Despawn(true);
            unit.NetworkObject.Despawn(true);
        }

        /// <summary>Server, match reset (Prep, Lobby): every officer whole at its Station point, patrolling.</summary>
        public void ServerRespawnAll()
        {
            var network = NetworkManager.Singleton;
            if (network == null || !network.IsServer) return;
            // The units the dispatcher sent go first: only the patrols start a match.
            if (PoliceDispatcher.Instance != null) PoliceDispatcher.Instance.ServerStandDown();
            _units.RemoveAll(u => u == null || !u.IsSpawned);
            foreach (var unit in _units) unit.ServerReset();
        }
    }
}

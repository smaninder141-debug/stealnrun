using System;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Vehicles
{
    /// <summary>Server: puts the scene's parked cars into the world when a session starts.</summary>
    public sealed class VehicleSpawner : MonoBehaviour
    {
        [Serializable]
        public struct Entry
        {
            public GameObject prefab;
            public Transform point;
        }

        [SerializeField] Entry[] entries;
        bool _spawned;

        public static VehicleSpawner Instance { get; private set; }

        void OnEnable() => Instance = this;
        void OnDisable() { if (Instance == this) Instance = null; }

        void Update()
        {
            var network = NetworkManager.Singleton;
            bool serverRunning = network != null && network.IsServer && network.IsListening;
            if (!serverRunning) { _spawned = false; return; }
            if (_spawned) return;
            _spawned = true;
            SpawnAll();
        }

        /// <summary>Server: every car back where it was parked, repaired and empty (match reset).</summary>
        public void ServerRespawnAll()
        {
            var network = NetworkManager.Singleton;
            if (network == null || !network.IsServer || !_spawned) return;
            var old = new System.Collections.Generic.List<Vehicle>(Vehicle.All);
            foreach (var vehicle in old)
            {
                vehicle.EjectAll();
                vehicle.NetworkObject.Despawn(true);
            }
            SpawnAll();
        }

        void SpawnAll()
        {
            foreach (var entry in entries)
            {
                if (entry.prefab == null || entry.point == null) continue;
                var instance = Instantiate(entry.prefab, entry.point.position, entry.point.rotation);
                instance.GetComponent<NetworkObject>().Spawn(true);
            }
        }

        void OnDrawGizmos()
        {
            if (entries == null) return;
            Gizmos.color = Color.cyan;
            foreach (var entry in entries)
            {
                if (entry.point == null) continue;
                Gizmos.matrix = entry.point.localToWorldMatrix;
                Gizmos.DrawWireCube(new Vector3(0f, 0.7f, 0f), new Vector3(1.9f, 1.4f, 4.5f));
            }
        }
    }
}

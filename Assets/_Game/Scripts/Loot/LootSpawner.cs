using System;
using StealAndRun.Vehicles;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Loot
{
    /// <summary>
    /// Server: puts the scene's loot bags into the world when a session starts, and puts them all back
    /// when a match resets. Greybox stand-in until the robbery targets (M5.4) hand out their own bags.
    /// </summary>
    public sealed class LootSpawner : MonoBehaviour
    {
        [Serializable]
        public struct Entry
        {
            public Transform point;
            public LootCategory category;
            public int value;
        }

        [SerializeField] GameObject bagPrefab;
        [SerializeField] Entry[] entries;
        bool _spawned;

        public static LootSpawner Instance { get; private set; }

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

        /// <summary>Server: every bag back in its starting place, whoever holds it.</summary>
        public void ServerRespawnAll()
        {
            var network = NetworkManager.Singleton;
            if (network == null || !network.IsServer || !_spawned) return;
            foreach (var bag in new System.Collections.Generic.List<LootBag>(LootBag.All))
                bag.NetworkObject.Despawn(true);
            SpawnAll();
        }

        void SpawnAll()
        {
            foreach (var entry in entries)
            {
                if (bagPrefab == null || entry.point == null) continue;
                var instance = Instantiate(bagPrefab, entry.point.position, entry.point.rotation);
                var bag = instance.GetComponent<LootBag>();
                instance.GetComponent<NetworkObject>().Spawn(true);
                bag.ServerInit(entry.category, entry.value);
            }
        }

        void OnDrawGizmos()
        {
            if (entries == null) return;
            Gizmos.color = Color.yellow;
            foreach (var entry in entries)
                if (entry.point != null) Gizmos.DrawWireCube(entry.point.position + Vector3.up * 0.2f, new Vector3(0.5f, 0.35f, 0.7f));
        }
    }
}

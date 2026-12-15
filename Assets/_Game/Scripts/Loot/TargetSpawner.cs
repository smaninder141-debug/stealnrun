using System;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.Loot
{
    /// <summary>
    /// Server: puts the scene's robbery targets (their networked part: clerk, register, alarm) into the
    /// world when a session starts. The buildings around them are plain scene geometry.
    /// </summary>
    public sealed class TargetSpawner : MonoBehaviour
    {
        [Serializable]
        public struct Entry
        {
            public GameObject prefab;
            public Transform point;
        }

        [SerializeField] Entry[] entries;
        bool _spawned;

        void Update()
        {
            var network = NetworkManager.Singleton;
            bool serverRunning = network != null && network.IsServer && network.IsListening;
            if (!serverRunning) { _spawned = false; return; }
            if (_spawned) return;
            _spawned = true;
            foreach (var entry in entries)
            {
                if (entry.prefab == null || entry.point == null) continue;
                var instance = Instantiate(entry.prefab, entry.point.position, entry.point.rotation);
                instance.GetComponent<NetworkObject>().Spawn(true);
            }
        }
    }
}

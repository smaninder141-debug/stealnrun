using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>
    /// Server: puts the pedestrians on the sidewalks when a session starts (GDD §9.1), spread at random along the
    /// <see cref="SidewalkGraph"/>'s links and dealt the civilians' outfits evenly (GDD §9.2). They stay for the whole
    /// session: one who goes down is reused, not replaced.
    /// </summary>
    public sealed class PedestrianSpawner : MonoBehaviour
    {
        [SerializeField] Balance balance;
        [SerializeField] Pedestrian prefab;
        [SerializeField] SidewalkGraph graph;
        bool _spawned;

        void Update()
        {
            var network = NetworkManager.Singleton;
            bool serverRunning = network != null && network.IsServer && network.IsListening;
            if (!serverRunning) { _spawned = false; return; }
            if (_spawned) return;
            _spawned = true;
            SpawnAll();
        }

        void SpawnAll()
        {
            if (graph == null || graph.LinkCount == 0 || prefab == null) return;
            int count = balance.civilians.pedestrianCount;
            var outfits = Match.OutfitMath.Deal(count, prefab.Outfits != null ? prefab.Outfits.Count : 0, () => Random.value);
            for (int i = 0; i < count; i++)
            {
                var link = graph.Link(Random.Range(0, graph.LinkCount));
                bool forward = Random.value < 0.5f;
                int from = forward ? link.x : link.y, to = forward ? link.y : link.x;
                Vector3 a = graph.Point(from), b = graph.Point(to);
                Vector3 along = b - a;
                along.y = 0f;
                var instance = Instantiate(prefab, Vector3.Lerp(a, b, Random.Range(0.05f, 0.95f)),
                    along.sqrMagnitude > 0.01f ? Quaternion.LookRotation(along) : Quaternion.identity);
                instance.ServerPlace(from, to, outfits[i]);
                instance.NetworkObject.Spawn(true);
            }
        }
    }
}

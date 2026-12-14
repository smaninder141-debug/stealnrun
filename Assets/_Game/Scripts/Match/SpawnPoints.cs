using UnityEngine;

namespace StealAndRun.Match
{
    /// <summary>Where players appear in a scene. One per gameplay scene.</summary>
    public sealed class SpawnPoints : MonoBehaviour
    {
        [SerializeField] Transform[] points;

        public static SpawnPoints Instance { get; private set; }
        public int Count => points == null ? 0 : points.Length;

        void OnEnable() => Instance = this;
        void OnDisable() { if (Instance == this) Instance = null; }

        public void Get(int index, out Vector3 position, out Quaternion rotation)
        {
            if (Count == 0)
            {
                position = transform.position;
                rotation = transform.rotation;
                return;
            }
            var t = points[((index % Count) + Count) % Count];
            position = t.position;
            rotation = t.rotation;
        }

        void OnDrawGizmos()
        {
            if (points == null) return;
            Gizmos.color = Color.green;
            foreach (var t in points)
            {
                if (t == null) continue;
                Gizmos.DrawWireSphere(t.position + Vector3.up * 0.9f, 0.4f);
                Gizmos.DrawRay(t.position + Vector3.up * 0.9f, t.forward);
            }
        }
    }
}

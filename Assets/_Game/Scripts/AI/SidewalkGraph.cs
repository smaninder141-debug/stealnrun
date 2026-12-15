using System.Collections.Generic;
using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>
    /// Where pedestrians walk (GDD §9.1): points on the sidewalks and the links between them, crossings included.
    /// Every link is a clear straight line, so a pedestrian far from every player can simply slide along it.
    /// One per gameplay scene, built by the editor setup.
    /// </summary>
    public sealed class SidewalkGraph : MonoBehaviour
    {
        [SerializeField] Vector3[] nodes;
        [SerializeField] Vector2Int[] links;

        List<int>[] _neighbours;

        public static SidewalkGraph Instance { get; private set; }
        public int Count => nodes == null ? 0 : nodes.Length;
        public IReadOnlyList<Vector3> Points => nodes;
        public int LinkCount => links == null ? 0 : links.Length;
        public Vector2Int Link(int index) => links[index];
        public Vector3 Point(int index) => nodes[index];

        void OnEnable() => Instance = this;
        void OnDisable() { if (Instance == this) Instance = null; }

        public IReadOnlyList<int> Neighbours(int index)
        {
            if (_neighbours == null) Build();
            return _neighbours[index];
        }

        void Build()
        {
            _neighbours = new List<int>[Count];
            for (int i = 0; i < Count; i++) _neighbours[i] = new List<int>();
            if (links == null) return;
            foreach (var link in links)
            {
                _neighbours[link.x].Add(link.y);
                _neighbours[link.y].Add(link.x);
            }
        }

        /// <summary>The point nearest to <paramref name="position"/>, flat.</summary>
        public int Nearest(Vector3 position)
        {
            int best = -1;
            float bestSq = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                Vector3 d = nodes[i] - position;
                d.y = 0f;
                if (d.sqrMagnitude < bestSq) { bestSq = d.sqrMagnitude; best = i; }
            }
            return best;
        }

        void OnDrawGizmos()
        {
            if (nodes == null) return;
            Gizmos.color = new Color(0.4f, 0.9f, 0.5f);
            foreach (var n in nodes) Gizmos.DrawWireSphere(n + Vector3.up * 0.2f, 0.4f);
            if (links == null) return;
            foreach (var l in links)
                if (l.x >= 0 && l.y >= 0 && l.x < nodes.Length && l.y < nodes.Length)
                    Gizmos.DrawLine(nodes[l.x] + Vector3.up * 0.2f, nodes[l.y] + Vector3.up * 0.2f);
        }
    }
}

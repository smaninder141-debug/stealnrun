using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace StealAndRun.AI
{
    /// <summary>
    /// The road network traffic drives on (TECH §6, GDD §9.1). Each lane is a chain of points joined by one-way
    /// links; curves are short links. A junction has stop lines with traffic lights; the links between a stop
    /// line and the road beyond it are tagged with the junction and make up its movements (straight, right,
    /// left). Built by the editor (AISetup); read-only at runtime.
    /// <para>The lights run on the network clock, so every machine shows the same colour without sending it.</para>
    /// </summary>
    public sealed class LaneGraph : MonoBehaviour
    {
        [Serializable]
        public struct StopLine
        {
            public int node;      // cars stop with their front bumper here
            public int junction;
            public int group;     // signal group; a phase lists the groups that are green in it
        }

        [Serializable]
        public struct Junction
        {
            public Vector3 centre;
            [Tooltip("One bit mask of green signal groups per phase. Phase 0 is the main road.")]
            public int[] phases;
            [Tooltip("Seconds into the cycle at time zero, so neighbouring junctions are not in step.")]
            public float offset;
        }

        /// <summary>A way through a junction: from one stop line, along junction links, to the road beyond.</summary>
        public sealed class Movement
        {
            public int junction, stop, firstLink, exitNode;
            public float length;
            public int rank; // 0 straight, 1 right turn, 2 left turn (right-hand traffic)
            public readonly List<Vector3> points = new List<Vector3>();
        }

        [SerializeField] Balance balance;
        [SerializeField] Vector3[] nodes = Array.Empty<Vector3>();
        [SerializeField] Vector2Int[] links = Array.Empty<Vector2Int>();
        [Tooltip("Junction index per link, or -1 for ordinary road.")]
        [SerializeField] int[] linkJunction = Array.Empty<int>();
        [SerializeField] StopLine[] stops = Array.Empty<StopLine>();
        [SerializeField] Junction[] junctions = Array.Empty<Junction>();

        public static LaneGraph Instance { get; private set; }

        List<int>[] _out;
        float[] _length;
        Dictionary<int, int> _stopByNode;
        List<Movement> _movements;
        Dictionary<long, int> _movementByStart;
        bool[,] _conflicts;
        readonly Dictionary<long, TrafficLight> _forced = new Dictionary<long, TrafficLight>();

        void OnEnable() => Instance = this;
        void OnDisable() { if (Instance == this) Instance = null; }

        public Balance Balance => balance;
        public int Count => nodes.Length;
        public int LinkCount => links.Length;
        public int StopCount => stops.Length;
        public int JunctionCount => junctions.Length;
        public Vector3 Point(int node) => nodes[node];
        public Vector2Int Link(int link) => links[link];
        public StopLine Stop(int stop) => stops[stop];
        public Junction JunctionAt(int junction) => junctions[junction];
        public int JunctionOf(int link) => linkJunction.Length > link ? linkJunction[link] : -1;
        public bool IsRoad(int link) => JunctionOf(link) < 0;

        public float Length(int link)
        {
            Build();
            return _length[link];
        }

        public Vector3 Direction(int link)
        {
            Vector3 d = nodes[links[link].y] - nodes[links[link].x];
            d.y = 0f;
            return d.normalized;
        }

        /// <summary>Links that leave this point.</summary>
        public IReadOnlyList<int> OutLinks(int node)
        {
            Build();
            return _out[node];
        }

        /// <summary>The stop line at this point, or -1.</summary>
        public int StopAtNode(int node)
        {
            Build();
            return _stopByNode.TryGetValue(node, out int s) ? s : -1;
        }

        public IReadOnlyList<Movement> Movements
        {
            get { Build(); return _movements; }
        }

        /// <summary>The movement a car takes from <paramref name="stop"/> when its next link is <paramref name="firstLink"/>; -1 if none.</summary>
        public int MovementFrom(int stop, int firstLink)
        {
            Build();
            return _movementByStart.TryGetValue(Key(stop, firstLink), out int m) ? m : -1;
        }

        /// <summary>Two movements whose paths cross or end in the same lane.</summary>
        public bool Conflicts(int a, int b)
        {
            Build();
            return a >= 0 && b >= 0 && _conflicts[a, b];
        }

        /// <summary>A car on movement <paramref name="mine"/> gives way to one on <paramref name="theirs"/>: turning across it, or merging into its lane.</summary>
        public bool Yields(int mine, int theirs) =>
            Conflicts(mine, theirs) && _movements[mine].rank > _movements[theirs].rank;

        // ------------------------------------------------------------ lights

        /// <summary>The network clock (the same on every machine), or local time without a session.</summary>
        public static double Now
        {
            get
            {
                var network = NetworkManager.Singleton;
                return network != null && network.IsListening ? network.ServerTime.Time : Time.timeAsDouble;
            }
        }

        public TrafficLight LightAt(int stop) => LightAt(stop, Now);

        public TrafficLight LightAt(int stop, double time)
        {
            var s = stops[stop];
            if (_forced.TryGetValue(Key(s.junction, s.group), out var forced)) return forced;
            var t = balance.traffic;
            var j = junctions[s.junction];
            return TrafficMath.Signal(time + j.offset, j.phases, s.group, t.mainGreenSeconds, t.sideGreenSeconds,
                t.amberSeconds, t.allRedSeconds);
        }

        /// <summary>Server tests: hold one signal group at a colour (null lets it run again).</summary>
        public void ForceLight(int junction, int group, TrafficLight? light)
        {
            if (light.HasValue) _forced[Key(junction, group)] = light.Value;
            else _forced.Remove(Key(junction, group));
        }

        // ------------------------------------------------------------ queries

        /// <summary>The nearest point on an ordinary road link (not inside a junction).</summary>
        public bool NearestOnRoad(Vector3 position, out int link, out float along, out float distance)
        {
            Build();
            link = -1;
            along = 0f;
            distance = float.PositiveInfinity;
            for (int i = 0; i < links.Length; i++)
            {
                if (!IsRoad(i)) continue;
                Vector3 a = nodes[links[i].x], b = nodes[links[i].y];
                float t = TrafficMath.ProjectOnSegment(position, a, b, out float d);
                if (d >= distance) continue;
                distance = d;
                link = i;
                along = t * _length[i];
            }
            return link >= 0;
        }

        /// <summary>
        /// The nearest point on an ordinary road link going within <paramref name="maxAngle"/> degrees of
        /// <paramref name="heading"/> (a car rejoining the road keeps to the lane going its way).
        /// </summary>
        public bool NearestOnRoad(Vector3 position, Vector3 heading, float maxAngle, out int link, out float along, out float distance)
        {
            Build();
            link = -1;
            along = 0f;
            distance = float.PositiveInfinity;
            heading.y = 0f;
            if (heading.sqrMagnitude < 1e-6f) return NearestOnRoad(position, out link, out along, out distance);
            float minDot = Mathf.Cos(maxAngle * Mathf.Deg2Rad);
            heading.Normalize();
            for (int i = 0; i < links.Length; i++)
            {
                if (!IsRoad(i) || Vector3.Dot(Direction(i), heading) < minDot) continue;
                Vector3 a = nodes[links[i].x], b = nodes[links[i].y];
                float t = TrafficMath.ProjectOnSegment(position, a, b, out float d);
                if (d >= distance) continue;
                distance = d;
                link = i;
                along = t * _length[i];
            }
            return link >= 0;
        }

        public Vector3 PointOn(int link, float along)
        {
            Build();
            float t = _length[link] > 0f ? Mathf.Clamp01(along / _length[link]) : 0f;
            return Vector3.Lerp(nodes[links[link].x], nodes[links[link].y], t);
        }

        static long Key(int a, int b) => ((long)a << 32) | (uint)b;

        // ------------------------------------------------------------ derived data

        void Build()
        {
            if (_out != null && _out.Length == nodes.Length) return;
            _out = new List<int>[nodes.Length];
            for (int i = 0; i < nodes.Length; i++) _out[i] = new List<int>(2);
            _length = new float[links.Length];
            for (int i = 0; i < links.Length; i++)
            {
                _out[links[i].x].Add(i);
                _length[i] = Vector3.Distance(nodes[links[i].x], nodes[links[i].y]);
            }
            _stopByNode = new Dictionary<int, int>();
            for (int s = 0; s < stops.Length; s++) _stopByNode[stops[s].node] = s;

            _movements = new List<Movement>();
            _movementByStart = new Dictionary<long, int>();
            for (int s = 0; s < stops.Length; s++)
            {
                foreach (int first in _out[stops[s].node])
                {
                    if (IsRoad(first)) continue;
                    var m = new Movement { junction = stops[s].junction, stop = s, firstLink = first };
                    m.points.Add(nodes[stops[s].node]);
                    int link = first, guard = 0;
                    while (link >= 0 && guard++ < 256)
                    {
                        m.length += _length[link];
                        int to = links[link].y;
                        m.points.Add(nodes[to]);
                        m.exitNode = to;
                        link = -1;
                        foreach (int next in _out[to])
                            if (!IsRoad(next)) { link = next; break; }
                    }
                    m.rank = TrafficMath.TurnRank(m.points[1] - m.points[0], m.points[m.points.Count - 1] - m.points[m.points.Count - 2]);
                    _movementByStart[Key(s, first)] = _movements.Count;
                    _movements.Add(m);
                }
            }

            int n = _movements.Count;
            _conflicts = new bool[n, n];
            for (int a = 0; a < n; a++)
                for (int b = a + 1; b < n; b++)
                {
                    var ma = _movements[a];
                    var mb = _movements[b];
                    bool c = ma.junction == mb.junction && ma.stop != mb.stop &&
                             (ma.exitNode == mb.exitNode || TrafficMath.PathsCross(ma.points, mb.points));
                    _conflicts[a, b] = _conflicts[b, a] = c;
                }
        }

        void OnDrawGizmos()
        {
            if (nodes == null || links == null) return;
            for (int i = 0; i < links.Length; i++)
            {
                if (links[i].x >= nodes.Length || links[i].y >= nodes.Length) continue;
                Gizmos.color = JunctionOf(i) >= 0 ? new Color(1f, 0.6f, 0.1f) : new Color(0.2f, 0.8f, 1f);
                Vector3 a = nodes[links[i].x] + Vector3.up * 0.3f, b = nodes[links[i].y] + Vector3.up * 0.3f;
                Gizmos.DrawLine(a, b);
                Vector3 mid = Vector3.Lerp(a, b, 0.6f), back = (a - b).normalized * 0.6f;
                Vector3 side = Vector3.Cross(Vector3.up, back) * 0.35f;
                Gizmos.DrawLine(mid, mid + back + side);
                Gizmos.DrawLine(mid, mid + back - side);
            }
            Gizmos.color = Color.red;
            if (stops != null)
                foreach (var s in stops)
                    if (s.node < nodes.Length) Gizmos.DrawWireSphere(nodes[s.node] + Vector3.up * 0.3f, 0.6f);
        }
    }

    public enum TrafficLight : byte { Green, Amber, Red }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using StealAndRun.AI;
using StealAndRun.Match;
using StealAndRun.Net;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// The city builder (GDD §10, ROADMAP M11.2): builds the City scene from the Bay City text map out of the city kit,
    /// with a wall round the edge, the lane graph and traffic lights for every road cell, the roadblock places at the
    /// two ways onto the island and a few big junctions, and the NavMesh. Bases, targets and spawners come in M11.3.
    /// Part of Run All.
    /// </summary>
    public static class CitySetup
    {
        const string LayoutPath = ProjectSetup.Root + "/Data/City/BayCity.txt";
        internal const string ScenePath = ProjectSetup.Root + "/Scenes/City.unity";
        const string NavPath = ProjectSetup.Root + "/Scenes/City_NavMesh.asset";
        const string SandboxScenePath = ProjectSetup.Root + "/Scenes/Dev/Sandbox.unity";
        const string BalancePath = ProjectSetup.Root + "/Data/Balance.asset";

        const float LaneOffset = 1.75f;      // a lane's middle from the road's middle (7 m carriageway, two lanes)
        const int CurveSteps = 4;
        const float WallHeight = 3f;

        static readonly Vector3[] Sides = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left }; // N E S W
        static readonly int[] Bits = { CityKit.N, CityKit.E, CityKit.S, CityKit.W };

        /// <summary>The layout's rows, north to south (comment lines starting with // left out).</summary>
        public static string[] LoadLayout() =>
            File.ReadAllLines(LayoutPath).Where(l => l.Length > 0 && !l.StartsWith("//")).ToArray();

        /// <summary>The middle of the north-west cell: the map is centred on the world's origin.</summary>
        public static Vector3 Origin(string[] layout) =>
            new Vector3(-(layout[0].Length - 1) * CityKit.Cell * 0.5f, 0f, (layout.Length - 1) * CityKit.Cell * 0.5f);

        public static Vector3 CellCentre(string[] layout, int c, int r) => Origin(layout) + new Vector3(c * CityKit.Cell, 0f, -r * CityKit.Cell);

        [MenuItem("Steal and Run/Setup/City Scene", priority = 63)]
        public static void BuildCityScene()
        {
            CityKit.BuildKit();
            var layout = ZoneHouses(ClearSites(LoadLayout()));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.2f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            var world = new GameObject("World").transform;
            var city = new GameObject("City").transform;
            city.SetParent(world, false);
            CityKit.Lay(layout, city, Origin(layout));
            AddEdgeWalls(world, layout);
            AddLanes(world, layout);
            var roadblockPlaces = AddRoadblockPlaces(world, layout);
            AddSidewalks(layout);
            AddSites(world, layout, roadblockPlaces);
            AddHouses(world, layout);

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = cameraObject.AddComponent<Camera>();
            cam.fieldOfView = 65f;
            cam.farClipPlane = 1000f;
            cameraObject.AddComponent<AudioListener>();
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 120f, -260f), Quaternion.Euler(30f, 0f, 0f));
            var dev = new GameObject("DevAutoHost");
            ProjectSetup.Set(dev.AddComponent<DevAutoHost>(), "networkPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSetup.NetworkPrefabPath));

            var navObject = new GameObject("NavMesh");
            var surface = navObject.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = (1 << Layers.World) | (1 << Layers.VisionBlocker);
            surface.BuildNavMesh();
            AssetDatabase.DeleteAsset(NavPath);
            AssetDatabase.CreateAsset(surface.navMeshData, NavPath);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorSceneManager.OpenScene(SandboxScenePath, OpenSceneMode.Single);
        }

        static void AddEdgeWalls(Transform world, string[] layout)
        {
            var concrete = ProjectSetup.Mat("Grey_Concrete", new Color(0.55f, 0.55f, 0.57f));
            float w = layout[0].Length * CityKit.Cell, d = layout.Length * CityKit.Cell, t = 1f;
            var walls = new GameObject("EdgeWalls").transform;
            walls.SetParent(world, false);
            ProjectSetup.Box("North", walls, new Vector3(0f, WallHeight * 0.5f - 3f, d * 0.5f + t * 0.5f), new Vector3(w + 2f * t, WallHeight + 3f, t), concrete);
            ProjectSetup.Box("South", walls, new Vector3(0f, WallHeight * 0.5f - 3f, -d * 0.5f - t * 0.5f), new Vector3(w + 2f * t, WallHeight + 3f, t), concrete);
            ProjectSetup.Box("East", walls, new Vector3(w * 0.5f + t * 0.5f, WallHeight * 0.5f - 3f, 0f), new Vector3(t, WallHeight + 3f, d), concrete);
            ProjectSetup.Box("West", walls, new Vector3(-w * 0.5f - t * 0.5f, WallHeight * 0.5f - 3f, 0f), new Vector3(t, WallHeight + 3f, d), concrete);
        }

        // ------------------------------------------------------------ lanes

        static Vector3 Right(Vector3 heading) => Vector3.Cross(Vector3.up, heading);

        /// <summary>A bend from <paramref name="from"/> (heading <paramref name="dirIn"/>) to <paramref name="to"/>: the points between them.</summary>
        static IEnumerable<Vector3> Bend(Vector3 from, Vector3 dirIn, Vector3 to)
        {
            Vector3 control = from + dirIn * Vector3.Dot(to - from, dirIn);
            for (int k = 1; k < CurveSteps; k++)
            {
                float t = k / (float)CurveSteps;
                yield return (1 - t) * (1 - t) * from + 2 * (1 - t) * t * control + t * t * to;
            }
        }

        /// <summary>
        /// Two lanes on every road cell (traffic keeps right). A cell with three or four road neighbours is a junction
        /// with lights: its incoming lanes stop at its edge, and north-south and east-west take turns. Straight runs are
        /// joined into one link per block so cars can be spawned along them.
        /// </summary>
        static void AddLanes(Transform world, string[] layout)
        {
            var nodes = new List<Vector3>();
            var links = new List<(int a, int b, int junction)>();
            var edgeNodes = new Dictionary<Vector2Int, int>();
            var stops = new List<(int node, int junction, int group)>();
            var junctionCentres = new List<Vector3>();

            int Node(Vector3 p)
            {
                var key = new Vector2Int(Mathf.RoundToInt(p.x * 10f), Mathf.RoundToInt(p.z * 10f));
                if (edgeNodes.TryGetValue(key, out int n)) return n;
                nodes.Add(p);
                return edgeNodes[key] = nodes.Count - 1;
            }
            int Fresh(Vector3 p) { nodes.Add(p); return nodes.Count - 1; }
            void Chain(int from, IEnumerable<Vector3> through, int to, int junction)
            {
                int previous = from;
                foreach (var p in through) { int n = Fresh(p); links.Add((previous, n, junction)); previous = n; }
                links.Add((previous, to, junction));
            }
            bool Road(int c, int r) => r >= 0 && r < layout.Length && c >= 0 && c < layout[r].Length && CityKit.IsRoad(layout[r][c]);

            for (int r = 0; r < layout.Length; r++)
                for (int c = 0; c < layout[r].Length; c++)
                {
                    if (!Road(c, r)) continue;
                    var centre = CellCentre(layout, c, r);
                    var sides = new List<int>();
                    if (Road(c, r - 1)) sides.Add(0);
                    if (Road(c + 1, r)) sides.Add(1);
                    if (Road(c, r + 1)) sides.Add(2);
                    if (Road(c - 1, r)) sides.Add(3);
                    var inNode = new Dictionary<int, int>();
                    var outNode = new Dictionary<int, int>();
                    foreach (int s in sides)
                    {
                        Vector3 edge = centre + Sides[s] * (CityKit.Cell * 0.5f);
                        inNode[s] = Node(edge + Right(-Sides[s]) * LaneOffset);
                        outNode[s] = Node(edge + Right(Sides[s]) * LaneOffset);
                    }
                    int junction = -1;
                    if (sides.Count >= 3)
                    {
                        junction = junctionCentres.Count;
                        junctionCentres.Add(centre);
                        foreach (int s in sides) stops.Add((inNode[s], junction, s % 2 == 0 ? 0 : 1));
                    }
                    foreach (int a in sides)
                        foreach (int b in sides)
                        {
                            if (a == b) continue;
                            Vector3 from = nodes[inNode[a]], to = nodes[outNode[b]], dirIn = -Sides[a];
                            bool straight = Vector3.Dot(dirIn, Sides[b]) > 0.9f;
                            Chain(inNode[a], straight ? Enumerable.Empty<Vector3>() : Bend(from, dirIn, to), outNode[b], junction);
                        }
                }

            // Join straight runs: drop a node with one road link in and one out, both the same way, that is not a stop.
            var stopNodes = new HashSet<int>(stops.Select(s => s.node));
            bool merged = true;
            while (merged)
            {
                merged = false;
                var ins = new Dictionary<int, List<int>>();
                var outs = new Dictionary<int, List<int>>();
                for (int i = 0; i < links.Count; i++)
                {
                    if (!outs.TryGetValue(links[i].a, out var o)) outs[links[i].a] = o = new List<int>();
                    o.Add(i);
                    if (!ins.TryGetValue(links[i].b, out var n)) ins[links[i].b] = n = new List<int>();
                    n.Add(i);
                }
                var dead = new HashSet<int>();
                for (int node = 0; node < nodes.Count; node++)
                {
                    if (stopNodes.Contains(node)) continue;
                    if (!ins.TryGetValue(node, out var i1) || !outs.TryGetValue(node, out var o1) || i1.Count != 1 || o1.Count != 1) continue;
                    var li = links[i1[0]]; var lo = links[o1[0]];
                    if (li.junction >= 0 || lo.junction >= 0 || dead.Contains(i1[0]) || dead.Contains(o1[0])) continue;
                    Vector3 d1 = (nodes[li.b] - nodes[li.a]).normalized, d2 = (nodes[lo.b] - nodes[lo.a]).normalized;
                    if (Vector3.Dot(d1, d2) < 0.9999f) continue;
                    links[i1[0]] = (li.a, lo.b, -1);
                    dead.Add(o1[0]);
                    merged = true;
                }
                if (merged) links = links.Where((l, i) => !dead.Contains(i)).ToList();
            }

            // Drop the nodes no link uses any more and number the rest again.
            var used = new SortedSet<int>(links.SelectMany(l => new[] { l.a, l.b }));
            var renumber = new Dictionary<int, int>();
            var net = new TrafficSetup.Net();
            foreach (int n in used) { renumber[n] = net.nodes.Count; net.nodes.Add(nodes[n]); }
            foreach (var l in links) { net.links.Add(new Vector2Int(renumber[l.a], renumber[l.b])); net.linkJunction.Add(l.junction); }
            var finalStops = stops.Select(s => (renumber[s.node], s.junction, s.group)).ToArray();

            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            var graphObject = new GameObject("LaneGraph");
            var graph = graphObject.AddComponent<LaneGraph>();
            ProjectSetup.Set(graph, "balance", balance);
            var so = new SerializedObject(graph);
            var nodeArray = so.FindProperty("nodes");
            nodeArray.arraySize = net.nodes.Count;
            for (int i = 0; i < net.nodes.Count; i++) nodeArray.GetArrayElementAtIndex(i).vector3Value = net.nodes[i];
            var linkArray = so.FindProperty("links");
            var junctionArray = so.FindProperty("linkJunction");
            linkArray.arraySize = junctionArray.arraySize = net.links.Count;
            for (int i = 0; i < net.links.Count; i++)
            {
                linkArray.GetArrayElementAtIndex(i).vector2IntValue = net.links[i];
                junctionArray.GetArrayElementAtIndex(i).intValue = net.linkJunction[i];
            }
            var stopArray = so.FindProperty("stops");
            stopArray.arraySize = finalStops.Length;
            for (int i = 0; i < finalStops.Length; i++)
            {
                var e = stopArray.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("node").intValue = finalStops[i].Item1;
                e.FindPropertyRelative("junction").intValue = finalStops[i].junction;
                e.FindPropertyRelative("group").intValue = finalStops[i].group;
            }
            var junctionList = so.FindProperty("junctions");
            junctionList.arraySize = junctionCentres.Count;
            for (int j = 0; j < junctionCentres.Count; j++)
            {
                var junction = junctionList.GetArrayElementAtIndex(j);
                junction.FindPropertyRelative("centre").vector3Value = junctionCentres[j];
                var phases = junction.FindPropertyRelative("phases");
                phases.arraySize = 2;
                phases.GetArrayElementAtIndex(0).intValue = 0b01;
                phases.GetArrayElementAtIndex(1).intValue = 0b10;
                junction.FindPropertyRelative("offset").floatValue = (j * 7.3f) % 40f; // so the city's lights do not all change together
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            TrafficSetup.AddLights(world, graph, net, finalStops);
            TrafficSetup.AddTrafficSpawner(graph);
            Debug.Log($"[City] lanes: {net.nodes.Count} points, {net.links.Count} links, {junctionCentres.Count} junctions, {finalStops.Length} stop lines");
        }

        // ------------------------------------------------------------ roadblocks

        /// <summary>
        /// Where the dispatcher can put roadblocks (GDD §9.3): both ends of the Bay Bridge and the Bay Tunnel, and the
        /// middle of a few long straights across the mainland. Each is a place with two cars across the road; the
        /// dispatcher is wired to them in M11.3.
        /// </summary>
        static Transform[] AddRoadblockPlaces(Transform world, string[] layout)
        {
            var root = new GameObject("RoadblockPlaces").transform;
            root.SetParent(world, false);
            var places = new List<(string name, Vector3 at, float yaw)>();
            bool Road(int c, int r) => r >= 0 && r < layout.Length && c >= 0 && c < layout[r].Length && layout[r][c] == '#';

            // Each end of the bridge and the tunnel: the end cell itself, the last place before the island or the mainland.
            for (int r = 0; r < layout.Length; r++)
                for (int c = 0; c < layout[r].Length; c++)
                {
                    char ch = layout[r][c];
                    if (ch != 'B' && ch != 'T') continue;
                    for (int s = 0; s < 4; s++)
                    {
                        int cc = c + (s == 1 ? 1 : s == 3 ? -1 : 0), rr = r + (s == 2 ? 1 : s == 0 ? -1 : 0);
                        if (!Road(cc, rr)) continue; // the next cell on is ordinary road: this is an end
                        float yaw = s % 2 == 0 ? 0f : 90f; // facing along the road
                        places.Add(($"{(ch == 'B' ? "BayBridge" : "BayTunnel")}_{"NESW"[s]}", CellCentre(layout, c, r), yaw));
                    }
                }

            // A few straights on the mainland: the middle of the longest plain runs, spread out.
            var straights = new List<(Vector3 at, float yaw)>();
            for (int r = 0; r < layout.Length; r++)
                for (int c = 0; c < layout[r].Length; c++)
                {
                    if (!Road(c, r)) continue;
                    bool ns = Road(c, r - 1) && Road(c, r + 1) && !Road(c - 1, r) && !Road(c + 1, r);
                    bool ew = Road(c - 1, r) && Road(c + 1, r) && !Road(c, r - 1) && !Road(c, r + 1);
                    if (!ns && !ew) continue;
                    var at = CellCentre(layout, c, r);
                    // Three cells from a junction both ways: the middle of a block.
                    bool middle = ns ? (r % 6 == 5) : (c % 6 == 5);
                    if (middle) straights.Add((at, ns ? 0f : 90f));
                }
            var chosen = new List<Vector3>(places.Select(p => p.at));
            int k = 0;
            foreach (var s in straights.OrderBy(s => s.at.x * 0.37f + s.at.z)) // a fixed but mixed order
            {
                if (chosen.Any(p => Vector3.Distance(p, s.at) < 150f)) continue;
                chosen.Add(s.at);
                places.Add(($"Street_{++k}", s.at, s.yaw));
            }

            foreach (var (name, at, yaw) in places)
            {
                var place = new GameObject("Roadblock_" + name).transform;
                place.SetParent(root, false);
                place.SetPositionAndRotation(at + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw, 0f));
                for (int lane = 0; lane < 2; lane++)
                {
                    var car = new GameObject($"Car_{lane + 1}").transform;
                    car.SetParent(place, false);
                    car.localPosition = new Vector3(lane == 0 ? -LaneOffset : LaneOffset, 0f, 0f);
                    car.localRotation = Quaternion.Euler(0f, 90f, 0f); // across the road
                }
            }
            Debug.Log($"[City] {places.Count} roadblock places");
            var result = new Transform[root.childCount];
            for (int i = 0; i < result.Length; i++) result[i] = root.GetChild(i);
            return result;
        }

        // ------------------------------------------------------------ sites

        // Where things stand (GDD §10): cell rectangles (first column, first row, last column, last row) that are cleared to
        // pavement before the city is laid, each with its road on the south side, so every door (local -z) faces south.
        static readonly (string name, int c0, int r0, int c1, int r1)[] Sites =
        {
            ("Station", 51, 5, 53, 7),          // Downtown, the island's north-east block (the station model; the armory is inside)
            ("Bank", 45, 10, 48, 13),           // the bank model, 30 x 33 m with its steps
            ("Jewelry", 40, 12, 41, 13),
            ("PawnBroker", 40, 18, 41, 19),     // Downtown back alley
            ("Store", 16, 30, 17, 31),          // Midtown
            ("GunShop", 22, 30, 23, 31),
            ("Laundromat", 22, 36, 23, 37),
            ("Garage", 28, 35, 29, 37),         // 3 deep: the garage model with its apron
            ("ParkedCars", 34, 36, 35, 37),
            ("Spawn", 34, 42, 35, 43),
            ("Safehouse", 16, 53, 17, 55),      // the Docks, south-west: opposite corner from the Station
            ("SafehouseLot", 18, 53, 19, 55),
            ("DockContainer", 46, 54, 47, 55),
        };

        // Maple Heights (GDD 10): its blocks (north-west cell, and whether the houses face the road to the south) get
        // a row of house models along that road; the back two rows of cells stay grass with trees.
        static readonly (int c0, int r0, bool south)[] HouseBlocks =
        {
            (3, 33, true), (9, 33, true), (3, 39, false), (9, 39, false),
            (3, 45, true), (9, 45, true), (3, 51, false), (9, 51, false),
        };

        static readonly string[] NarrowHouses =
            { "BLD_House", "BLD_House03_Colonial", "BLD_House04_LBungalow", "BLD_House06_Saltbox", "BLD_House07_Gambrel", "BLD_House08_Cottage", "BLD_House10_ShedRoof" };
        static readonly string[] WideHouses = { "BLD_House02_Ranch", "BLD_House05_Modern", "BLD_House09_Family" };
        const int BlockCells = 5, HouseRows = 3;
        const float HouseDepth = 26.4f;

        static string[] ZoneHouses(string[] layout)
        {
            var rows = layout.Select(r => r.ToCharArray()).ToArray();
            foreach (var b in HouseBlocks)
                for (int i = 0; i < BlockCells; i++)
                    for (int c = b.c0; c < b.c0 + BlockCells; c++)
                    {
                        int r = b.r0 + i;
                        bool front = b.south ? i >= BlockCells - HouseRows : i < HouseRows;
                        if (CityKit.IsRoad(rows[r][c]) || rows[r][c] == '~') throw new System.InvalidOperationException($"House block at column {b.c0}, row {b.r0} covers road or water");
                        rows[r][c] = front ? 'g' : '.';
                    }
            return rows.Select(r => new string(r)).ToArray();
        }

        static void AddHouses(Transform world, string[] layout)
        {
            var root = new GameObject("MapleHeights").transform;
            root.SetParent(world, false);
            int narrow = 0, wide = 0;
            for (int k = 0; k < HouseBlocks.Length; k++)
            {
                var b = HouseBlocks[k];
                float half = BlockCells * CityKit.Cell * 0.5f;
                var middle = CellCentre(layout, b.c0 + BlockCells / 2, b.r0 + BlockCells / 2);
                // The front of each house on the block's edge by the road; the street side of a model is its -z.
                float yaw = b.south ? 0f : 180f;
                var rot = Quaternion.Euler(0f, yaw, 0f);
                var front = middle + rot * new Vector3(0f, 0f, -half + HouseDepth * 0.5f);
                // Every other block has a wide house (with its garage) and a narrow one; the rest have three narrow.
                var row = k % 2 == 0
                    ? new[] { (WideHouses[wide++ % WideHouses.Length], -12.4f), (NarrowHouses[narrow++ % NarrowHouses.Length], 14f) }
                    : new[] { (NarrowHouses[narrow++ % NarrowHouses.Length], -16.6f), (NarrowHouses[narrow++ % NarrowHouses.Length], 0f), (NarrowHouses[narrow++ % NarrowHouses.Length], 16.6f) };
                foreach (var (model, x) in row)
                {
                    var house = new GameObject(model.Replace("BLD_", "")).transform;
                    house.SetParent(root, false);
                    house.SetPositionAndRotation(front + rot * new Vector3(x, 0f, 0f), rot);
                    BuildingModels.Place(model, house, Vector3.zero, 0f);
                }
            }
        }

        static string[] ClearSites(string[] layout)
        {
            var rows = layout.Select(r => r.ToCharArray()).ToArray();
            foreach (var s in Sites)
                for (int r = s.r0; r <= s.r1; r++)
                    for (int c = s.c0; c <= s.c1; c++)
                    {
                        if (CityKit.IsRoad(rows[r][c]) || rows[r][c] == '~') throw new System.InvalidOperationException($"Site {s.name} covers road or water at column {c}, row {r}");
                        rows[r][c] = 'p'; // paved, no tree: the site's building stands here
                    }
            return rows.Select(r => new string(r)).ToArray();
        }

        static Vector3 SiteCentre(string[] layout, string name)
        {
            var s = Sites.First(x => x.name == name);
            return (CellCentre(layout, s.c0, s.r0) + CellCentre(layout, s.c1, s.r1)) * 0.5f;
        }

        /// <summary>Bases, spawn points, targets, fences, garage, shops, wardrobe, parked cars and the police.</summary>
        static void AddSites(Transform world, string[] layout, Transform[] roadblockPlaces)
        {
            const float South = 0f; // a door facing south (local -z is south at yaw 0)
            Vector3 At(string name) => SiteCentre(layout, name);

            // Spawn points: a ring in Midtown for anyone, and the two bases (GDD §8.3).
            var spawnRoot = new GameObject("SpawnPoints");
            var spawnPoints = spawnRoot.AddComponent<SpawnPoints>();
            var ring = new Transform[8];
            for (int i = 0; i < ring.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / ring.Length;
                var p = new GameObject($"Spawn_{i + 1}").transform;
                p.SetParent(spawnRoot.transform, false);
                p.SetPositionAndRotation(At("Spawn") + new Vector3(Mathf.Sin(angle) * 5f, 0.2f, Mathf.Cos(angle) * 5f), Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f));
                ring[i] = p;
            }
            // The Safehouse (model from ArtSource/Buildings, the old Gullwing Boat Repair): crew-car apron in front, the
            // robbers' spawn pads along the back wall, the wardrobe by the changing curtains.
            var safehouse = new GameObject("Safehouse_Building").transform;
            safehouse.SetParent(world, false);
            safehouse.position = At("Safehouse") + new Vector3(0f, 0f, 3f);
            BuildingModels.Place("BLD_Safehouse", safehouse, Vector3.zero, 0f, "SM_House_Wardrobe");
            var robberPoints = new Transform[5];
            for (int i = 0; i < robberPoints.Length; i++)
            {
                var p = new GameObject($"Safehouse_Spawn_{i + 1}").transform;
                p.SetParent(spawnRoot.transform, false);
                // Four on the model's orange pads, the fifth in front of them.
                var at = i < 4 ? new Vector3(-9.5f + i * 2.2f, 0.2f, 6.4f) : new Vector3(-6.2f, 0.2f, 3f);
                p.SetPositionAndRotation(safehouse.TransformPoint(at), Quaternion.Euler(0f, 180f, 0f));
                robberPoints[i] = p;
            }
            // The Police Station (model from ArtSource/Buildings; its motor pool is left out): the cops spawn in the lobby
            // in front of the desk, the armory counter is in the armory room, the AI officers start out front.
            var station = new GameObject("Station_Building").transform;
            station.SetParent(world, false);
            station.position = At("Station") + new Vector3(0f, 0f, 1f);
            BuildingModels.Place("BLD_PoliceStation", station, Vector3.zero, 0f, "_MotorPool");
            var copPoints = new Transform[3];
            for (int i = 0; i < copPoints.Length; i++)
            {
                var p = new GameObject($"Station_Spawn_{i + 1}").transform;
                p.SetParent(spawnRoot.transform, false);
                p.SetPositionAndRotation(station.TransformPoint(new Vector3(-2f + i * 2f, 0.35f, -8.3f)), Quaternion.Euler(0f, 180f, 0f));
                copPoints[i] = p;
            }
            var so = new SerializedObject(spawnPoints);
            ProjectSetup.FillArray(so.FindProperty("points"), ring);
            ProjectSetup.FillArray(so.FindProperty("robberPoints"), robberPoints);
            ProjectSetup.FillArray(so.FindProperty("copPoints"), copPoints);
            so.ApplyModifiedPropertiesWithoutUndo();

            // Targets (GDD §4.1), fences (§4.4), garage (§8.2), shops (§8.1), the Safehouse wardrobe (§8.3).
            TargetSetup.AddTargets(world, (At("Store"), South), (At("Jewelry"), South), (At("Bank"), South));
            FenceSetup.AddFences(world, new[] { (At("PawnBroker"), South), (At("Laundromat"), South), (At("DockContainer"), South) });
            GarageSetup.AddGarage(world, At("Garage"), South, model: true);
            ShopSetup.AddShops(world, new[] { (At("GunShop"), South), (station.TransformPoint(new Vector3(10f, 0.3f, -2.8f)), South) },
                insideBuilding: new[] { false, true });
            SafehouseSetup.AddSafehouse(world, safehouse.TransformPoint(new Vector3(10.3f, 0.15f, -2f)), 90f); // against the east wall

            // Cars: the robbers' open lot beside the Safehouse, noses to the road; locked cars to steal in Midtown.
            var lot = At("SafehouseLot");
            var parked = At("ParkedCars");
            VehicleSetup.AddVehicles(
                new[] { ("Sedan", lot + new Vector3(-4f, 0.35f, 0f), 180f), ("Sports", lot + new Vector3(0f, 0.35f, 0f), 180f), ("Van", lot + new Vector3(4f, 0.35f, 0f), 180f) },
                new[] { ("Compact", parked + new Vector3(-6f, 0.35f, 0f), 180f), ("SUV", parked + new Vector3(-2f, 0.35f, 0f), 180f),
                        ("Pickup", parked + new Vector3(2f, 0.35f, 0f), 180f), ("Muscle", parked + new Vector3(6f, 0.35f, 0f), 180f) });

            // AI police: four officers beside the human cops' pad at the Station; roadblocks at the city's places (GDD §9.3).
            var policeSpawns = Enumerable.Range(0, 4).Select(i => (station.TransformPoint(new Vector3(i < 2 ? -12f + i * 3.5f : 8.5f + (i - 2) * 3.5f, 0.2f, -13f)), 180f)).ToArray();
            AISetup.AddPolice(policeSpawns, null, roadblockPlaces);
        }

        // ------------------------------------------------------------ sidewalks

        /// <summary>
        /// The pedestrians' sidewalk graph (GDD §9.1): every road cell has a point at each of its four sidewalk corners.
        /// Corners join along a side that is sidewalk, across a road arm only at a junction (a crossing), and to the
        /// next road cell's corners where the sidewalk carries on.
        /// </summary>
        static void AddSidewalks(string[] layout)
        {
            float e = CityKit.Cell * 0.5f - 0.75f; // the middle of a 1.5 m sidewalk
            var nodes = new List<Vector3>();
            var index = new Dictionary<(int c, int r, int corner), int>();
            var links = new List<Vector2Int>();
            bool Road(int c, int r) => r >= 0 && r < layout.Length && c >= 0 && c < layout[r].Length && CityKit.IsRoad(layout[r][c]);
            // Corners: 0 NE, 1 SE, 2 SW, 3 NW.
            Vector3[] offsets = { new Vector3(e, 0.15f, e), new Vector3(e, 0.15f, -e), new Vector3(-e, 0.15f, -e), new Vector3(-e, 0.15f, e) };
            int Corner(int c, int r, int k)
            {
                if (index.TryGetValue((c, r, k), out int n)) return n;
                nodes.Add(CellCentre(layout, c, r) + offsets[k]);
                return index[(c, r, k)] = nodes.Count - 1;
            }
            for (int r = 0; r < layout.Length; r++)
                for (int c = 0; c < layout[r].Length; c++)
                {
                    if (!Road(c, r)) continue;
                    bool n = Road(c, r - 1), east = Road(c + 1, r), s = Road(c, r + 1), w = Road(c - 1, r);
                    bool junction = (n ? 1 : 0) + (east ? 1 : 0) + (s ? 1 : 0) + (w ? 1 : 0) >= 3;
                    void Side(bool road, int a, int b) { if (!road || junction) links.Add(new Vector2Int(Corner(c, r, a), Corner(c, r, b))); }
                    Side(n, 3, 0);
                    Side(east, 0, 1);
                    Side(s, 1, 2);
                    Side(w, 2, 3);
                    if (n) { links.Add(new Vector2Int(Corner(c, r, 0), Corner(c, r - 1, 1))); links.Add(new Vector2Int(Corner(c, r, 3), Corner(c, r - 1, 2))); }
                    if (east) { links.Add(new Vector2Int(Corner(c, r, 0), Corner(c + 1, r, 3))); links.Add(new Vector2Int(Corner(c, r, 1), Corner(c + 1, r, 2))); }
                }
            AISetup.AddPedestrians(nodes.ToArray(), links);
            Debug.Log($"[City] sidewalks: {nodes.Count} points, {links.Count} links");
        }
    }
}

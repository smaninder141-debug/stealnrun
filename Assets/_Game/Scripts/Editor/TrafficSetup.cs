using System.Collections.Generic;
using System.IO;
using StealAndRun.AI;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// Traffic for the Sandbox (GDD §9.1): a small loop of road south of the ring, so the ring has two junctions
    /// with lights; the lane graph (traffic keeps right); traffic lights; and the spawner.
    /// </summary>
    public static class TrafficSetup
    {
        const string BalancePath = ProjectSetup.Root + "/Data/Balance.asset";
        const float RightTurn = 6f, LeftTurn = 11f;            // bend radii on lanes (m)
        const float TightRight = 3.5f, WideLeft = 8f;          // turn radii inside a junction (m)
        const int BendSteps = 6, TurnSteps = 5;

        static readonly Vector3 East = Vector3.right, West = Vector3.left, North = Vector3.forward, South = Vector3.back;

        internal sealed class Net
        {
            public readonly List<Vector3> nodes = new List<Vector3>();
            public readonly List<Vector2Int> links = new List<Vector2Int>();
            public readonly List<int> linkJunction = new List<int>();

            public int Add(float x, float z) => Add(new Vector3(x, 0f, z));

            public int Add(Vector3 p)
            {
                nodes.Add(p);
                return nodes.Count - 1;
            }

            /// <summary>Links <paramref name="from"/> through each point to <paramref name="to"/>.</summary>
            public void Chain(int from, IEnumerable<Vector3> through, int to, int junction)
            {
                int previous = from;
                foreach (var p in through)
                {
                    int n = Add(p);
                    Join(previous, n, junction);
                    previous = n;
                }
                Join(previous, to, junction);
            }

            void Join(int a, int b, int junction)
            {
                links.Add(new Vector2Int(a, b));
                linkJunction.Add(junction);
            }
        }

        /// <summary>
        /// A 90° turn at a lane corner: the point where the curve leaves the straight in, the curve, and the point
        /// where it meets the straight out.
        /// </summary>
        static IEnumerable<Vector3> Turn(Vector3 corner, Vector3 enter, Vector3 leave, float radius, int steps)
        {
            Vector3 centre = corner + (leave - enter) * radius;
            Vector3 v0 = corner - enter * radius - centre;
            Vector3 v1 = corner + leave * radius - centre;
            float angle = Vector3.SignedAngle(v0, v1, Vector3.up);
            for (int k = 0; k <= steps; k++)
                yield return centre + Quaternion.AngleAxis(angle * k / steps, Vector3.up) * v0;
        }

        static IEnumerable<Vector3> Concat(params IEnumerable<Vector3>[] parts)
        {
            foreach (var part in parts)
                foreach (var p in part)
                    yield return p;
        }

        static Vector3 V(float x, float z) => new Vector3(x, 0f, z);

        /// <summary>Roads, lanes, lights and the traffic spawner for the Sandbox scene being built.</summary>
        public static void AddSandboxTraffic(Transform world)
        {
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            foreach (string name in VehicleSetup.TrafficNames)
                if (!File.Exists(VehicleSetup.PrefabPath(name)))
                {
                    VehicleSetup.BuildPrefabs();
                    break;
                }

            AddSouthLoopRoads(world);

            // ---- the lane graph. Ring: clockwise on the inside lanes (±57.5), anticlockwise on the outside (±62.5).
            var net = new Net();
            // Junction 0, on the south road at x 15 (the loop's west arm meets it).
            int j0WStop = net.Add(8.5f, -62.5f), j0EStop = net.Add(21.5f, -57.5f), j0SStop = net.Add(17.5f, -69.5f);
            int j0EExit = net.Add(21.5f, -62.5f), j0WExit = net.Add(8.5f, -57.5f), j0SExit = net.Add(12.5f, -69.5f);
            // Junction 1, the ring's south-east corner (the east road carries on south into the loop).
            int j1NStop = net.Add(57.5f, -53.5f), j1SStop = net.Add(62.5f, -69.5f), j1WStop = net.Add(53.5f, -62.5f);
            int j1SExit = net.Add(57.5f, -69.5f), j1NExit = net.Add(62.5f, -53.5f), j1WExit = net.Add(53.5f, -57.5f);

            var none = new Vector3[0];
            // Junction 0 movements: W and E arms green together, then the S arm.
            net.Chain(j0WStop, none, j0EExit, 0);
            net.Chain(j0WStop, Turn(V(12.5f, -62.5f), East, South, TightRight, TurnSteps), j0SExit, 0);
            net.Chain(j0EStop, none, j0WExit, 0);
            net.Chain(j0EStop, Turn(V(12.5f, -57.5f), West, South, WideLeft, TurnSteps), j0SExit, 0);
            net.Chain(j0SStop, Turn(V(17.5f, -62.5f), North, East, TightRight, TurnSteps), j0EExit, 0);
            net.Chain(j0SStop, Turn(V(17.5f, -57.5f), North, West, WideLeft, TurnSteps), j0WExit, 0);
            // Junction 1 movements: N and S arms green together, then the W arm.
            net.Chain(j1NStop, none, j1SExit, 1);
            net.Chain(j1NStop, Turn(V(57.5f, -57.5f), South, West, TightRight, TurnSteps), j1WExit, 1);
            net.Chain(j1SStop, none, j1NExit, 1);
            net.Chain(j1SStop, Turn(V(62.5f, -57.5f), North, West, WideLeft, TurnSteps), j1WExit, 1);
            net.Chain(j1WStop, Turn(V(62.5f, -62.5f), East, North, WideLeft, TurnSteps), j1NExit, 1);
            net.Chain(j1WStop, Turn(V(57.5f, -62.5f), East, South, TightRight, TurnSteps), j1SExit, 1);

            // Roads between them.
            net.Chain(j1WExit, none, j0EStop, -1);
            net.Chain(j0WExit, Concat(
                Turn(V(-57.5f, -57.5f), West, North, RightTurn, BendSteps),
                Turn(V(-57.5f, 57.5f), North, East, RightTurn, BendSteps),
                Turn(V(57.5f, 57.5f), East, South, RightTurn, BendSteps)), j1NStop, -1);
            net.Chain(j0EExit, none, j1WStop, -1);
            net.Chain(j1NExit, Concat(
                Turn(V(62.5f, 62.5f), North, West, LeftTurn, BendSteps),
                Turn(V(-62.5f, 62.5f), West, South, LeftTurn, BendSteps),
                Turn(V(-62.5f, -62.5f), South, East, LeftTurn, BendSteps)), j0WStop, -1);
            // The south loop.
            net.Chain(j0SExit, Concat(
                Turn(V(12.5f, -92.5f), South, East, LeftTurn, BendSteps),
                Turn(V(62.5f, -92.5f), East, North, LeftTurn, BendSteps)), j1SStop, -1);
            net.Chain(j1SExit, Concat(
                Turn(V(57.5f, -87.5f), South, West, RightTurn, BendSteps),
                Turn(V(17.5f, -87.5f), West, North, RightTurn, BendSteps)), j0SStop, -1);

            var stops = new (int node, int junction, int group)[]
            {
                (j0WStop, 0, 0), (j0EStop, 0, 1), (j0SStop, 0, 2),
                (j1NStop, 1, 0), (j1SStop, 1, 1), (j1WStop, 1, 2),
            };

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
            stopArray.arraySize = stops.Length;
            for (int i = 0; i < stops.Length; i++)
            {
                var e = stopArray.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("node").intValue = stops[i].node;
                e.FindPropertyRelative("junction").intValue = stops[i].junction;
                e.FindPropertyRelative("group").intValue = stops[i].group;
            }
            var junctionList = so.FindProperty("junctions");
            junctionList.arraySize = 2;
            SetJunction(junctionList.GetArrayElementAtIndex(0), V(15f, -60f), new[] { 0b011, 0b100 }, 0f);
            SetJunction(junctionList.GetArrayElementAtIndex(1), V(60f, -60f), new[] { 0b011, 0b100 }, 11f);
            so.ApplyModifiedPropertiesWithoutUndo();

            AddLights(world, graph, net, stops);

            AddTrafficSpawner(graph);
        }

        /// <summary>The traffic spawner on <paramref name="graph"/>, with every traffic car kind.</summary>
        internal static void AddTrafficSpawner(LaneGraph graph)
        {
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            var spawnerObject = new GameObject("TrafficSpawner");
            var spawner = spawnerObject.AddComponent<TrafficSpawner>();
            ProjectSetup.Set(spawner, "balance", balance);
            ProjectSetup.Set(spawner, "graph", graph);
            var spawnerSo = new SerializedObject(spawner);
            var prefabArray = spawnerSo.FindProperty("prefabs");
            prefabArray.arraySize = VehicleSetup.TrafficNames.Length;
            for (int i = 0; i < VehicleSetup.TrafficNames.Length; i++)
                prefabArray.GetArrayElementAtIndex(i).objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<GameObject>(VehicleSetup.PrefabPath(VehicleSetup.TrafficNames[i]));
            spawnerSo.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetJunction(SerializedProperty junction, Vector3 centre, int[] phases, float offset)
        {
            junction.FindPropertyRelative("centre").vector3Value = centre;
            var p = junction.FindPropertyRelative("phases");
            p.arraySize = phases.Length;
            for (int i = 0; i < phases.Length; i++) p.GetArrayElementAtIndex(i).intValue = phases[i];
            junction.FindPropertyRelative("offset").floatValue = offset;
        }

        /// <summary>The loop south of the ring: down at x 15, along at z -90, back up at x 60 (all 10 m wide, visual only).</summary>
        static void AddSouthLoopRoads(Transform world)
        {
            var road = ProjectSetup.Mat("Grey_Road", new Color(0.40f, 0.40f, 0.42f));
            var line = ProjectSetup.Mat("Grey_Line", new Color(0.9f, 0.85f, 0.4f));
            var roads = new GameObject("SouthLoop").transform;
            roads.SetParent(world, false);
            ProjectSetup.Deco("Road_LoopWest", roads, new Vector3(15f, 0.01f, -75f), new Vector3(10f, 0.02f, 20f), road);
            ProjectSetup.Deco("Road_LoopEast", roads, new Vector3(60f, 0.01f, -75f), new Vector3(10f, 0.02f, 20f), road);
            ProjectSetup.Deco("Road_LoopSouth", roads, new Vector3(37.5f, 0.01f, -90f), new Vector3(55f, 0.02f, 10f), road);
            ProjectSetup.Deco("Line_LoopWest", roads, new Vector3(15f, 0.025f, -76.5f), new Vector3(0.2f, 0.02f, 13f), line);
            ProjectSetup.Deco("Line_LoopEast", roads, new Vector3(60f, 0.025f, -76.5f), new Vector3(0.2f, 0.02f, 13f), line);
            ProjectSetup.Deco("Line_LoopSouth", roads, new Vector3(37.5f, 0.025f, -90f), new Vector3(35f, 0.02f, 0.2f), line);
        }

        /// <summary>A white stop line across the lane and a light on a pole at the kerb, facing the drivers.</summary>
        internal static void AddLights(Transform world, LaneGraph graph, Net net, (int node, int junction, int group)[] stops)
        {
            var white = ProjectSetup.Mat("Grey_Crossing", new Color(0.92f, 0.92f, 0.9f));
            var pole = ProjectSetup.Mat("Grey_SignalPole", new Color(0.12f, 0.12f, 0.13f));
            var lamp = ProjectSetup.Mat("Grey_Lamp", Color.white);
            var root = new GameObject("TrafficLights").transform;
            root.SetParent(world, false);
            for (int s = 0; s < stops.Length; s++)
            {
                Vector3 at = net.nodes[stops[s].node];
                Vector3 approach = Vector3.forward;
                for (int i = 0; i < net.links.Count; i++)
                    if (net.links[i].y == stops[s].node)
                    {
                        approach = (at - net.nodes[net.links[i].x]).normalized;
                        break;
                    }
                var facing = Quaternion.LookRotation(approach);
                Vector3 right = Vector3.Cross(Vector3.up, approach);

                var bar = ProjectSetup.Deco($"StopLine_{s}", root, at + Vector3.up * 0.03f, new Vector3(4.4f, 0.02f, 0.4f), white);
                bar.transform.rotation = facing;

                var head = new GameObject($"Signal_{s}").transform;
                head.SetParent(root, false);
                head.SetPositionAndRotation(at + right * 3.3f, facing);
                var post = ProjectSetup.Deco("Pole", head, head.position + Vector3.up * 1.6f, new Vector3(0.15f, 3.2f, 0.15f), pole);
                post.transform.rotation = facing;
                var box = ProjectSetup.Deco("Head", head, head.position + Vector3.up * 3.0f, new Vector3(0.45f, 1.2f, 0.3f), pole);
                box.transform.rotation = facing;
                Renderer Lamp(string name, float height)
                {
                    var go = ProjectSetup.Deco(name, head, head.position + Vector3.up * height - approach * 0.16f, new Vector3(0.3f, 0.3f, 0.06f), lamp);
                    go.transform.rotation = facing;
                    go.isStatic = false; // its colour changes at run time
                    return go.GetComponent<Renderer>();
                }
                var signal = head.gameObject.AddComponent<SignalHead>();
                ProjectSetup.Set(signal, "graph", graph);
                ProjectSetup.Set(signal, "redLamp", Lamp("Red", 3.38f));
                ProjectSetup.Set(signal, "amberLamp", Lamp("Amber", 3.0f));
                ProjectSetup.Set(signal, "greenLamp", Lamp("Green", 2.62f));
                var signalSo = new SerializedObject(signal);
                signalSo.FindProperty("stop").intValue = s;
                signalSo.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}

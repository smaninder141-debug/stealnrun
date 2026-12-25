using StealAndRun.AI;
using StealAndRun.Combat;
using StealAndRun.Match;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// The living city's people (GDD §9.1, §9.3): the pedestrian and AI police officer prefabs, built to look exactly
    /// like a player's body, and for the Sandbox the sidewalks along the road loop, the graph pedestrians walk, their
    /// spawner and the officers' spawner at the Station.
    /// </summary>
    public static class AISetup
    {
        const string PrefabDir = ProjectSetup.Root + "/Prefabs/AI";
        const string PedestrianPath = PrefabDir + "/Pedestrian.prefab";
        const string PolicePath = PrefabDir + "/PoliceUnit.prefab";
        const string BalancePath = ProjectSetup.Root + "/Data/Balance.asset";
        // The players' tracer material, made by ProjectSetup.BuildPlayerPrefab. Only ever loaded here: ProjectSetup.Mat
        // sets the colour of the material it is given, so calling it again could recolour every tracer.
        const string TracerPath = ProjectSetup.Root + "/Art/Materials/Grey_Tracer.mat";

        // The Sandbox road loop is 120 m square and 10 m wide (ProjectSetup): a 3 m sidewalk on each side of it.
        const float InnerRing = 53.5f, OuterRing = 66.5f, SidewalkWidth = 3f, RoadEdgeInner = 55f;

        // The Station pad is centred (47, 0, 12) facing west, with the human cops' points at x 47, z 9/12/15
        // (ProjectSetup): the AI officers' points stand in a row beside them, on the pad's east half.
        const float PoliceSpawnX = 49.5f, PoliceSpawnYaw = 270f;
        static readonly float[] PoliceSpawnZ = { 8f, 11f, 14f, 17f };

        [MenuItem("Steal and Run/Setup/Pedestrian Prefab", priority = 47)]
        public static GameObject BuildPedestrianPrefab()
        {
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            var f = balance.onFoot;
            ProjectSetup.EnsureFolder(PrefabDir);

            var root = new GameObject("Pedestrian") { layer = Layers.AI };
            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = f.radius;
            agent.height = f.standHeight;
            agent.speed = f.walkSpeed;
            agent.acceleration = 12f;
            agent.angularSpeed = 540f;
            agent.stoppingDistance = 0.2f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            agent.enabled = false; // the server turns it on near players

            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.radius = f.radius;
            capsule.height = f.standHeight;
            capsule.center = new Vector3(0f, f.standHeight * 0.5f, 0f);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            // Exactly the player's greybox body (ProjectSetup.BuildBody), wearing its outfit from the pool at run time.
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            var outfitView = ProjectSetup.BuildBody(visual, balance);
            // On the phone to the police (GDD §9.1): a bright handset at the right ear, shown only then.
            var phone = ProjectSetup.Primitive(PrimitiveType.Cube, "Phone", visual, ProjectSetup.Mat("Grey_Phone", ReservedColours.Phone), false);
            phone.transform.localPosition = new Vector3(f.radius + 0.03f, f.standHeight * 0.86f, 0.02f);
            phone.transform.localScale = new Vector3(0.08f, 0.22f, 0.12f);
            phone.SetActive(false);

            var hitboxObject = new GameObject("Hitbox") { layer = Layers.Hitbox };
            hitboxObject.transform.SetParent(root.transform, false);
            var hitbox = hitboxObject.AddComponent<CapsuleCollider>();
            hitbox.isTrigger = true;
            hitbox.radius = f.radius;
            hitbox.height = f.standHeight;
            hitbox.center = new Vector3(0f, f.standHeight * 0.5f, 0f);

            root.AddComponent<NetworkObject>();
            var pedestrian = root.AddComponent<Pedestrian>();
            ProjectSetup.Set(pedestrian, "balance", balance);
            ProjectSetup.Set(pedestrian, "agent", agent);
            ProjectSetup.Set(pedestrian, "body", capsule);
            ProjectSetup.Set(pedestrian, "visual", visual);
            ProjectSetup.Set(pedestrian, "outfitView", outfitView);
            ProjectSetup.Set(pedestrian, "outfits", OutfitSetup.CreateDefs());
            ProjectSetup.Set(pedestrian, "phone", phone);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PedestrianPath);
            Object.DestroyImmediate(root);
            ProjectSetup.RegisterNetworkPrefab(prefab);
            AssetDatabase.SaveAssets();
            return prefab;
        }

        /// <summary>
        /// An AI police officer on foot (GDD §9.3): the same body as a player's and a pedestrian's, dressed in plain police
        /// blue at run time, moved by a NavMeshAgent the server turns on near players, with a greybox taser and pistol in
        /// the right hand that are shown only while drawn (a drawn weapon panics pedestrians, GDD §9.1).
        /// </summary>
        [MenuItem("Steal and Run/Setup/Police Unit Prefab", priority = 48)]
        public static PoliceUnit BuildPoliceUnitPrefab()
        {
            var balance = ProjectSetup.CreateBalance();
            var f = balance.onFoot;
            var catalog = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(WeaponSetup.CatalogPath);
            if (catalog == null) catalog = WeaponSetup.CreateDefs();
            var tracer = AssetDatabase.LoadAssetAtPath<Material>(TracerPath);
            if (tracer == null)
            {
                ProjectSetup.BuildPlayerPrefab(); // makes the tracer material
                tracer = AssetDatabase.LoadAssetAtPath<Material>(TracerPath);
            }
            ProjectSetup.EnsureFolder(PrefabDir);

            var root = new GameObject("PoliceUnit") { layer = Layers.AI };
            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = f.radius;
            agent.height = f.standHeight;
            agent.speed = f.walkSpeed;
            agent.acceleration = 12f;
            agent.angularSpeed = 540f;
            agent.stoppingDistance = 0.2f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            agent.enabled = false; // the server turns it on near players

            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.radius = f.radius;
            capsule.height = f.standHeight;
            capsule.center = new Vector3(0f, f.standHeight * 0.5f, 0f);
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            // Exactly the player's greybox body (ProjectSetup.BuildBody); PoliceUnit shows it in police blue at run time.
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            var outfitView = ProjectSetup.BuildBody(visual, balance);
            // Where a player holds a gun, sized like the weapon; PoliceUnit shows the one drawn, if any.
            var taser = HandModel("Taser", visual, ProjectSetup.Mat("Grey_PoliceTaser", new Color(0.98f, 0.9f, 0.2f), 0.4f),
                catalog.Get(catalog.IndexOf("weapon.taser")), f);
            var pistol = HandModel("Pistol", visual, ProjectSetup.Mat("Grey_PolicePistol", new Color(0.16f, 0.16f, 0.18f), 0.4f),
                catalog.Get(catalog.IndexOf("weapon.pistol")), f);
            ProjectSetup.SetArray(outfitView.GetComponent<StealAndRun.Player.BodyAnimator>(), "held", taser, pistol);

            var hitboxObject = new GameObject("Hitbox") { layer = Layers.Hitbox };
            hitboxObject.transform.SetParent(root.transform, false);
            var hitbox = hitboxObject.AddComponent<CapsuleCollider>();
            hitbox.isTrigger = true;
            hitbox.radius = f.radius;
            hitbox.height = f.standHeight;
            hitbox.center = new Vector3(0f, f.standHeight * 0.5f, 0f);

            root.AddComponent<NetworkObject>();
            var unit = root.AddComponent<PoliceUnit>();
            ProjectSetup.Set(unit, "balance", balance);
            ProjectSetup.Set(unit, "agent", agent);
            ProjectSetup.Set(unit, "body", capsule);
            ProjectSetup.Set(unit, "hitbox", hitbox);
            ProjectSetup.Set(unit, "visual", visual);
            ProjectSetup.Set(unit, "outfitView", outfitView);
            ProjectSetup.Set(unit, "taserModel", taser);
            ProjectSetup.Set(unit, "pistolModel", pistol);
            ProjectSetup.Set(unit, "catalog", catalog);
            ProjectSetup.Set(unit, "tracerMaterial", tracer);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PolicePath);
            Object.DestroyImmediate(root);
            ProjectSetup.RegisterNetworkPrefab(prefab);
            AssetDatabase.SaveAssets();
            return prefab.GetComponent<PoliceUnit>();
        }

        /// <summary>A weapon in the right hand, where the player's gun sits (ProjectSetup.BuildPlayerPrefab), hidden.</summary>
        static GameObject HandModel(string name, Transform visual, Material material, WeaponDef def, Balance.OnFoot f)
        {
            if (def == null) Debug.LogError($"[Setup] No weapon def for the police {name}: run Weapon Definitions first.");
            var model = ProjectSetup.Primitive(PrimitiveType.Cube, name, ProjectSetup.RightHand(visual), material, false);
            model.transform.localPosition = ProjectSetup.HandHold;   // in the right hand (BodyAnimator raises the arm)
            model.transform.localRotation = ProjectSetup.HandTurn;
            if (def != null && def.model != null)
            {
                // The gun model (Props.fbx): dark metal with this weapon's colour as the accent.
                model.GetComponent<MeshFilter>().sharedMesh = def.model;
                model.GetComponent<MeshRenderer>().sharedMaterials = new[] { ProjectSetup.GunMetal(), material };
            }
            else if (def != null) model.transform.localScale = def.modelSize;
            model.SetActive(false);
            return model;
        }

        /// <summary>Sidewalks either side of the Sandbox road loop, a crossing in the middle of each side, and the walkers.</summary>
        public static void AddSandboxPedestrians(Transform world)
        {
            var prefab = BuildPedestrianPrefab();
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            var paving = ProjectSetup.Mat("Grey_Sidewalk", new Color(0.62f, 0.62f, 0.6f));
            var zebra = ProjectSetup.Mat("Grey_Crossing", new Color(0.92f, 0.92f, 0.9f));

            var walks = new GameObject("Sidewalks").transform;
            walks.SetParent(world, false);
            foreach (float d in new[] { InnerRing, OuterRing })
            {
                ProjectSetup.Deco($"Sidewalk_N_{d}", walks, new Vector3(0f, 0.015f, d), new Vector3(2f * d + SidewalkWidth, 0.02f, SidewalkWidth), paving);
                ProjectSetup.Deco($"Sidewalk_S_{d}", walks, new Vector3(0f, 0.015f, -d), new Vector3(2f * d + SidewalkWidth, 0.02f, SidewalkWidth), paving);
                ProjectSetup.Deco($"Sidewalk_E_{d}", walks, new Vector3(d, 0.015f, 0f), new Vector3(SidewalkWidth, 0.02f, 2f * d - SidewalkWidth), paving);
                ProjectSetup.Deco($"Sidewalk_W_{d}", walks, new Vector3(-d, 0.015f, 0f), new Vector3(SidewalkWidth, 0.02f, 2f * d - SidewalkWidth), paving);
            }
            // Zebra crossings: bars along the traffic, stepped over one by one.
            float across = OuterRing - InnerRing - SidewalkWidth; // 10 m of road
            for (int side = 0; side < 4; side++)
            {
                var rot = Quaternion.Euler(0f, side * 90f, 0f);
                for (int k = 0; k < 8; k++)
                {
                    float z = RoadEdgeInner + 0.6f + k * (across - 1.2f) / 7f;
                    var bar = ProjectSetup.Deco($"Crossing_{side}_{k}", walks, rot * new Vector3(0f, 0.03f, z), new Vector3(SidewalkWidth, 0.02f, 0.6f), zebra);
                    bar.transform.rotation = rot;
                }
            }

            // The graph: each ring in order N, NE, E, SE, S, SW, W, NW, with points every ~9 m between them (as the City
            // has a point at every cell): a walker heads for the next point along the sidewalk, not a corner 54 m off,
            // so the NavMesh's path there stays on the sidewalk. Crossings join the middles of the sides.
            const int Pieces = 6;
            var ring = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(1, -1), new Vector2(0, -1), new Vector2(-1, -1), new Vector2(-1, 0), new Vector2(-1, 1) };
            var nodes = new System.Collections.Generic.List<Vector3>();
            var links = new System.Collections.Generic.List<Vector2Int>();
            var middles = new int[2, 4];
            float[] rings = { InnerRing, OuterRing };
            for (int r = 0; r < 2; r++)
            {
                int first = nodes.Count;
                for (int i = 0; i < 8; i++)
                {
                    if (i % 2 == 0) middles[r, i / 2] = nodes.Count;
                    Vector3 a = new Vector3(ring[i].x, 0f, ring[i].y) * rings[r];
                    Vector3 b = new Vector3(ring[(i + 1) % 8].x, 0f, ring[(i + 1) % 8].y) * rings[r];
                    for (int k = 0; k < Pieces; k++) nodes.Add(Vector3.Lerp(a, b, k / (float)Pieces));
                }
                int count = nodes.Count - first;
                for (int i = 0; i < count; i++) links.Add(new Vector2Int(first + i, first + (i + 1) % count));
            }
            for (int m = 0; m < 4; m++) links.Add(new Vector2Int(middles[0, m], middles[1, m]));
            AddPedestrians(nodes.ToArray(), links);
        }

        /// <summary>The sidewalk graph (<paramref name="nodes"/>, two-way <paramref name="links"/>) and the pedestrians' spawner on it.</summary>
        internal static void AddPedestrians(Vector3[] nodes, System.Collections.Generic.List<Vector2Int> links)
        {
            var prefab = BuildPedestrianPrefab();
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            var graphObject = new GameObject("SidewalkGraph");
            var graph = graphObject.AddComponent<SidewalkGraph>();
            var so = new SerializedObject(graph);
            var nodeArray = so.FindProperty("nodes");
            nodeArray.arraySize = nodes.Length;
            for (int i = 0; i < nodes.Length; i++) nodeArray.GetArrayElementAtIndex(i).vector3Value = nodes[i];
            var linkArray = so.FindProperty("links");
            linkArray.arraySize = links.Count;
            for (int i = 0; i < links.Count; i++) linkArray.GetArrayElementAtIndex(i).vector2IntValue = links[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            var spawnerObject = new GameObject("PedestrianSpawner");
            var spawner = spawnerObject.AddComponent<PedestrianSpawner>();
            ProjectSetup.Set(spawner, "balance", balance);
            ProjectSetup.Set(spawner, "prefab", prefab.GetComponent<Pedestrian>());
            ProjectSetup.Set(spawner, "graph", graph);
        }

        /// <summary>
        /// The AI officers' spawner for the Sandbox (GDD §9.3): four Station points beside the human cops' own, on which
        /// it puts police.footUnits officers once the server is listening.
        /// </summary>
        /// <summary>The AI officers' cruiser (GDD §9.3): the Cruiser prefab, which VehicleSetup gives a PoliceCruiser.</summary>
        internal static PoliceCruiser CruiserPrefab()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Prefabs/Vehicles/Vehicle_Cruiser.prefab");
            var cruiser = go != null ? go.GetComponent<PoliceCruiser>() : null;
            if (cruiser == null) throw new System.InvalidOperationException("Vehicle_Cruiser.prefab has no PoliceCruiser: run Setup/Vehicle Prefabs first");
            return cruiser;
        }

        internal static void AddSandboxPolice()
        {
            var spawns = System.Array.ConvertAll(PoliceSpawnZ, z => (new Vector3(PoliceSpawnX, 0.05f, z), PoliceSpawnYaw));
            AddPolice(spawns, Roadblocks, null);
        }

        /// <summary>
        /// The AI officers' spawner and the dispatcher: officers start at <paramref name="spawns"/>; roadblocks stand at
        /// <paramref name="roadblocks"/> (made here) or at <paramref name="roadblockPlaces"/> (already in the scene).
        /// </summary>
        internal static void AddPolice((Vector3 at, float yaw)[] spawns, (string name, Vector3 at, float yaw)[] roadblocks, Transform[] roadblockPlaces)
        {
            var prefab = BuildPoliceUnitPrefab();
            var balance = ProjectSetup.CreateBalance();

            var spawnerObject = new GameObject("PoliceSpawner");
            var spawner = spawnerObject.AddComponent<PoliceSpawner>();
            var points = new Transform[spawns.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var p = new GameObject($"Police_Spawn_{i + 1}").transform;
                p.SetParent(spawnerObject.transform, false);
                p.SetPositionAndRotation(spawns[i].at, Quaternion.Euler(0f, spawns[i].yaw, 0f));
                points[i] = p;
            }

            ProjectSetup.Set(spawner, "balance", balance);
            ProjectSetup.Set(spawner, "prefab", prefab);
            ProjectSetup.Set(spawner, "cruiserPrefab", CruiserPrefab());
            var so = new SerializedObject(spawner);
            var pointArray = so.FindProperty("points");
            if (pointArray == null) throw new System.InvalidOperationException("PoliceSpawner has no serialized field 'points'");
            pointArray.arraySize = points.Length;
            for (int i = 0; i < points.Length; i++) pointArray.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            // The dispatcher (GDD §9.3) and the Sandbox's roadblock places: on the ring road (lanes 2.5 m either side of
            // its middle line), away from the junctions, the Station and the robbers' base. One cruiser across each lane.
            var dispatcher = spawnerObject.AddComponent<PoliceDispatcher>();
            ProjectSetup.Set(dispatcher, "balance", balance);
            ProjectSetup.Set(dispatcher, "spawner", spawner);
            var places = roadblockPlaces ?? new Transform[roadblocks.Length];
            for (int i = 0; roadblockPlaces == null && i < places.Length; i++)
            {
                var (name, at, yaw) = roadblocks[i];
                var place = new GameObject("Roadblock_" + name).transform;
                place.SetParent(spawnerObject.transform, false);
                place.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f)); // facing along the road
                for (int lane = 0; lane < 2; lane++)
                {
                    var car = new GameObject($"Car_{lane + 1}").transform;
                    car.SetParent(place, false);
                    car.localPosition = new Vector3(lane == 0 ? -2.5f : 2.5f, 0f, 0f);
                    car.localRotation = Quaternion.Euler(0f, 90f, 0f); // across the road
                }
                places[i] = place;
            }
            var dso = new SerializedObject(dispatcher);
            var placeArray = dso.FindProperty("roadblockPoints");
            if (placeArray == null) throw new System.InvalidOperationException("PoliceDispatcher has no serialized field 'roadblockPoints'");
            placeArray.arraySize = places.Length;
            for (int i = 0; i < places.Length; i++) placeArray.GetArrayElementAtIndex(i).objectReferenceValue = places[i];
            dso.ApplyModifiedPropertiesWithoutUndo();
        }

        // Where the Sandbox's roadblocks can stand: the middle of the ring's north, south and east roads.
        static readonly (string name, Vector3 at, float yaw)[] Roadblocks =
        {
            ("North", new Vector3(0f, 0.05f, 60f), 90f),
            ("South", new Vector3(-25f, 0.05f, -60f), 90f),
            ("East", new Vector3(60f, 0.05f, -25f), 0f),
        };
    }
}

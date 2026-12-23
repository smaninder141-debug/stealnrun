using System.IO;
using StealAndRun.Vehicles;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>Creates the vehicle definitions (GDD §7) and their greybox prefabs.</summary>
    public static class VehicleSetup
    {
        const string DefDir = ProjectSetup.Root + "/Data/Vehicles";
        const string PrefabDir = ProjectSetup.Root + "/Prefabs/Vehicles";
        const string PhysicsMaterialPath = ProjectSetup.Root + "/Data/Vehicles/VehicleBody.physicMaterial";

        // GDD dots → numbers.
        static readonly float[] Accel = { 0f, 3.5f, 5f, 6.5f, 8.5f, 11f };
        static readonly float[] Grip = { 0f, 1.3f, 1.6f, 1.9f, 2.3f, 2.6f };

        struct Row
        {
            public string name; public bool police; public Color color; public Vector3 size; public float mass;
            public float top; public int accel, handling; public float durability; public int seats, trunk, chop;
        }

        static readonly Row[] Rows =
        {
            new Row { name = "Compact", color = new Color(0.85f, 0.80f, 0.30f), size = new Vector3(1.75f, 1.45f, 3.8f), mass = 1050, top = 130, accel = 3, handling = 4, durability = 700, seats = 4, trunk = 2, chop = 800 },
            new Row { name = "Sedan", color = new Color(0.55f, 0.60f, 0.68f), size = new Vector3(1.9f, 1.45f, 4.6f), mass = 1350, top = 150, accel = 3, handling = 3, durability = 900, seats = 4, trunk = 3, chop = 1400 },
            new Row { name = "Muscle", color = new Color(0.75f, 0.25f, 0.15f), size = new Vector3(1.95f, 1.35f, 4.8f), mass = 1550, top = 180, accel = 4, handling = 2, durability = 900, seats = 2, trunk = 2, chop = 2600 },
            new Row { name = "Sports", color = new Color(0.90f, 0.15f, 0.20f), size = new Vector3(1.95f, 1.2f, 4.4f), mass = 1250, top = 200, accel = 5, handling = 4, durability = 600, seats = 2, trunk = 1, chop = 4000 },
            new Row { name = "SUV", color = new Color(0.25f, 0.35f, 0.28f), size = new Vector3(2.05f, 1.8f, 4.8f), mass = 2000, top = 145, accel = 2, handling = 2, durability = 1300, seats = 5, trunk = 4, chop = 2000 },
            new Row { name = "Pickup", color = new Color(0.50f, 0.38f, 0.25f), size = new Vector3(2.05f, 1.8f, 5.3f), mass = 2100, top = 135, accel = 2, handling = 2, durability = 1200, seats = 4, trunk = 5, chop = 1600 },
            new Row { name = "Van", color = new Color(0.88f, 0.88f, 0.85f), size = new Vector3(2.1f, 2.2f, 5.4f), mass = 2300, top = 120, accel = 1, handling = 1, durability = 1400, seats = 6, trunk = 8, chop = 1800 },
            new Row { name = "Cruiser", police = true, color = new Color(0.12f, 0.16f, 0.35f), size = new Vector3(1.95f, 1.45f, 4.8f), mass = 1500, top = 185, accel = 4, handling = 4, durability = 1100, seats = 4, trunk = 3, chop = 0 },
            new Row { name = "PoliceSUV", police = true, color = new Color(0.12f, 0.16f, 0.35f), size = new Vector3(2.05f, 1.8f, 4.9f), mass = 2100, top = 160, accel = 3, handling = 3, durability = 1600, seats = 5, trunk = 4, chop = 0 },
        };

        // Parked in the Sandbox since roadmap M2.1.
        static readonly string[] PrefabNames = { "Sedan", "Sports", "Van", "Cruiser" };
        /// <summary>The everyday cars AI traffic drives (roadmap M7.2).</summary>
        public static readonly string[] TrafficNames = { "Compact", "Sedan", "SUV", "Pickup", "Van", "Muscle" };
        static readonly string[] BuiltNames = { "Sedan", "Sports", "Van", "Cruiser", "Compact", "SUV", "Pickup", "Muscle" };

        public static string DefPath(string name) => $"{DefDir}/{name}.asset";
        public static string PrefabPath(string name) => $"{PrefabDir}/Vehicle_{name}.prefab";

        [MenuItem("Steal and Run/Setup/Vehicle Definitions", priority = 22)]
        public static void CreateDefs()
        {
            ProjectSetup.EnsureFolder(DefDir);
            foreach (var r in Rows)
            {
                var def = AssetDatabase.LoadAssetAtPath<VehicleDef>(DefPath(r.name));
                if (def != null) continue; // never overwrite tuned values
                def = ScriptableObject.CreateInstance<VehicleDef>();
                def.id = "vehicle." + r.name.ToLowerInvariant();
                def.displayName = r.name == "PoliceSUV" ? "Police SUV" : r.name == "Cruiser" ? "Police Cruiser" : r.name;
                def.police = r.police;
                def.bodyColor = r.color;
                def.size = r.size;
                def.mass = r.mass;
                def.topSpeedKmh = r.top;
                def.acceleration = Accel[r.accel];
                def.grip = Grip[r.handling];
                def.brake = 12f + r.handling;
                def.steerAngleLowSpeed = 30f + r.handling * 2f;
                def.durability = r.durability;
                def.seats = r.seats;
                def.trunkBags = r.trunk;
                def.chopValue = r.chop;
                AssetDatabase.CreateAsset(def, DefPath(r.name));
            }
        }

        [MenuItem("Steal and Run/Setup/Vehicle Prefabs", priority = 42)]
        public static void BuildPrefabs()
        {
            CreateDefs();
            var balance = ProjectSetup.CreateBalance();
            ProjectSetup.EnsureFolder(PrefabDir);

            var physicsMaterial = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(PhysicsMaterialPath);
            if (physicsMaterial == null)
            {
                physicsMaterial = new PhysicsMaterial("VehicleBody")
                {
                    dynamicFriction = 0.05f, staticFriction = 0.05f, bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum,
                };
                AssetDatabase.CreateAsset(physicsMaterial, PhysicsMaterialPath);
            }

            // See-through glass, so who is in a car can be seen (drivers matter in a chase).
            var glass = ProjectSetup.Transparent(ProjectSetup.Mat("Grey_Glass", new Color(0.12f, 0.17f, 0.22f, 0.45f), 0.9f));
            var tyre = ProjectSetup.Mat("Grey_Tyre", new Color(0.06f, 0.06f, 0.06f));
            var rim = ProjectSetup.Mat("Car_Rim", new Color(0.55f, 0.57f, 0.6f), 0.6f);
            var trim = ProjectSetup.Mat("Car_Trim", new Color(0.07f, 0.07f, 0.08f), 0.3f);
            var headlight = ProjectSetup.Mat("Car_Headlight", new Color(1f, 0.96f, 0.82f), 0.8f);
            var taillight = ProjectSetup.Mat("Car_Taillight", new Color(0.75f, 0.06f, 0.05f), 0.7f);
            var smokeMat = ProjectSetup.Mat("Grey_Smoke", new Color(0.25f, 0.25f, 0.25f));
            var lightBar = ProjectSetup.Mat("Grey_LightBar", new Color(0.2f, 0.4f, 1f), 0.6f);
            var alarmLight = ProjectSetup.Mat("Grey_AlarmLight", new Color(1f, 0.7f, 0.1f), 0.6f);

            foreach (string name in BuiltNames)
            {
                var def = AssetDatabase.LoadAssetAtPath<VehicleDef>(DefPath(name));
                var paint = ProjectSetup.Mat("Vehicle_" + name, def.bodyColor, 0.5f);
                Vector3 size = def.size;
                const float clearance = 0.3f;
                float bodyHeight = size.y - clearance;

                var root = new GameObject("Vehicle_" + name) { layer = Layers.Vehicle };

                var rb = root.AddComponent<Rigidbody>();
                rb.mass = def.mass;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.angularDamping = 1.5f;
                rb.linearDamping = 0f;

                var box = root.AddComponent<BoxCollider>();
                // The solid body starts well above a curb (0.15 m) even with the nose dipped under braking: curbs are
                // the wheels' business (the raycast suspension rides up them), not a wall for the body to hit.
                const float colliderBottom = 0.45f;
                box.center = new Vector3(0f, colliderBottom + (size.y - colliderBottom) * 0.5f, 0f);
                box.size = new Vector3(size.x, size.y - colliderBottom, size.z);
                box.sharedMaterial = physicsMaterial;

                // Pedestrians walk round a parked car (the server turns this on: Vehicle.OnNetworkSpawn).
                var obstacle = root.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
                obstacle.center = box.center;
                obstacle.size = box.size;
                obstacle.carving = true;
                obstacle.carveOnlyStationary = true;

                var visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);

                float lowerHeight = bodyHeight * 0.5f;
                // The car model (Tools/Blender/cars.py, built to this row's size): the painted body, its details
                // (glass, trim, lights) and four wheels.
                var body = ModelLibrary.Place("Body", visual, ModelLibrary.Mesh("Cars", name + "_Body"), Vector3.zero, Quaternion.identity, paint);
                ModelLibrary.Place("Details", visual, ModelLibrary.Mesh("Cars", name + "_Details"), Vector3.zero, Quaternion.identity,
                    glass, trim, headlight, taillight);

                float wx = def.Track * 0.5f, wz = def.WheelBase * 0.5f;
                var wheelMesh = ModelLibrary.Mesh("Cars", "Wheel");
                for (int i = 0; i < 4; i++)
                    ModelLibrary.Place("Wheel_" + i, visual, wheelMesh, new Vector3(i % 2 == 0 ? -wx : wx, 0.35f, i < 2 ? wz : -wz),
                        Quaternion.identity, tyre, rim);

                GameObject bar = null;
                if (def.police)
                {
                    bar = ProjectSetup.Primitive(PrimitiveType.Cube, "LightBar", visual, lightBar, false);
                    bar.transform.localPosition = new Vector3(0f, size.y + 0.08f, -size.z * 0.05f);
                    bar.transform.localScale = new Vector3(size.x * 0.6f, 0.16f, 0.3f);
                }

                // Everyday cars flash their lights while the car alarm rings (GDD §7; the sound comes in phase C).
                GameObject alarmLights = null;
                if (!def.police)
                {
                    alarmLights = new GameObject("AlarmLights");
                    alarmLights.transform.SetParent(visual, false);
                    float lx = size.x * 0.5f - 0.3f, ly = clearance + lowerHeight * 0.7f, lz = size.z * 0.5f + 0.02f;
                    for (int i = 0; i < 4; i++)
                    {
                        var lamp = ProjectSetup.Primitive(PrimitiveType.Cube, "Lamp_" + i, alarmLights.transform, alarmLight, false);
                        lamp.transform.localPosition = new Vector3(i % 2 == 0 ? -lx : lx, ly, i < 2 ? lz : -lz);
                        lamp.transform.localScale = new Vector3(0.4f, 0.16f, 0.06f);
                    }
                    alarmLights.SetActive(false);
                }

                var smoke = ProjectSetup.Primitive(PrimitiveType.Sphere, "Smoke", visual, smokeMat, false);
                smoke.transform.localPosition = new Vector3(0f, clearance + lowerHeight + 0.5f, size.z * 0.38f);
                smoke.transform.localScale = new Vector3(0.9f, 1.3f, 0.9f);
                smoke.SetActive(false);

                foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layers.Vehicle;

                var networkObject = root.AddComponent<NetworkObject>();
                networkObject.DontDestroyWithOwner = true;
                var nt = root.AddComponent<NetworkTransform>();
                nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
                nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
                nt.Interpolate = true;
                root.AddComponent<NetworkRigidbody>();

                var motor = root.AddComponent<VehicleMotor>();
                var health = root.AddComponent<VehicleHealth>();
                var vehicle = root.AddComponent<Vehicle>();
                var trunk = root.AddComponent<Trunk>();
                var search = root.AddComponent<TrunkSearch>();

                ProjectSetup.Set(motor, "def", def);
                ProjectSetup.Set(motor, "balance", balance);
                ProjectSetup.Set(health, "def", def);
                ProjectSetup.Set(health, "balance", balance);
                ProjectSetup.Set(health, "motor", motor);
                ProjectSetup.Set(health, "vehicle", vehicle);
                ProjectSetup.Set(health, "smoke", smoke);
                ProjectSetup.Set(health, "bodyRenderer", body.GetComponent<Renderer>());
                ProjectSetup.Set(vehicle, "def", def);
                ProjectSetup.Set(vehicle, "balance", balance);
                ProjectSetup.Set(vehicle, "motor", motor);
                ProjectSetup.Set(vehicle, "health", health);
                ProjectSetup.Set(trunk, "def", def);
                ProjectSetup.Set(trunk, "vehicle", vehicle);
                ProjectSetup.Set(trunk, "balance", balance);
                ProjectSetup.Set(search, "balance", balance);
                ProjectSetup.Set(search, "vehicle", vehicle);
                ProjectSetup.Set(search, "trunk", trunk);

                if (def.police)
                {
                    // The siren (GDD §5): AI traffic pulls over for it.
                    var siren = root.AddComponent<Siren>();
                    ProjectSetup.Set(siren, "vehicle", vehicle);
                    ProjectSetup.Set(siren, "lightBar", bar.GetComponent<Renderer>());

                    // An AI officer may have it as its own cruiser (GDD §9.3): the lanes driver for patrol, and the
                    // officer's own driving for the rest. A player's police car has neither switched on.
                    var traffic = root.AddComponent<StealAndRun.AI.TrafficCar>();
                    ProjectSetup.Set(traffic, "balance", balance);
                    ProjectSetup.Set(traffic, "vehicle", vehicle);
                    ProjectSetup.Set(traffic, "motor", motor);
                    ProjectSetup.Set(traffic, "health", health);
                    var cruiser = root.AddComponent<StealAndRun.AI.PoliceCruiser>();
                    ProjectSetup.Set(cruiser, "balance", balance);
                    ProjectSetup.Set(cruiser, "vehicle", vehicle);
                    ProjectSetup.Set(cruiser, "motor", motor);
                    ProjectSetup.Set(cruiser, "health", health);
                    ProjectSetup.Set(cruiser, "traffic", traffic);
                    ProjectSetup.Set(cruiser, "siren", siren);
                }
                else
                {
                    // Any everyday car can have an AI driver (GDD §9.1).
                    var traffic = root.AddComponent<StealAndRun.AI.TrafficCar>();
                    ProjectSetup.Set(traffic, "balance", balance);
                    ProjectSetup.Set(traffic, "vehicle", vehicle);
                    ProjectSetup.Set(traffic, "motor", motor);
                    ProjectSetup.Set(traffic, "health", health);

                    // ... and can be stolen: hotwired when parked, carjacked when driven (GDD §7).
                    var theft = root.AddComponent<CarTheft>();
                    ProjectSetup.Set(theft, "balance", balance);
                    ProjectSetup.Set(theft, "vehicle", vehicle);
                    ProjectSetup.Set(theft, "traffic", traffic);
                    ProjectSetup.Set(theft, "alarmLights", alarmLights);
                }

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(name));
                Object.DestroyImmediate(root);
                ProjectSetup.RegisterNetworkPrefab(prefab);
            }
        }

        /// <summary>The Sandbox's locked parked cars, for hotwiring (roadmap M7.4).</summary>
        public static readonly string[] ParkedNames = { "Compact", "SUV", "Pickup", "Muscle" };

        /// <summary>
        /// Adds a VehicleSpawner to the scene being built: the open dev lot of four cars, and four locked parked
        /// cars to hotwire.
        /// </summary>
        public static void AddSandboxVehicles()
        {
            if (!File.Exists(PrefabPath(PrefabNames[0]))) BuildPrefabs();

            var root = new GameObject("VehicleSpawner");
            var spawner = root.AddComponent<VehicleSpawner>();
            var so = new SerializedObject(spawner);
            var entries = so.FindProperty("entries");
            entries.arraySize = PrefabNames.Length + ParkedNames.Length;
            for (int i = 0; i < PrefabNames.Length; i++)
                // The dev lot, open: side by side on the open ground east of the centre, noses north, 150 m of clear run ahead.
                Entry(entries.GetArrayElementAtIndex(i), root.transform, "Park_" + PrefabNames[i], PrefabNames[i], new Vector3(43f + i * 4f, 0.2f, -50f), false);
            for (int i = 0; i < ParkedNames.Length; i++)
                // Locked, in a row by the north road's inner sidewalk, where passers-by see them.
                Entry(entries.GetArrayElementAtIndex(PrefabNames.Length + i), root.transform, "Parked_" + ParkedNames[i], ParkedNames[i],
                    new Vector3(-34f + i * 4.5f, 0.2f, 46f), true);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>A VehicleSpawner with open cars at <paramref name="open"/> and locked parked cars at <paramref name="locked"/> (prefab name, place, yaw).</summary>
        public static void AddVehicles((string prefab, Vector3 at, float yaw)[] open, (string prefab, Vector3 at, float yaw)[] locked)
        {
            if (!File.Exists(PrefabPath(PrefabNames[0]))) BuildPrefabs();
            var root = new GameObject("VehicleSpawner");
            var spawner = root.AddComponent<VehicleSpawner>();
            var so = new SerializedObject(spawner);
            var entries = so.FindProperty("entries");
            entries.arraySize = open.Length + locked.Length;
            for (int i = 0; i < open.Length + locked.Length; i++)
            {
                bool isLocked = i >= open.Length;
                var (prefab, at, yaw) = isLocked ? locked[i - open.Length] : open[i];
                Entry(entries.GetArrayElementAtIndex(i), root.transform, (isLocked ? "Parked_" : "Park_") + prefab + "_" + i, prefab, at, isLocked);
                root.transform.GetChild(i).rotation = Quaternion.Euler(0f, yaw, 0f);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Entry(SerializedProperty entry, Transform parent, string pointName, string prefab, Vector3 position, bool locked)
        {
            var point = new GameObject(pointName).transform;
            point.SetParent(parent, false);
            point.position = position;
            point.rotation = Quaternion.identity;
            entry.FindPropertyRelative("prefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(prefab));
            entry.FindPropertyRelative("point").objectReferenceValue = point;
            entry.FindPropertyRelative("locked").boolValue = locked;
        }
    }
}

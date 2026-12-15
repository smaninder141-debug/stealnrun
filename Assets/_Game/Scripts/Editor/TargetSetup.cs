using System.IO;
using StealAndRun.Loot;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// Creates the robbery target definitions (GDD §4.1), their networked prefabs (clerk, register,
    /// alarm) and the greybox buildings they sit in.
    /// </summary>
    public static class TargetSetup
    {
        const string DefDir = ProjectSetup.Root + "/Data/Targets";
        const string PrefabDir = ProjectSetup.Root + "/Prefabs/Targets";
        const string StoreDefPath = DefDir + "/ConvenienceStore.asset";
        const string StorePrefabPath = PrefabDir + "/ConvenienceStore.prefab";
        const string BalancePath = ProjectSetup.Root + "/Data/Balance.asset";

        // Store layout, in the store's own space: the door faces -z.
        static readonly Vector3 StoreSize = new Vector3(10f, 3.5f, 8f);
        const float CounterZ = 1.4f;
        const float ClerkZ = 2.3f;

        [MenuItem("Steal and Run/Setup/Robbery Targets", priority = 44)]
        public static void BuildAll()
        {
            CreateDefs();
            BuildStorePrefab();
            AssetDatabase.SaveAssets();
        }

        public static void CreateDefs()
        {
            ProjectSetup.EnsureFolder(DefDir);
            if (AssetDatabase.LoadAssetAtPath<RobberyTargetDef>(StoreDefPath) != null) return; // never overwrite tuned values
            var def = ScriptableObject.CreateInstance<RobberyTargetDef>(); // field defaults are the GDD's numbers
            AssetDatabase.CreateAsset(def, StoreDefPath);
        }

        public static GameObject BuildStorePrefab()
        {
            CreateDefs();
            var def = AssetDatabase.LoadAssetAtPath<RobberyTargetDef>(StoreDefPath);
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            var bagPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSetup.BagPrefabPath);
            if (bagPrefab == null) bagPrefab = ProjectSetup.BuildLootBagPrefab();

            var skin = ProjectSetup.Mat("Grey_Clerk", new Color(0.85f, 0.65f, 0.45f));
            var shirt = ProjectSetup.Mat("Grey_ClerkShirt", new Color(0.2f, 0.55f, 0.35f));
            var beaconMat = ProjectSetup.Mat("Grey_AlarmBeacon", new Color(0.35f, 0.08f, 0.08f));

            var root = new GameObject("ConvenienceStore");
            root.AddComponent<NetworkObject>();
            var store = root.AddComponent<ConvenienceStore>();

            // Clerk stand-in behind the counter, facing the door.
            var clerk = new GameObject("Clerk (stand-in)").transform;
            clerk.SetParent(root.transform, false);
            clerk.localPosition = new Vector3(0f, 0f, ClerkZ);
            clerk.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var body = ProjectSetup.Primitive(PrimitiveType.Capsule, "Body", clerk, shirt, true);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
            body.layer = Layers.AI;
            var head = ProjectSetup.Primitive(PrimitiveType.Sphere, "Head", clerk, skin, false);
            head.transform.localPosition = new Vector3(0f, 1.95f, 0f);
            head.transform.localScale = Vector3.one * 0.42f;
            var chest = new GameObject("Chest").transform;
            chest.SetParent(clerk, false);
            chest.localPosition = new Vector3(0f, 1.35f, 0f);
            var armLeft = Arm("ArmLeft", clerk, -0.45f, shirt);
            var armRight = Arm("ArmRight", clerk, 0.45f, shirt);

            // The bag appears on the customer side of the counter.
            var bagPoint = new GameObject("BagPoint").transform;
            bagPoint.SetParent(root.transform, false);
            bagPoint.localPosition = new Vector3(0f, 1.35f, CounterZ - 0.15f);

            // Alarm light above the door, outside.
            var beacon = ProjectSetup.Primitive(PrimitiveType.Cube, "AlarmBeacon", root.transform, beaconMat, false);
            beacon.transform.localPosition = new Vector3(0f, StoreSize.y + 0.35f, -StoreSize.z * 0.5f + 0.4f);
            beacon.transform.localScale = new Vector3(0.8f, 0.5f, 0.8f);

            ProjectSetup.Set(store, "def", def);
            ProjectSetup.Set(store, "balance", balance);
            ProjectSetup.Set(store, "bagPrefab", bagPrefab);
            ProjectSetup.Set(store, "bagPoint", bagPoint);
            ProjectSetup.Set(store, "clerkChest", chest);
            ProjectSetup.Set(store, "armLeft", armLeft);
            ProjectSetup.Set(store, "armRight", armRight);
            ProjectSetup.Set(store, "alarmBeacon", beacon.GetComponent<Renderer>());

            ProjectSetup.EnsureFolder(PrefabDir);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, StorePrefabPath);
            Object.DestroyImmediate(root);
            ProjectSetup.RegisterNetworkPrefab(prefab);
            return prefab;
        }

        /// <summary>A shoulder pivot with the arm hanging below it; rotating the pivot raises the arm.</summary>
        static Transform Arm(string name, Transform clerk, float x, Material material)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(clerk, false);
            pivot.localPosition = new Vector3(x, 1.6f, 0f);
            var arm = ProjectSetup.Primitive(PrimitiveType.Cube, "Arm", pivot, material, false);
            arm.transform.localPosition = new Vector3(0f, -0.35f, 0f);
            arm.transform.localScale = new Vector3(0.16f, 0.7f, 0.16f);
            return pivot;
        }

        /// <summary>The Sandbox's one store: a shell north of the test course, door facing the spawn ring.</summary>
        public static void AddSandboxTargets(Transform world)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StorePrefabPath);
            if (prefab == null) prefab = BuildStorePrefab();

            var wall = ProjectSetup.Mat("Grey_Store", new Color(0.78f, 0.80f, 0.72f));
            var fittings = ProjectSetup.Mat("Grey_StoreFittings", new Color(0.45f, 0.35f, 0.28f));
            var origin = new Vector3(0f, 0f, 18f);
            var shell = new GameObject("ConvenienceStore_Building").transform;
            shell.SetParent(world, false);

            float w = StoreSize.x, h = StoreSize.y, d = StoreSize.z, t = 0.3f, door = 2.4f, doorHeight = 2.5f;
            void Wall(string name, Vector3 centre, Vector3 size) =>
                ProjectSetup.Box(name, shell, origin + centre, size, wall, Layers.VisionBlocker);
            Wall("Back", new Vector3(0f, h * 0.5f, d * 0.5f), new Vector3(w, h, t));
            Wall("Left", new Vector3(-w * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d));
            Wall("Right", new Vector3(w * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d));
            float side = (w - door) * 0.5f;
            Wall("Front_L", new Vector3(-(door + side) * 0.5f, h * 0.5f, -d * 0.5f), new Vector3(side, h, t));
            Wall("Front_R", new Vector3((door + side) * 0.5f, h * 0.5f, -d * 0.5f), new Vector3(side, h, t));
            Wall("Front_OverDoor", new Vector3(0f, (doorHeight + h) * 0.5f, -d * 0.5f), new Vector3(door, h - doorHeight, t));
            Wall("Roof", new Vector3(0f, h + 0.1f, 0f), new Vector3(w + t, 0.2f, d + t));

            ProjectSetup.Box("Counter", shell, origin + new Vector3(0f, 0.5f, CounterZ), new Vector3(4f, 1f, 0.7f), fittings);
            ProjectSetup.Box("Shelf_L", shell, origin + new Vector3(-3.2f, 0.8f, -1f), new Vector3(0.6f, 1.6f, 3f), fittings);
            ProjectSetup.Box("Shelf_R", shell, origin + new Vector3(3.2f, 0.8f, -1f), new Vector3(0.6f, 1.6f, 3f), fittings);

            var root = new GameObject("TargetSpawner");
            var spawner = root.AddComponent<TargetSpawner>();
            var point = new GameObject("Target_ConvenienceStore").transform;
            point.SetParent(root.transform, false);
            point.position = origin;
            var so = new SerializedObject(spawner);
            var entries = so.FindProperty("entries");
            entries.arraySize = 1;
            entries.GetArrayElementAtIndex(0).FindPropertyRelative("prefab").objectReferenceValue = prefab;
            entries.GetArrayElementAtIndex(0).FindPropertyRelative("point").objectReferenceValue = point;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

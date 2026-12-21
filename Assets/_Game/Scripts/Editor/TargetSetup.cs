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
        const string JewelryDefPath = DefDir + "/JewelryStore.asset";
        const string JewelryPrefabPath = PrefabDir + "/JewelryStore.prefab";

        // Jewelry store layout, in its own space: the door faces -z; three cases down each side wall, the counter at the back.
        static readonly Vector3 JewelrySize = new Vector3(10f, 3.5f, 8f);
        static readonly Vector3 JewelrySandboxPosition = new Vector3(38f, 0f, -36f);
        const float CaseX = 3.9f;
        static readonly float[] CaseZ = { -1.8f, 0.2f, 2.2f };
        const float JewelryCounterZ = 3.1f;

        // Store layout, in the store's own space: the door faces -z.
        static readonly Vector3 StoreSize = new Vector3(10f, 3.5f, 8f);
        const float CounterZ = 1.4f;
        const float ClerkZ = 2.3f;

        [MenuItem("Steal and Run/Setup/Robbery Targets", priority = 44)]
        public static void BuildAll()
        {
            CreateDefs();
            BuildStorePrefab();
            BuildJewelryPrefab();
            AssetDatabase.SaveAssets();
        }

        static RobberyTargetDef JewelryDef()
        {
            ProjectSetup.EnsureFolder(DefDir);
            var def = AssetDatabase.LoadAssetAtPath<RobberyTargetDef>(JewelryDefPath);
            if (def != null) return def; // never overwrite tuned values
            def = ScriptableObject.CreateInstance<RobberyTargetDef>();
            // GDD §4.1: tier 2, six cases at 2 s each, 4 bags of $4,000, alarm on start, re-arms after 6 min.
            def.id = "target.jewelry_store";
            def.displayName = "Jewelry store";
            def.tier = 2;
            def.bags = 4;
            def.bagValue = 4000;
            def.category = LootCategory.Jewelry;
            def.workSeconds = 12f;
            def.alarmDelayMin = 0f;
            def.alarmDelayMax = 0f;
            def.rearmSeconds = 360f;
            AssetDatabase.CreateAsset(def, JewelryDefPath);
            return def;
        }

        public static GameObject BuildJewelryPrefab()
        {
            var def = JewelryDef();
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            var bagPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSetup.BagPrefabPath);
            if (bagPrefab == null) bagPrefab = ProjectSetup.BuildLootBagPrefab();

            var stand = ProjectSetup.Mat("Grey_CaseStand", new Color(0.2f, 0.2f, 0.24f));
            var glass = ProjectSetup.Mat("Grey_CaseGlass", new Color(0.6f, 0.85f, 0.95f), 0.8f);
            var gems = ProjectSetup.Mat("Grey_CaseGems", new Color(0.95f, 0.8f, 0.25f), 0.7f);
            var beaconMat = ProjectSetup.Mat("Grey_AlarmBeacon", new Color(0.35f, 0.08f, 0.08f));

            var root = new GameObject("JewelryStore");
            root.AddComponent<NetworkObject>();
            var store = root.AddComponent<JewelryStore>();

            var cases = new DisplayCase[CaseZ.Length * 2];
            for (int i = 0; i < cases.Length; i++)
            {
                float side = i < CaseZ.Length ? -1f : 1f;
                var holder = new GameObject("Case_" + (i + 1)).transform;
                holder.SetParent(root.transform, false);
                holder.localPosition = new Vector3(side * CaseX, 0f, CaseZ[i % CaseZ.Length]);

                var plinth = ProjectSetup.Primitive(PrimitiveType.Cube, "Stand", holder, stand, true);
                plinth.transform.localPosition = new Vector3(0f, 0.45f, 0f);
                plinth.transform.localScale = new Vector3(0.8f, 0.9f, 1.4f);
                var whole = new GameObject("Whole").transform;
                whole.SetParent(holder, false);
                var pane = ProjectSetup.Primitive(PrimitiveType.Cube, "Glass", whole, glass, false);
                pane.transform.localPosition = new Vector3(0f, 1.1f, 0f);
                pane.transform.localScale = new Vector3(0.8f, 0.4f, 1.4f);
                var loot = ProjectSetup.Primitive(PrimitiveType.Cube, "Jewelry", whole, gems, false);
                loot.transform.localPosition = new Vector3(0f, 1.0f, 0f);
                loot.transform.localScale = new Vector3(0.4f, 0.15f, 0.9f);
                var front = new GameObject("Front").transform;
                front.SetParent(holder, false);
                front.localPosition = new Vector3(-side * 1.0f, 0f, 0f);

                var c = root.AddComponent<DisplayCase>();
                ProjectSetup.Set(c, "balance", balance);
                ProjectSetup.Set(c, "store", store);
                ProjectSetup.Set(c, "front", front);
                ProjectSetup.Set(c, "whole", whole.gameObject);
                cases[i] = c;
            }

            // The bags appear on the customer side of the counter at the back.
            var bagPoint = new GameObject("BagPoint").transform;
            bagPoint.SetParent(root.transform, false);
            bagPoint.localPosition = new Vector3(0f, 0.6f, JewelryCounterZ - 1.1f);

            var beacon = ProjectSetup.Primitive(PrimitiveType.Cube, "AlarmBeacon", root.transform, beaconMat, false);
            beacon.transform.localPosition = new Vector3(0f, JewelrySize.y + 0.35f, -JewelrySize.z * 0.5f + 0.4f);
            beacon.transform.localScale = new Vector3(0.8f, 0.5f, 0.8f);

            ProjectSetup.Set(store, "def", def);
            ProjectSetup.Set(store, "balance", balance);
            ProjectSetup.Set(store, "bagPrefab", bagPrefab);
            ProjectSetup.Set(store, "bagPoint", bagPoint);
            ProjectSetup.Set(store, "alarmBeacon", beacon.GetComponent<Renderer>());
            var so = new SerializedObject(store);
            var list = so.FindProperty("cases");
            list.arraySize = cases.Length;
            for (int i = 0; i < cases.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = cases[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            ProjectSetup.EnsureFolder(PrefabDir);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, JewelryPrefabPath);
            Object.DestroyImmediate(root);
            ProjectSetup.RegisterNetworkPrefab(prefab);
            return prefab;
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

            // The jewelry store: a shell in the south-east of the block, door facing the south road.
            var jewelryPrefab = BuildJewelryPrefab();
            var jewelWall = ProjectSetup.Mat("Grey_Jewelry", new Color(0.72f, 0.68f, 0.82f));
            var jo = JewelrySandboxPosition;
            var jshell = new GameObject("JewelryStore_Building").transform;
            jshell.SetParent(world, false);
            w = JewelrySize.x; h = JewelrySize.y; d = JewelrySize.z;
            void JWall(string name, Vector3 centre, Vector3 size) =>
                ProjectSetup.Box(name, jshell, jo + centre, size, jewelWall, Layers.VisionBlocker);
            JWall("Back", new Vector3(0f, h * 0.5f, d * 0.5f), new Vector3(w, h, t));
            JWall("Left", new Vector3(-w * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d));
            JWall("Right", new Vector3(w * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d));
            JWall("Front_L", new Vector3(-(door + side) * 0.5f, h * 0.5f, -d * 0.5f), new Vector3(side, h, t));
            JWall("Front_R", new Vector3((door + side) * 0.5f, h * 0.5f, -d * 0.5f), new Vector3(side, h, t));
            JWall("Front_OverDoor", new Vector3(0f, (doorHeight + h) * 0.5f, -d * 0.5f), new Vector3(door, h - doorHeight, t));
            JWall("Roof", new Vector3(0f, h + 0.1f, 0f), new Vector3(w + t, 0.2f, d + t));
            ProjectSetup.Box("Counter", jshell, jo + new Vector3(0f, 0.5f, JewelryCounterZ), new Vector3(4f, 1f, 0.7f), fittings);

            var root = new GameObject("NetworkPlacer");
            var spawner = root.AddComponent<NetworkPlacer>();
            var so = new SerializedObject(spawner);
            var entries = so.FindProperty("entries");
            entries.arraySize = 2;
            void Place(int index, string name, GameObject what, Vector3 at)
            {
                var point = new GameObject(name).transform;
                point.SetParent(root.transform, false);
                point.position = at;
                entries.GetArrayElementAtIndex(index).FindPropertyRelative("prefab").objectReferenceValue = what;
                entries.GetArrayElementAtIndex(index).FindPropertyRelative("point").objectReferenceValue = point;
            }
            Place(0, "Target_ConvenienceStore", prefab, origin);
            Place(1, "Target_JewelryStore", jewelryPrefab, jo);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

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

        const string BankDefPath = DefDir + "/Bank.asset";
        const string BankPrefabPath = PrefabDir + "/Bank.prefab";
        // Bank layout, in its own space: the door faces -z. The lobby is the front half; the teller's counter runs
        // across the back left, the vault fills the back right behind a door.
        static readonly Vector3 BankSize = new Vector3(14f, 4.5f, 12f);
        static readonly Vector3 BankSandboxPosition = new Vector3(-34f, 0f, 5f);
        const float BankCounterZ = 0.5f;
        const float VaultFrontZ = 1f;
        const float VaultLeftX = 0f;
        const float VaultDoorX = 3.4f, VaultDoorWidth = 2f;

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
            BuildBankPrefab();
            AssetDatabase.SaveAssets();
        }

        static RobberyTargetDef BankDef()
        {
            ProjectSetup.EnsureFolder(DefDir);
            var def = AssetDatabase.LoadAssetAtPath<RobberyTargetDef>(BankDefPath);
            if (def != null) return def; // never overwrite tuned values
            def = ScriptableObject.CreateInstance<RobberyTargetDef>();
            // GDD §4.1: tier 3, the vault opens 60 s after the start, 10 bags of $6,000, silent alarm at 15 s, re-arms after 8 min.
            def.id = "target.bank";
            def.displayName = "Bank";
            def.tier = 3;
            def.bags = 10;
            def.bagValue = 6000;
            def.category = LootCategory.Cash;
            def.workSeconds = 60f;
            def.alarmDelayMin = 15f;
            def.alarmDelayMax = 15f;
            def.rearmSeconds = 480f;
            AssetDatabase.CreateAsset(def, BankDefPath);
            return def;
        }

        public static GameObject BuildBankPrefab()
        {
            var def = BankDef();
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            var bagPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSetup.BagPrefabPath);
            if (bagPrefab == null) bagPrefab = ProjectSetup.BuildLootBagPrefab();

            var skin = ProjectSetup.Mat("Grey_Clerk", new Color(0.85f, 0.65f, 0.45f));
            var shirt = ProjectSetup.Mat("Grey_TellerShirt", new Color(0.25f, 0.3f, 0.55f));
            var steel = ProjectSetup.Mat("Grey_VaultDoor", new Color(0.55f, 0.57f, 0.6f), 0.6f);

            var root = new GameObject("Bank");
            root.AddComponent<NetworkObject>();
            var bank = root.AddComponent<Bank>();

            // Teller behind the counter, facing the lobby.
            var teller = new GameObject("Teller (stand-in)").transform;
            teller.SetParent(root.transform, false);
            teller.localPosition = new Vector3(-3.5f, 0f, BankCounterZ + 1f);
            teller.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var body = ProjectSetup.Primitive(PrimitiveType.Capsule, "Body", teller, shirt, true);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
            body.layer = Layers.AI;
            var head = ProjectSetup.Primitive(PrimitiveType.Sphere, "Head", teller, skin, false);
            head.transform.localPosition = new Vector3(0f, 1.95f, 0f);
            head.transform.localScale = Vector3.one * 0.42f;
            var chest = new GameObject("Chest").transform;
            chest.SetParent(teller, false);
            chest.localPosition = new Vector3(0f, 1.35f, 0f);
            var armLeft = Arm("ArmLeft", teller, -0.45f, shirt);
            var armRight = Arm("ArmRight", teller, 0.45f, shirt);

            // The vault door fills the gap in the vault's front wall (the walls are the building's).
            var vaultDoor = ProjectSetup.Primitive(PrimitiveType.Cube, "VaultDoor", root.transform, steel, true);
            vaultDoor.transform.localPosition = new Vector3(VaultDoorX, 1.25f, VaultFrontZ);
            vaultDoor.transform.localScale = new Vector3(VaultDoorWidth, 2.5f, 0.4f);
            vaultDoor.layer = Layers.VisionBlocker;

            // The bags lie in a row across the vault floor.
            var bagPoint = new GameObject("BagPoint").transform;
            bagPoint.SetParent(root.transform, false);
            float vaultMiddle = (VaultLeftX + BankSize.x * 0.5f) * 0.5f;
            bagPoint.localPosition = new Vector3(vaultMiddle, 0.6f, (VaultFrontZ + BankSize.z * 0.5f) * 0.5f);

            ProjectSetup.Set(bank, "def", def);
            ProjectSetup.Set(bank, "balance", balance);
            ProjectSetup.Set(bank, "bagPrefab", bagPrefab);
            ProjectSetup.Set(bank, "bagPoint", bagPoint);
            ProjectSetup.Set(bank, "tellerChest", chest);
            ProjectSetup.Set(bank, "armLeft", armLeft);
            ProjectSetup.Set(bank, "armRight", armRight);
            ProjectSetup.Set(bank, "vaultDoor", vaultDoor);

            ProjectSetup.EnsureFolder(PrefabDir);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, BankPrefabPath);
            Object.DestroyImmediate(root);
            ProjectSetup.RegisterNetworkPrefab(prefab);
            return prefab;
        }

        /// <summary>The bank's building: shell, teller counter, the vault's walls (its door is the networked part's).</summary>
        static void AddBankBuilding(Transform world, Material fittings, (Vector3 at, float yaw) site)
        {
            var stone = ProjectSetup.Mat("Grey_Bank", new Color(0.82f, 0.78f, 0.66f));
            var vaultWall = ProjectSetup.Mat("Grey_VaultWall", new Color(0.4f, 0.42f, 0.45f));
            var o = Vector3.zero; // built in its own space, then put in place
            var shell = new GameObject("Bank_Building").transform;
            float w = BankSize.x, h = BankSize.y, d = BankSize.z, t = 0.3f, door = 3f, doorHeight = 2.8f;
            void Wall(string name, Vector3 centre, Vector3 size, Material mat) =>
                ProjectSetup.Box(name, shell, o + centre, size, mat, Layers.VisionBlocker);
            Wall("Back", new Vector3(0f, h * 0.5f, d * 0.5f), new Vector3(w, h, t), stone);
            Wall("Left", new Vector3(-w * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d), stone);
            Wall("Right", new Vector3(w * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d), stone);
            float side = (w - door) * 0.5f;
            Wall("Front_L", new Vector3(-(door + side) * 0.5f, h * 0.5f, -d * 0.5f), new Vector3(side, h, t), stone);
            Wall("Front_R", new Vector3((door + side) * 0.5f, h * 0.5f, -d * 0.5f), new Vector3(side, h, t), stone);
            Wall("Front_OverDoor", new Vector3(0f, (doorHeight + h) * 0.5f, -d * 0.5f), new Vector3(door, h - doorHeight, t), stone);
            Wall("Roof", new Vector3(0f, h + 0.1f, 0f), new Vector3(w + t, 0.2f, d + t), stone);

            // Teller counter across the back left, open at its right end so the teller can get round.
            ProjectSetup.Box("Counter", shell, o + new Vector3(-4f, 0.55f, BankCounterZ), new Vector3(6f, 1.1f, 0.7f), fittings);

            // Vault: a strong room in the back right corner, its door (2 m) facing the lobby.
            float vaultDepth = d * 0.5f - VaultFrontZ, right = w * 0.5f;
            Wall("Vault_Side", new Vector3(VaultLeftX, h * 0.5f, VaultFrontZ + vaultDepth * 0.5f), new Vector3(t, h, vaultDepth), vaultWall);
            float doorL = VaultDoorX - VaultDoorWidth * 0.5f, doorR = VaultDoorX + VaultDoorWidth * 0.5f;
            Wall("Vault_Front_L", new Vector3((VaultLeftX + doorL) * 0.5f, h * 0.5f, VaultFrontZ), new Vector3(doorL - VaultLeftX, h, t), vaultWall);
            Wall("Vault_Front_R", new Vector3((doorR + right) * 0.5f, h * 0.5f, VaultFrontZ), new Vector3(right - doorR, h, t), vaultWall);
            Wall("Vault_OverDoor", new Vector3(VaultDoorX, (2.5f + h) * 0.5f, VaultFrontZ), new Vector3(VaultDoorWidth, h - 2.5f, t), vaultWall);
            Place(shell, world, site);
        }

        /// <summary>A shell built round the origin goes to its site: under <paramref name="world"/>, moved and turned.</summary>
        static void Place(Transform shell, Transform world, (Vector3 at, float yaw) site)
        {
            shell.SetParent(world, false);
            shell.SetPositionAndRotation(site.at, Quaternion.Euler(0f, site.yaw, 0f));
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

        /// <summary>The Sandbox's targets: the store north of the test course, the jewelry store and the bank.</summary>
        public static void AddSandboxTargets(Transform world) =>
            AddTargets(world, (new Vector3(0f, 0f, 18f), 0f), (JewelrySandboxPosition, 0f), (BankSandboxPosition, 0f));

        /// <summary>The three targets at their sites (door, local -z, facing the road), and the placer that spawns their networked parts.</summary>
        public static void AddTargets(Transform world, (Vector3 at, float yaw) storeSite, (Vector3 at, float yaw) jewelrySite, (Vector3 at, float yaw) bankSite)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StorePrefabPath);
            if (prefab == null) prefab = BuildStorePrefab();

            var wall = ProjectSetup.Mat("Grey_Store", new Color(0.78f, 0.80f, 0.72f));
            var fittings = ProjectSetup.Mat("Grey_StoreFittings", new Color(0.45f, 0.35f, 0.28f));
            var origin = Vector3.zero;
            var shell = new GameObject("ConvenienceStore_Building").transform;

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
            Place(shell, world, storeSite);

            // The jewelry store: a shell in the south-east of the block, door facing the south road.
            var jewelryPrefab = BuildJewelryPrefab();
            var jewelWall = ProjectSetup.Mat("Grey_Jewelry", new Color(0.72f, 0.68f, 0.82f));
            var jo = Vector3.zero;
            var jshell = new GameObject("JewelryStore_Building").transform;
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
            Place(jshell, world, jewelrySite);

            // The bank: west of the middle, door facing south.
            var bankPrefab = BuildBankPrefab();
            AddBankBuilding(world, fittings, bankSite);

            var root = new GameObject("NetworkPlacer");
            var spawner = root.AddComponent<NetworkPlacer>();
            var so = new SerializedObject(spawner);
            var entries = so.FindProperty("entries");
            entries.arraySize = 3;
            void Spot(int index, string name, GameObject what, (Vector3 at, float yaw) site)
            {
                var point = new GameObject(name).transform;
                point.SetParent(root.transform, false);
                point.SetPositionAndRotation(site.at, Quaternion.Euler(0f, site.yaw, 0f));
                entries.GetArrayElementAtIndex(index).FindPropertyRelative("prefab").objectReferenceValue = what;
                entries.GetArrayElementAtIndex(index).FindPropertyRelative("point").objectReferenceValue = point;
            }
            Spot(0, "Target_ConvenienceStore", prefab, storeSite);
            Spot(1, "Target_JewelryStore", jewelryPrefab, jewelrySite);
            Spot(2, "Target_Bank", bankPrefab, bankSite);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

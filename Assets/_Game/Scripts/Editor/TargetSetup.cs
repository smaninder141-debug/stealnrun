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
        // It follows the Halcyon Jewelers model (BLD_JewelryStore): 10 x 12 m, shop floor in front, office behind.
        static readonly Vector3 JewelrySize = new Vector3(10f, 4.35f, 12f);
        // x 35: the model (10.6 m wide) stays clear of the dev lot's cars, which drive north at x 43.
        static readonly Vector3 JewelrySandboxPosition = new Vector3(35f, 0f, -36f);
        const float CaseX = 3.2f;
        static readonly float[] CaseZ = { -2.5f, -0.3f, 1.9f };
        const float JewelryCounterZ = 2.0f;

        const string BankDefPath = DefDir + "/Bank.asset";
        const string BankPrefabPath = PrefabDir + "/Bank.prefab";
        // Bank layout, in its own space: the door faces -z. It follows the Brightwater Savings model (BLD_Bank,
        // 30 x 24 m on a plinth, floor 0.6 m up): the lobby in front, the teller line across the middle, the vault at
        // the back behind a 2.8 m gap in its concrete wall. The model's origin is 1 m behind the site's middle.
        const float BankFloor = 0.6f, BankModelZ = 1f;
        static readonly Vector3 TellerSpot = new Vector3(-3f, BankFloor, 1.8f);
        static readonly Vector3 VaultDoorCentre = new Vector3(0f, BankFloor + 1.45f, 6.5f);
        static readonly Vector3 VaultDoorSize = new Vector3(2.8f, 2.9f, 0.8f);
        static readonly Vector3 BagRow = new Vector3(0f, BankFloor + 0.6f, 10f);
        // In the block's south-west corner, door to the south road: the model with its plinth is about 33 x 33 m, too big
        // for its first place beside the Safehouse (it covered the robbers' spawn points and the practice bags).
        static readonly Vector3 BankSandboxPosition = new Vector3(-30f, 0f, -32.5f);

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
            teller.localPosition = TellerSpot;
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
            vaultDoor.transform.localPosition = VaultDoorCentre;
            vaultDoor.transform.localScale = VaultDoorSize;
            vaultDoor.layer = Layers.VisionBlocker;

            // The bags lie in a row across the vault floor.
            var bagPoint = new GameObject("BagPoint").transform;
            bagPoint.SetParent(root.transform, false);
            bagPoint.localPosition = BagRow;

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

        /// <summary>The bank's building: the model (its teller line and vault walls); the vault door is the networked part's.</summary>
        static void AddBankBuilding(Transform world, (Vector3 at, float yaw) site)
        {
            var shell = new GameObject("Bank_Building").transform;
            BuildingModels.Place("BLD_Bank", shell, Vector3.zero, 0f, "SM_Bank_VaultDoor");
            // Over the vault door: the wall closes down to the game's door.
            ProjectSetup.Box("Vault_OverDoor", shell, VaultDoorCentre + Vector3.up * (VaultDoorSize.y * 0.5f + 0.55f),
                new Vector3(VaultDoorSize.x, 1.1f, VaultDoorSize.z), ProjectSetup.Mat("Grey_VaultWall", new Color(0.4f, 0.42f, 0.45f)), Layers.VisionBlocker);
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
                plinth.transform.localPosition = new Vector3(0f, 0.575f, 0f);
                plinth.transform.localScale = new Vector3(1.6f, 0.85f, 0.7f);
                var whole = new GameObject("Whole").transform;
                whole.SetParent(holder, false);
                var pane = ProjectSetup.Primitive(PrimitiveType.Cube, "Glass", whole, glass, false);
                pane.transform.localPosition = new Vector3(0f, 1.15f, 0f);
                pane.transform.localScale = new Vector3(1.6f, 0.3f, 0.7f);
                var loot = ProjectSetup.Primitive(PrimitiveType.Cube, "Jewelry", whole, gems, false);
                loot.transform.localPosition = new Vector3(0f, 1.06f, 0f);
                loot.transform.localScale = new Vector3(1.3f, 0.08f, 0.4f);
                var front = new GameObject("Front").transform;
                front.SetParent(holder, false);
                front.localPosition = new Vector3(-side * 1.3f, 0f, 0f);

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
            // Over the door, on the front wall (outside).
            beacon.transform.localPosition = new Vector3(0f, 3.4f, -JewelrySize.z * 0.5f - 0.2f);
            beacon.transform.localScale = new Vector3(0.7f, 0.35f, 0.4f);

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

            var fittings = ProjectSetup.Mat("Grey_StoreFittings", new Color(0.45f, 0.35f, 0.28f));
            var shell = new GameObject("ConvenienceStore_Building").transform;
            // The Corner Comet model (ArtSource/Buildings), built to this store's exact layout: walls, counter, shelves.
            BuildingModels.Place("BLD_ConvenienceStore", shell, Vector3.zero, 0f);
            Place(shell, world, storeSite);

            // The jewelry store: a shell in the south-east of the block, door facing the south road.
            var jewelryPrefab = BuildJewelryPrefab();
            var jshell = new GameObject("JewelryStore_Building").transform;
            // The model's walls; its cases are the game's own (they break), so its fittings are left out and the
            // counter is the game's box, where the model has it.
            BuildingModels.Place("BLD_JewelryStore", jshell, Vector3.zero, 0f, "_Fittings");
            ProjectSetup.Box("Counter", jshell, new Vector3(0f, 0.65f, JewelryCounterZ), new Vector3(2.4f, 1f, 0.7f), fittings);
            Place(jshell, world, jewelrySite);

            // The bank: west of the middle, door facing south.
            var bankPrefab = BuildBankPrefab();
            bankSite.at += Quaternion.Euler(0f, bankSite.yaw, 0f) * new Vector3(0f, 0f, BankModelZ);
            AddBankBuilding(world, bankSite);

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

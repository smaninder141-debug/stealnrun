using StealAndRun.Combat;
using StealAndRun.Loot;
using StealAndRun.Match;
using StealAndRun.Shops;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// The gun shop and the Station armory (GDD §8.1, basic): their networked prefabs (a counter) and the greybox
    /// booths they sit in. One of each in the Sandbox; Brightwater places two gun shops (M11).
    /// </summary>
    public static class ShopSetup
    {
        const string PrefabDir = ProjectSetup.Root + "/Prefabs/Shops";
        const string BalancePath = ProjectSetup.Root + "/Data/Balance.asset";
        const string CatalogPath = ProjectSetup.Root + "/Data/Weapons/WeaponCatalog.asset";

        struct Kind
        {
            public string file, name;
            public Team team;
            public Color colour;
            public Vector3 position;
            public float yaw; // the customer side (local -z) faces this way round
            // A building model (ArtSource/Buildings) instead of the booth, and where its counter is in the model.
            public string model;
            public float counterZ;
        }

        static readonly Kind[] Kinds =
        {
            // East of the ring road, facing it.
            new Kind { file = "Shop_GunShop", name = "Gun shop", team = Team.Robbers, colour = new Color(0.8f, 0.2f, 0.2f),
                position = new Vector3(76f, 0f, 20f), yaw = 90f, model = "BLD_GunShop", counterZ = 0.6f },
            // Just north of the Station pad, facing it.
            new Kind { file = "Shop_Armory", name = "Armory", team = Team.Cops, colour = TeamColors.Cops,
                position = new Vector3(47f, 0f, 24f), yaw = 0f },
        };

        static readonly Vector3 CounterSpot = new Vector3(0f, 0f, -0.9f);

        static string PrefabPath(Kind k) => $"{PrefabDir}/{k.file}.prefab";

        [MenuItem("Steal and Run/Setup/Shop Prefabs", priority = 47)]
        public static void BuildPrefabs()
        {
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            var catalog = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(CatalogPath);
            if (catalog == null) throw new System.InvalidOperationException("No weapon catalog at " + CatalogPath);
            ProjectSetup.EnsureFolder(PrefabDir);
            foreach (var k in Kinds)
            {
                var root = new GameObject(k.file);
                root.AddComponent<NetworkObject>();
                var shop = root.AddComponent<Shop>();
                var counter = new GameObject("Counter").transform;
                counter.SetParent(root.transform, false);
                counter.localPosition = CounterSpot;

                var so = new SerializedObject(shop);
                so.FindProperty("balance").objectReferenceValue = balance;
                so.FindProperty("catalog").objectReferenceValue = catalog;
                so.FindProperty("displayName").stringValue = k.name;
                so.FindProperty("team").enumValueIndex = (int)k.team;
                so.FindProperty("counter").objectReferenceValue = counter;
                so.ApplyModifiedPropertiesWithoutUndo();

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(k));
                Object.DestroyImmediate(root);
                ProjectSetup.RegisterNetworkPrefab(prefab);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>A booth with a counter for each shop, and the placer that spawns their networked part.</summary>
        public static void AddSandboxShops(Transform world) =>
            AddShops(world, System.Array.ConvertAll(Kinds, k => (k.position, k.yaw)));

        /// <summary>The shops at <paramref name="sites"/>, one per kind in order: gun shop, armory.</summary>
        /// <param name="insideBuilding">Per kind: the counter stands in a building model that already has one (the
        /// station's armory), so no booth is built.</param>
        public static void AddShops(Transform world, (Vector3 at, float yaw)[] sites, bool[] insideBuilding = null)
        {
            BuildPrefabs();
            var wall = ProjectSetup.Mat("Grey_ShopBooth", new Color(0.46f, 0.46f, 0.5f));
            var counterMat = ProjectSetup.Mat("Grey_StoreFittings", new Color(0.45f, 0.35f, 0.28f));

            var placerRoot = new GameObject("ShopPlacer");
            var placer = placerRoot.AddComponent<NetworkPlacer>();
            var entries = new SerializedObject(placer);
            var list = entries.FindProperty("entries");
            list.arraySize = Kinds.Length;

            for (int i = 0; i < Kinds.Length; i++)
            {
                var k = Kinds[i];
                k.position = sites[i].at;
                k.yaw = sites[i].yaw;
                var rot = Quaternion.Euler(0f, k.yaw, 0f);
                var shell = new GameObject(k.file + "_Booth").transform;
                shell.SetParent(world, false);
                if (k.model != null)
                {
                    // The gun shop model (Brass & Barrel sign): its counter is the shop's counter.
                    shell.SetPositionAndRotation(k.position, rot);
                    BuildingModels.Place(k.model, shell, Vector3.zero, 0f);
                    k.position = shell.TransformPoint(new Vector3(0f, 0f, k.counterZ));
                }
                var sign = ProjectSetup.Mat("Grey_" + k.file, k.colour);

                GameObject Part(string name, Vector3 local, Vector3 size, Material mat, bool solid, int layer = Layers.World)
                {
                    var go = solid
                        ? ProjectSetup.Box(name, shell, k.position + rot * local, size, mat, layer)
                        : ProjectSetup.Deco(name, shell, k.position + rot * local, size, mat);
                    go.transform.rotation = rot;
                    return go;
                }

                bool inside = insideBuilding != null && insideBuilding[i];
                if (k.model == null && !inside)
                {
                    Part("Back", new Vector3(0f, 1.5f, 1.8f), new Vector3(5f, 3f, 0.3f), wall, true, Layers.VisionBlocker);
                    Part("Side_L", new Vector3(-2.5f, 1.5f, 0.9f), new Vector3(0.3f, 3f, 2.1f), wall, true, Layers.VisionBlocker);
                    Part("Side_R", new Vector3(2.5f, 1.5f, 0.9f), new Vector3(0.3f, 3f, 2.1f), wall, true, Layers.VisionBlocker);
                    Part("Roof", new Vector3(0f, 3.1f, 0.6f), new Vector3(5.4f, 0.2f, 3f), wall, true);
                    Part("Counter", new Vector3(0f, 0.55f, 0f), new Vector3(3f, 1.1f, 0.6f), counterMat, true);
                    Part("Sign", new Vector3(0f, 3.6f, -0.85f), new Vector3(3f, 0.8f, 0.15f), sign, false);
                }

                var point = new GameObject(k.file).transform;
                point.SetParent(placerRoot.transform, false);
                point.SetPositionAndRotation(k.position, rot);
                var entry = list.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("prefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(k));
                entry.FindPropertyRelative("point").objectReferenceValue = point;
            }
            entries.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

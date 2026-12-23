using StealAndRun.Loot;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// The three fixed fences (GDD §4.4): their networked prefabs (counter, bay, demand) and the greybox
    /// booths and parking bays they sit in. The Van (mobile fence) comes in M10.7.
    /// </summary>
    public static class FenceSetup
    {
        const string PrefabDir = ProjectSetup.Root + "/Prefabs/Fences";
        const string BalancePath = ProjectSetup.Root + "/Data/Balance.asset";

        struct Kind
        {
            public string file, name;
            public LootCategory[] favourites;
            public Color colour;
            public Vector3 position;
            public float yaw; // the customer side (local -z) faces this way round
            // A building model (ArtSource/Buildings) instead of the booth: where it stands in the site (along the
            // site's -z, toward the road), where its alley hatch counter is in the model, and the bay's centre
            // from the counter as the model paints it. The hatch faces the alley behind, so the fence turns round.
            public string model;
            public float modelZ, hatchZ, bayZ;
            public Vector3 Bay => new Vector3(0f, 0f, model != null ? bayZ : BayCentre.z);
        }

        // Far from the store and from each other: distance is the difficulty (GDD §10, rule 4).
        static readonly Kind[] Kinds =
        {
            new Kind { file = "Fence_PawnBroker", name = "Pawn broker", favourites = new[] { LootCategory.Jewelry },
                colour = new Color(0.55f, 0.35f, 0.65f), position = new Vector3(-78f, 0f, -45f), yaw = -90f,
                model = "BLD_PawnBroker", modelZ = -2.9f, hatchZ = 4.6f, bayZ = -4.8f },
            new Kind { file = "Fence_Laundromat", name = "Laundromat", favourites = new[] { LootCategory.Cash },
                colour = new Color(0.3f, 0.65f, 0.75f), position = new Vector3(75f, 0f, 40f), yaw = 90f,
                model = "BLD_Laundromat", modelZ = -2.4f, hatchZ = 4.1f, bayZ = -4.8f },
            new Kind { file = "Fence_DockContainer", name = "Dock container", favourites = new[] { LootCategory.Electronics, LootCategory.Valuables },
                colour = new Color(0.75f, 0.45f, 0.2f), position = new Vector3(35f, 0f, -80f), yaw = 180f },
        };

        // Layout in the fence's own space: the counter faces -z, the bay is in front of it.
        static readonly Vector3 CounterSpot = new Vector3(0f, 0f, -0.9f);
        static readonly Vector3 BayCentre = new Vector3(0f, 0f, -6.5f);
        static readonly Vector3 BaySize = new Vector3(4f, 4f, 7f);

        static string PrefabPath(Kind k) => $"{PrefabDir}/{k.file}.prefab";

        [MenuItem("Steal and Run/Setup/Fence Prefabs", priority = 45)]
        public static void BuildPrefabs()
        {
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            ProjectSetup.EnsureFolder(PrefabDir);
            foreach (var k in Kinds)
            {
                var root = new GameObject(k.file);
                root.AddComponent<NetworkObject>();
                var fence = root.AddComponent<Fence>();

                var counter = new GameObject("Counter").transform;
                counter.SetParent(root.transform, false);
                counter.localPosition = CounterSpot;
                var bay = new GameObject("Bay").transform;
                bay.SetParent(root.transform, false);
                bay.localPosition = k.Bay;

                var so = new SerializedObject(fence);
                so.FindProperty("balance").objectReferenceValue = balance;
                so.FindProperty("displayName").stringValue = k.name;
                var favourites = so.FindProperty("favourites");
                favourites.arraySize = k.favourites.Length;
                for (int i = 0; i < k.favourites.Length; i++) favourites.GetArrayElementAtIndex(i).enumValueIndex = (int)k.favourites[i];
                so.FindProperty("counter").objectReferenceValue = counter;
                so.FindProperty("bay").objectReferenceValue = bay;
                so.FindProperty("baySize").vector3Value = BaySize;
                so.ApplyModifiedPropertiesWithoutUndo();

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(k));
                Object.DestroyImmediate(root);
                ProjectSetup.RegisterNetworkPrefab(prefab);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>A booth with a counter and a painted bay for each fence, and the placer that spawns their networked part.</summary>
        public static void AddSandboxFences(Transform world) =>
            AddFences(world, System.Array.ConvertAll(Kinds, k => (k.position, k.yaw)));

        /// <summary>The fences at <paramref name="sites"/>, one per kind in order: pawn broker, laundromat, dock container.</summary>
        public static void AddFences(Transform world, (Vector3 at, float yaw)[] sites)
        {
            BuildPrefabs();
            var wall = ProjectSetup.Mat("Grey_FenceBooth", new Color(0.5f, 0.5f, 0.52f));
            var counterMat = ProjectSetup.Mat("Grey_StoreFittings", new Color(0.45f, 0.35f, 0.28f));
            var bayMat = ProjectSetup.Mat("Grey_FenceBay", new Color(0.3f, 0.3f, 0.32f));

            var placerRoot = new GameObject("FencePlacer");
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
                    // The model's shop faces the road; the fence's counter is its hatch on the alley side.
                    shell.SetPositionAndRotation(k.position + rot * new Vector3(0f, 0f, k.modelZ), rot);
                    BuildingModels.Place(k.model, shell, Vector3.zero, 0f);
                    k.position = shell.TransformPoint(new Vector3(0f, 0f, k.hatchZ));
                    k.yaw += 180f;
                    rot = Quaternion.Euler(0f, k.yaw, 0f);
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

                if (k.model == null)
                {
                    Part("Back", new Vector3(0f, 1.5f, 1.8f), new Vector3(5f, 3f, 0.3f), wall, true, Layers.VisionBlocker);
                    Part("Side_L", new Vector3(-2.5f, 1.5f, 0.9f), new Vector3(0.3f, 3f, 2.1f), wall, true, Layers.VisionBlocker);
                    Part("Side_R", new Vector3(2.5f, 1.5f, 0.9f), new Vector3(0.3f, 3f, 2.1f), wall, true, Layers.VisionBlocker);
                    Part("Roof", new Vector3(0f, 3.1f, 0.6f), new Vector3(5.4f, 0.2f, 3f), wall, true);
                    Part("Counter", new Vector3(0f, 0.55f, 0f), new Vector3(3f, 1.1f, 0.6f), counterMat, true);
                    Part("Sign", new Vector3(0f, 3.6f, -0.85f), new Vector3(3f, 0.8f, 0.15f), sign, false);
                }
                if (k.model == null) // a model paints its own bay
                {
                    Part("Bay", BayCentre + new Vector3(0f, 0.012f, 0f), new Vector3(BaySize.x, 0.02f, BaySize.z), bayMat, false);
                    Part("Bay_Line_L", BayCentre + new Vector3(-BaySize.x * 0.5f, 0.02f, 0f), new Vector3(0.15f, 0.02f, BaySize.z), sign, false);
                    Part("Bay_Line_R", BayCentre + new Vector3(BaySize.x * 0.5f, 0.02f, 0f), new Vector3(0.15f, 0.02f, BaySize.z), sign, false);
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

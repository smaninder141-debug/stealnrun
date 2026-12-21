using StealAndRun.Heat;
using StealAndRun.Loot;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// The robbers' base beyond its spawn points (GDD §8.3): the wardrobe where a robber changes clothes to clear
    /// their heat. Its networked part is a prefab; the cabinet around it is plain scene geometry.
    /// </summary>
    public static class SafehouseSetup
    {
        const string PrefabDir = ProjectSetup.Root + "/Prefabs/Safehouse";
        const string WardrobePath = PrefabDir + "/Wardrobe.prefab";
        const string BalancePath = ProjectSetup.Root + "/Data/Balance.asset";

        // Just west of the Safehouse pad in the Sandbox, its doors (local -z) facing the spawn points.
        static readonly Vector3 SandboxPosition = new Vector3(-50.3f, 0f, 0f);
        const float SandboxYaw = -90f;
        static readonly Vector3 FrontSpot = new Vector3(0f, 0f, -1.0f);

        [MenuItem("Steal and Run/Setup/Safehouse Prefabs", priority = 46)]
        public static void BuildPrefabs()
        {
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            ProjectSetup.EnsureFolder(PrefabDir);
            var root = new GameObject("Wardrobe");
            root.AddComponent<NetworkObject>();
            var wardrobe = root.AddComponent<Wardrobe>();
            var front = new GameObject("Front").transform;
            front.SetParent(root.transform, false);
            front.localPosition = FrontSpot;
            ProjectSetup.Set(wardrobe, "balance", balance);
            ProjectSetup.Set(wardrobe, "front", front);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, WardrobePath);
            Object.DestroyImmediate(root);
            ProjectSetup.RegisterNetworkPrefab(prefab);
            AssetDatabase.SaveAssets();
        }

        /// <summary>The wardrobe cabinet beside the Safehouse pad, and the placer that spawns its networked part.</summary>
        public static void AddSandboxSafehouse(Transform world) => AddSafehouse(world, SandboxPosition, SandboxYaw);

        /// <summary>The wardrobe at <paramref name="position"/>, its doors (local -z) turned by <paramref name="yaw"/>.</summary>
        public static void AddSafehouse(Transform world, Vector3 position, float yaw)
        {
            BuildPrefabs();
            var wood = ProjectSetup.Mat("Grey_Wardrobe", new Color(0.42f, 0.3f, 0.22f));
            var doors = ProjectSetup.Mat("Grey_WardrobeDoors", new Color(0.55f, 0.42f, 0.3f));
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var shell = new GameObject("Safehouse_Wardrobe").transform;
            shell.SetParent(world, false);
            var body = ProjectSetup.Box("Cabinet", shell, position + Vector3.up * 1.1f, new Vector3(1.6f, 2.2f, 0.7f), wood);
            body.transform.rotation = rot;
            var face = ProjectSetup.Deco("Doors", shell, position + rot * new Vector3(0f, 1.1f, -0.37f), new Vector3(1.4f, 2.0f, 0.04f), doors);
            face.transform.rotation = rot;

            var placerRoot = new GameObject("SafehousePlacer");
            var placer = placerRoot.AddComponent<NetworkPlacer>();
            var point = new GameObject("Wardrobe").transform;
            point.SetParent(placerRoot.transform, false);
            point.SetPositionAndRotation(position, rot);
            var so = new SerializedObject(placer);
            var list = so.FindProperty("entries");
            list.arraySize = 1;
            var entry = list.GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("prefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(WardrobePath);
            entry.FindPropertyRelative("point").objectReferenceValue = point;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

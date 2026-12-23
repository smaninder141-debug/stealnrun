using StealAndRun.Loot;
using StealAndRun.Shops;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// The garage (GDD §8.2, basic): its networked prefab (a bay and one panel each for respray and repair) and the
    /// greybox shed it sits in. One in the Sandbox; Brightwater places three (M11).
    /// </summary>
    public static class GarageSetup
    {
        const string PrefabDir = ProjectSetup.Root + "/Prefabs/Shops";
        const string PrefabPath = PrefabDir + "/Garage.prefab";
        const string BalancePath = ProjectSetup.Root + "/Data/Balance.asset";

        // West of the ring road, between the 30 m block and the pawn broker, its open side (local -z) facing the road.
        static readonly Vector3 SandboxPosition = new Vector3(-80f, 0f, -15f);
        const float SandboxYaw = -90f;

        // In the garage's own space: the shed is open towards -z; the bay is inside it, the panels on its side walls.
        static readonly Vector3 BaySize = new Vector3(4.5f, 4f, 7.5f);
        static readonly Vector3 BayCentre = new Vector3(0f, 0f, 0f);
        static readonly Vector3 ResprayPanel = new Vector3(-3.6f, 0f, -4.6f);
        static readonly Vector3 RepairPanel = new Vector3(3.6f, 0f, -4.6f);

        [MenuItem("Steal and Run/Setup/Garage Prefab", priority = 46)]
        public static GameObject BuildPrefab()
        {
            var balance = AssetDatabase.LoadAssetAtPath<Balance>(BalancePath);
            ProjectSetup.EnsureFolder(PrefabDir);
            var root = new GameObject("Garage");
            root.AddComponent<NetworkObject>();
            var bay = new GameObject("Bay").transform;
            bay.SetParent(root.transform, false);
            bay.localPosition = BayCentre;

            void Service(GarageJob job, string name, Vector3 at)
            {
                var panel = new GameObject(name).transform;
                panel.SetParent(root.transform, false);
                panel.localPosition = at;
                var service = root.AddComponent<GarageService>();
                var so = new SerializedObject(service);
                so.FindProperty("balance").objectReferenceValue = balance;
                so.FindProperty("job").enumValueIndex = (int)job;
                so.FindProperty("panel").objectReferenceValue = panel;
                so.FindProperty("bay").objectReferenceValue = bay;
                so.FindProperty("baySize").vector3Value = BaySize;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            Service(GarageJob.Respray, "Panel_Respray", ResprayPanel);
            Service(GarageJob.Repair, "Panel_Repair", RepairPanel);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            ProjectSetup.RegisterNetworkPrefab(prefab);
            AssetDatabase.SaveAssets();
            return prefab;
        }

        /// <summary>A shed open to the road with a painted bay and two coloured panels, and the placer that spawns the networked part.</summary>
        public static void AddSandboxGarage(Transform world) => AddGarage(world, SandboxPosition, SandboxYaw);

        /// <summary>The garage at <paramref name="position"/>, its open side (local -z) turned by <paramref name="yaw"/>.</summary>
        public static void AddGarage(Transform world, Vector3 position, float yaw, bool model = false)
        {
            var prefab = BuildPrefab();
            var wall = ProjectSetup.Mat("Grey_Garage", new Color(0.42f, 0.44f, 0.48f));
            var floor = ProjectSetup.Mat("Grey_GarageBay", new Color(0.28f, 0.28f, 0.3f));
            var spray = ProjectSetup.Mat("Grey_GarageRespray", new Color(0.85f, 0.3f, 0.55f));
            var wrench = ProjectSetup.Mat("Grey_GarageRepair", new Color(0.3f, 0.75f, 0.4f));

            var rot = Quaternion.Euler(0f, yaw, 0f);
            var shell = new GameObject("Garage_Shed").transform;
            shell.SetParent(world, false);
            if (model)
            {
                // Flip & Paint (ArtSource/Buildings): its apron in front of the site's road, the bay in the spray booth
                // behind the left roller door.
                shell.SetPositionAndRotation(position + rot * new Vector3(0f, 0f, 3f), rot);
                BuildingModels.Place("BLD_Garage", shell, Vector3.zero, 0f);
                position = shell.TransformPoint(new Vector3(-2.6f, 0f, 5f));
            }

            GameObject Part(string name, Vector3 local, Vector3 size, Material mat, bool solid, int layer = Layers.World)
            {
                var go = solid
                    ? ProjectSetup.Box(name, shell, position + rot * local, size, mat, layer)
                    : ProjectSetup.Deco(name, shell, position + rot * local, size, mat);
                go.transform.rotation = rot;
                return go;
            }

            if (!model)
            {
                Part("Back", new Vector3(0f, 2f, 4.4f), new Vector3(6.6f, 4f, 0.3f), wall, true, Layers.VisionBlocker);
                Part("Side_L", new Vector3(-3.15f, 2f, 0f), new Vector3(0.3f, 4f, 8.5f), wall, true, Layers.VisionBlocker);
                Part("Side_R", new Vector3(3.15f, 2f, 0f), new Vector3(0.3f, 4f, 8.5f), wall, true, Layers.VisionBlocker);
                Part("Roof", new Vector3(0f, 4.1f, 0f), new Vector3(6.9f, 0.2f, 9.1f), wall, true);
                Part("Bay", BayCentre + new Vector3(0f, 0.012f, 0f), new Vector3(BaySize.x, 0.02f, BaySize.z), floor, false);
            }
            // The panels stand outside, either side of the opening: pink for respray, green for repair.
            Part("Panel_Respray", ResprayPanel + new Vector3(0f, 1f, 0.7f), new Vector3(0.9f, 2f, 0.3f), spray, true);
            Part("Panel_Repair", RepairPanel + new Vector3(0f, 1f, 0.7f), new Vector3(0.9f, 2f, 0.3f), wrench, true);
            if (!model) Part("Sign", new Vector3(0f, 4.7f, -4.4f), new Vector3(4f, 0.9f, 0.15f), spray, false);

            var placerRoot = new GameObject("GaragePlacer");
            var placer = placerRoot.AddComponent<NetworkPlacer>();
            var point = new GameObject("Garage").transform;
            point.SetParent(placerRoot.transform, false);
            point.SetPositionAndRotation(position, rot);
            var so = new SerializedObject(placer);
            var list = so.FindProperty("entries");
            list.arraySize = 1;
            var entry = list.GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("prefab").objectReferenceValue = prefab;
            entry.FindPropertyRelative("point").objectReferenceValue = point;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

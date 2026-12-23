using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// The building models made on the other machine in Blender (ArtSource/Buildings: shops, bank, station, safehouse,
    /// garage, fences, houses; README there). Their FBX copies live in Art/Models/Buildings. This sets their import
    /// settings, maps their GB_* colours onto the game's own materials (glass see-through), and puts a model in a scene:
    /// unpacked, static, closed doors removed (the game's doorways are open), walls and fittings solid.
    /// </summary>
    internal static class BuildingModels
    {
        public const string Dir = ModelLibrary.Dir + "/Buildings";
        const string MaterialDir = "Assets/_Game/Art/Materials/Buildings";

        // name → colour, smoothness, from the models' GB_* palette.
        static readonly Dictionary<string, (Color colour, float smooth)> Palette = new Dictionary<string, (Color, float)>
        {
            { "Asphalt", (new Color(0.22f, 0.22f, 0.23f), 0.1f) }, { "Brick", (new Color(0.62f, 0.36f, 0.28f), 0.05f) },
            { "Cash", (new Color(0.35f, 0.65f, 0.35f), 0.1f) }, { "Concrete", (new Color(0.62f, 0.62f, 0.6f), 0.08f) },
            { "DarkGrey", (new Color(0.18f, 0.18f, 0.2f), 0.3f) }, { "Fabric", (new Color(0.35f, 0.45f, 0.55f), 0.05f) },
            { "Floor", (new Color(0.8f, 0.78f, 0.72f), 0.35f) }, { "Grass", (new Color(0.35f, 0.55f, 0.28f), 0.05f) },
            { "Hedge", (new Color(0.22f, 0.45f, 0.22f), 0.05f) }, { "LightGrey", (new Color(0.75f, 0.75f, 0.75f), 0.2f) },
            { "Line", (new Color(0.95f, 0.95f, 0.9f), 0.1f) }, { "Loot", (new Color(0.95f, 0.72f, 0.1f), 0.6f) },
            { "MidGrey", (new Color(0.45f, 0.45f, 0.47f), 0.25f) }, { "Orange", (new Color(0.95f, 0.45f, 0.1f), 0.2f) },
            { "Paper", (new Color(0.92f, 0.9f, 0.82f), 0.05f) }, { "Plant", (new Color(0.2f, 0.55f, 0.25f), 0.1f) },
            { "PoliceBlue", (new Color(0.15f, 0.3f, 0.75f), 0.3f) }, { "Purple", (new Color(0.55f, 0.35f, 0.65f), 0.2f) },
            { "Red", (new Color(0.75f, 0.12f, 0.1f), 0.25f) }, { "Roof", (new Color(0.32f, 0.3f, 0.3f), 0.05f) },
            { "RoofGreen", (new Color(0.25f, 0.4f, 0.32f), 0.1f) }, { "RoofSlate", (new Color(0.3f, 0.34f, 0.42f), 0.2f) },
            { "RoofTile", (new Color(0.5f, 0.25f, 0.2f), 0.1f) }, { "Screen", (new Color(0.05f, 0.07f, 0.1f), 0.85f) },
            { "Teal", (new Color(0.3f, 0.65f, 0.75f), 0.2f) }, { "Tile", (new Color(0.88f, 0.88f, 0.86f), 0.45f) },
            { "WallA", (new Color(0.72f, 0.7f, 0.66f), 0.08f) }, { "WallB", (new Color(0.55f, 0.62f, 0.7f), 0.08f) },
            { "WallC", (new Color(0.7f, 0.52f, 0.45f), 0.08f) }, { "WallD", (new Color(0.82f, 0.78f, 0.62f), 0.08f) },
            { "WallE", (new Color(0.62f, 0.78f, 0.66f), 0.08f) }, { "WallF", (new Color(0.66f, 0.78f, 0.9f), 0.08f) },
            { "WallG", (new Color(0.9f, 0.82f, 0.66f), 0.08f) }, { "WallH", (new Color(0.4f, 0.32f, 0.28f), 0.08f) },
            { "Water", (new Color(0.35f, 0.65f, 0.9f), 0.9f) }, { "Wood", (new Color(0.55f, 0.42f, 0.3f), 0.2f) },
            { "Yellow", (new Color(0.95f, 0.85f, 0.25f), 0.2f) }, { "Chrome", (new Color(0.8f, 0.82f, 0.85f), 0.8f) },
            { "White", (new Color(0.92f, 0.92f, 0.9f), 0.2f) }, { "Interior", (new Color(0.78f, 0.75f, 0.7f), 0.1f) },
            { "Seat", (new Color(0.3f, 0.25f, 0.22f), 0.2f) }, { "Trim", (new Color(0.85f, 0.83f, 0.78f), 0.15f) },
        };

        [MenuItem("Steal and Run/Setup/Building Models", priority = 21)]
        public static void Configure()
        {
            ProjectSetup.EnsureFolder(MaterialDir);
            var materials = new Dictionary<string, Material>();
            foreach (var p in Palette)
            {
                var m = Mat(p.Key, p.Value.colour, p.Value.smooth);
                materials["GB_" + p.Key] = m;
            }
            var glass = Mat("Glass", new Color(0.32f, 0.42f, 0.5f, 0.5f), 0.92f);
            materials["GB_Glass"] = ProjectSetup.Transparent(glass);

            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Dir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) continue;
                bool changed = importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription
                               || importer.importAnimation || importer.importCameras || importer.importLights || importer.globalScale != 1f;
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.globalScale = 1f;
                var remaps = importer.GetExternalObjectMap();
                foreach (var m in materials)
                {
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), m.Key);
                    if (remaps.TryGetValue(id, out var current) && current == m.Value) continue;
                    importer.AddRemap(id, m.Value);
                    changed = true;
                }
                if (changed) importer.SaveAndReimport();
            }
        }

        static Material Mat(string name, Color colour, float smooth)
        {
            string path = $"{MaterialDir}/Bld_{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Smoothness", smooth);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Puts the model <paramref name="name"/> (BLD_*) under <paramref name="parent"/> at a local place and turn.
        /// Parts whose names end with one of <paramref name="drop"/> (e.g. "_Fittings" where the game builds its own)
        /// are left out, as are closed doors.
        /// </summary>
        public static GameObject Place(string name, Transform parent, Vector3 position, float yaw, params string[] drop)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/{name}.fbx");
            if (asset == null) { Debug.LogError($"[Setup] Missing building model {Dir}/{name}.fbx."); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            // The models' street side arrives facing +z; the game's doors face local -z, hence the half turn.
            go.transform.localRotation = Quaternion.Euler(0f, yaw + 180f, 0f);

            foreach (var filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                string part = filter.name;
                bool dropped = part.Contains("_Door") || part.Contains("_SecretDoor");
                foreach (var d in drop) dropped |= part.EndsWith(d) || part.Contains(d + "_") || part.StartsWith(d);
                if (dropped) { Object.DestroyImmediate(filter.gameObject); continue; }
                bool solid = part.EndsWith("_Shell") || part.EndsWith("_Fittings") || part.EndsWith("_Roof")
                             || part.EndsWith("_MotorPool") || part.EndsWith("_Site") || part.EndsWith("_Basement");
                if (solid)
                {
                    var collider = filter.gameObject.AddComponent<MeshCollider>();
                    collider.sharedMesh = filter.sharedMesh;
                    filter.gameObject.layer = part.EndsWith("_Shell") || part.EndsWith("_Roof") ? Layers.VisionBlocker : Layers.World;
                }
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            return go;
        }
    }
}

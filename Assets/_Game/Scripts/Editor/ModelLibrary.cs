using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// The models made in Blender from code (Tools/Blender/*.py, TECH §Art): Person, Cars and Props FBX files under
    /// Art/Models. Sets their import settings (no materials, no animation; normals recalculated by angle so rounded parts
    /// look smooth and edges stay crisp) and hands out their meshes and parts by name to the setup builders, which put
    /// them on plain GameObjects with the game's own materials (no model prefabs nested in game prefabs).
    /// </summary>
    internal static class ModelLibrary
    {
        public const string Dir = "Assets/_Game/Art/Models";
        static readonly string[] Files = { "Person", "Cars", "Props" };

        /// <summary>One part of a model: its mesh and where it sits relative to the model's origin.</summary>
        public struct Part
        {
            public Mesh mesh;
            public Vector3 position;
            public Quaternion rotation;
        }

        [MenuItem("Steal and Run/Setup/Model Import Settings", priority = 21)]
        public static void Configure()
        {
            foreach (var file in Files)
            {
                string path = $"{Dir}/{file}.fbx";
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer))
                {
                    Debug.LogError($"[Setup] Missing model {path}: run Tools/Blender/{file.ToLowerInvariant()}.py in Blender.");
                    continue;
                }
                bool changed = importer.materialImportMode != ModelImporterMaterialImportMode.None
                               || importer.importAnimation || importer.importCameras || importer.importLights
                               || importer.importNormals != ModelImporterNormals.Calculate
                               || !Mathf.Approximately(importer.normalSmoothingAngle, 50f)
                               || importer.globalScale != 1f || importer.isReadable;
                if (!changed) continue;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importNormals = ModelImporterNormals.Calculate;
                importer.normalSmoothingAngle = 50f;
                importer.globalScale = 1f;
                importer.isReadable = false;
                importer.SaveAndReimport();
            }
        }

        public static Mesh Mesh(string file, string name)
        {
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath($"{Dir}/{file}.fbx"))
                if (asset is Mesh mesh && mesh.name == name) return mesh;
            Debug.LogError($"[Setup] No mesh {name} in {Dir}/{file}.fbx.");
            return null;
        }

        /// <summary>Every part of a model file by object name, with its place relative to the file's origin.</summary>
        public static Dictionary<string, Part> Parts(string file)
        {
            var parts = new Dictionary<string, Part>();
            var root = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/{file}.fbx");
            if (root == null) { Debug.LogError($"[Setup] Missing model {Dir}/{file}.fbx."); return parts; }
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var t = filter.transform;
                parts[t.name] = new Part
                {
                    mesh = filter.sharedMesh,
                    position = root.transform.InverseTransformPoint(t.position),
                    rotation = Quaternion.Inverse(root.transform.rotation) * t.rotation,
                };
            }
            return parts;
        }

        /// <summary>A child GameObject drawing a mesh with the given materials (one per submesh), no collider.</summary>
        public static GameObject Place(string name, Transform parent, Mesh mesh, Vector3 position, Quaternion rotation,
            params Material[] materials)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
            return go;
        }
    }
}

using System.Collections.Generic;
using System.IO;
using StealAndRun.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// Builds the beauty corner (ROADMAP M25.2, GDD §14.14): one Downtown crossing with the Brightwater Savings bank
    /// front, one person, a sedan and a cruiser, at the full art target, in <c>Scenes/Dev/BeautyCorner</c>. It is the
    /// style test the user approves before production art; nothing in it is networked or played.
    /// The models come from Blender scripts (<c>Tools/Blender/corner.py, cars2.py, person2.py</c>), the surfaces from
    /// <see cref="SurfaceLibrary"/>, the light from the match's own presets through <see cref="LookPreview"/>.
    /// Places are written in the Blender scripts' metres (x east, y north); the furniture's are read from
    /// <c>Art/Models/CornerLayout.json</c>, which corner.py writes.
    /// </summary>
    internal static class BeautyCornerSetup
    {
        public const string ScenePath = "Assets/_Game/Scenes/Dev/BeautyCorner.unity";
        const string MatchPrefabPath = "Assets/_Game/Prefabs/Network/Match.prefab";
        const float Kerb = 0.15f;
        static readonly string[] Files = { "Corner", "CornerProps", "Cars2", "Person2" };

        [System.Serializable] class Item { public string mesh; public float x, y, yaw; }
        [System.Serializable] class Layout { public Item[] items; }

        static float _sx, _sz;                     // how the model's east and north arrive in Unity
        static readonly List<Light> Evening = new List<Light>();

        [MenuItem("Steal and Run/Setup/Beauty Corner (style test)", priority = 76)]
        public static void Build()
        {
            SurfaceLibrary.Build();
            foreach (string file in Files) ConfigureModel(file);
            Evening.Clear();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Corner");

            // The street, the bank and the neighbours, as modelled.
            var corner = Object.Instantiate(Model("Corner"), root.transform);
            corner.name = "Street and buildings";
            var bank = corner.transform.Find("Bank").GetComponent<Renderer>().bounds.center;
            _sx = Mathf.Sign(bank.x);              // the bank stands north-east of the crossing in the model
            _sz = Mathf.Sign(bank.z);
            if (_sx != _sz) Debug.LogError("[BeautyCorner] The model arrived mirrored; places will be wrong.");
            foreach (var renderer in corner.GetComponentsInChildren<MeshRenderer>(true))
            {
                var go = renderer.gameObject;
                go.layer = Layers.World;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic
                    | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                renderer.receiveGI = ReceiveGI.LightProbes;
                bool flat = go.name.StartsWith("Street_") || go.name.EndsWith("_Glass");
                renderer.shadowCastingMode = flat ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
            }

            // Street furniture, where corner.py says it stands.
            var props = Model("CornerProps");
            var furniture = new GameObject("Furniture").transform;
            furniture.SetParent(root.transform, false);
            var layout = JsonUtility.FromJson<Layout>(File.ReadAllText($"{ModelLibrary.Dir}/CornerLayout.json"));
            foreach (var item in layout.items)
            {
                Prop(props, item.mesh, furniture, item.x, item.y, item.yaw);
                if (item.mesh == "Tree") Prop(props, "Tree_Leaves", furniture, item.x, item.y, item.yaw);
                if (item.mesh == "LampPost")
                {
                    float r = item.yaw * Mathf.Deg2Rad;        // the lamp head hangs 2.25 m out over the road
                    float lx = item.x + Mathf.Sin(r) * 2.25f, ly = item.y - Mathf.Cos(r) * 2.25f;
                    bool near = new Vector2(lx - 15f, ly - 8f).magnitude < 26f;
                    var lamp = Lamp("Street lamp", furniture, P(lx, ly, Kerb + 7.85f), LightType.Spot, new Color(1f, 0.78f, 0.50f), 110f, 17f, near);
                    lamp.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    lamp.spotAngle = 135f;
                    lamp.innerSpotAngle = 70f;
                }
            }

            // The bank's own lamps, the light in its hall, and the light that spills from the shops.
            var lights = new GameObject("Evening lights").transform;
            lights.SetParent(root.transform, false);
            var warm = new Color(1f, 0.82f, 0.58f);
            foreach (float dx in new[] { -7.7f, 7.7f })
                Lamp("Bank lamp", lights, P(21f + dx, 10.2f, 4.2f), LightType.Point, warm, 14f, 10f, false);
            foreach (float dx in new[] { -3f, 3f })
                Lamp("Bank lantern", lights, P(21f + dx, 14.9f, 4.25f), LightType.Point, warm, 5f, 6f, false);
            foreach (float dx in new[] { -7f, 0f, 7f })
                Lamp("Bank hall", lights, P(21f + dx, 19.5f, 6.5f), LightType.Point, new Color(1f, 0.88f, 0.70f), 16f, 13f, false);
            var shops = new[]
            {
                new Vector2(13f, -10.6f), new Vector2(20f, -10.6f), new Vector2(27f, -10.6f), new Vector2(33f, -10.6f), new Vector2(41f, -10.6f),
                new Vector2(-13f, 10.6f), new Vector2(-21f, 10.6f), new Vector2(-10.6f, 14f), new Vector2(-10.6f, 22f),
                new Vector2(37f, 10.6f), new Vector2(45f, 10.6f), new Vector2(-13f, -10.6f), new Vector2(-21f, -10.6f), new Vector2(-10.6f, -15f),
                new Vector2(10.6f, -15f), new Vector2(10.6f, -23f), new Vector2(10.6f, 36f),
            };
            foreach (var s in shops)
                Lamp("Shop light", lights, P(s.x, s.y, 2.7f), LightType.Point, new Color(1f, 0.86f, 0.66f), 9f, 8f, false);

            // Cars: a cruiser at the kerb in front of the bank, a sedan crossing, another parked across the street.
            var cars = new GameObject("Cars").transform;
            cars.SetParent(root.transform, false);
            Car("Cruiser", cars, 1.95f, 4.80f, 17.2f, 3.85f, -90f, SurfaceLibrary.Get("PaintNavy"));
            Car("Sedan", cars, 1.90f, 4.60f, 1.5f, -2.6f, 90f, SurfaceLibrary.Get("Paint"));
            Car("Sedan", cars, 1.90f, 4.60f, 27.5f, -3.9f, 90f, SurfaceLibrary.Get("PaintSilver"));

            // One person, on the bank's corner, looking toward the crossing.
            Person(root.transform, 10.6f, 7.0f, -45f);

            // The whole corner turns so that the day's sun lights the bank's front and the evening's its side.
            root.transform.rotation = Quaternion.Euler(0f, _sx < 0f ? 180f : 0f, 0f);

            var sunObject = new GameObject("Sun");
            var sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sunObject.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = cameraObject.AddComponent<Camera>();
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 600f;
            cam.fieldOfView = 50f;
            cameraObject.AddComponent<AudioListener>();
            cameraObject.transform.SetPositionAndRotation(new Vector3(-8.5f, 1.7f, -3.2f), Quaternion.Euler(-6.4f, 56.7f, 0f));

            // The game's own light, with the time of day picked here.
            var look = new GameObject("Look").AddComponent<LookPreview>();
            var so = new SerializedObject(look);
            var match = AssetDatabase.LoadAssetAtPath<GameObject>(MatchPrefabPath);
            var daylight = match != null ? match.GetComponent<Daylight>() : null;
            if (daylight == null) Debug.LogError("[BeautyCorner] No Daylight on the Match prefab: run Setup > Run All first.");
            else so.CopyFromSerializedProperty(new SerializedObject(daylight).FindProperty("presets"));
            so.FindProperty("sky").objectReferenceValue = LookSetup.Sky;
            so.FindProperty("sun").objectReferenceValue = sun;
            var evening = so.FindProperty("eveningLights");
            evening.arraySize = Evening.Count;
            for (int i = 0; i < Evening.Count; i++) evening.GetArrayElementAtIndex(i).objectReferenceValue = Evening[i];
            var glows = so.FindProperty("glows");
            var table = new (string slot, Color colour, float morning, float day, float evening)[]
            {
                ("WindowLit", new Color(1f, 0.80f, 0.52f), 0.3f, 0f, 2.4f),
                ("LampLens", new Color(1f, 0.84f, 0.60f), 0f, 0f, 9f),
                ("LampGlass", new Color(1f, 0.86f, 0.62f), 0.1f, 0.1f, 6f),
                ("InteriorLight", new Color(1f, 0.90f, 0.72f), 1.5f, 1.5f, 5f),
                ("SignalRed", new Color(1f, 0.10f, 0.05f), 4f, 4f, 5f),
                ("Light", new Color(1f, 0.96f, 0.88f), 0.25f, 0.25f, 7f),
                ("Tail", new Color(1f, 0.06f, 0.03f), 0.3f, 0.3f, 3f),
                ("LensRed", new Color(1f, 0.08f, 0.05f), 0f, 0f, 7f),
                ("LensBlue", new Color(0.10f, 0.25f, 1f), 0f, 0f, 7f),
            };
            glows.arraySize = table.Length;
            for (int i = 0; i < table.Length; i++)
            {
                var g = glows.GetArrayElementAtIndex(i);
                g.FindPropertyRelative("material").objectReferenceValue = SurfaceLibrary.Get(table[i].slot);
                g.FindPropertyRelative("colour").colorValue = table[i].colour;
                g.FindPropertyRelative("morning").floatValue = table[i].morning;
                g.FindPropertyRelative("day").floatValue = table[i].day;
                g.FindPropertyRelative("evening").floatValue = table[i].evening;
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            ProjectSetup.EnsureFolder(Path.GetDirectoryName(ScenePath).Replace('\\', '/'));
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[BeautyCorner] Built {ScenePath}: {layout.items.Length} pieces of furniture, {Evening.Count} evening lights.");
        }

        /// <summary>A place given in the model's metres (east, north, up), inside the corner's root.</summary>
        static Vector3 P(float x, float y, float up = 0f) => new Vector3(_sx * x, up, _sz * y);

        /// <summary>A turn given in the model's degrees (anticlockwise from above).</summary>
        static Quaternion Yaw(float degrees) => Quaternion.Euler(0f, -degrees, 0f);

        static GameObject Model(string file) => AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelLibrary.Dir}/{file}.fbx");

        static GameObject Prop(GameObject props, string name, Transform parent, float x, float y, float yaw)
        {
            var source = props.transform.Find(name);
            if (source == null) { Debug.LogError($"[BeautyCorner] No '{name}' in CornerProps.fbx."); return null; }
            var go = Object.Instantiate(source.gameObject, parent);
            go.name = name;
            go.transform.localPosition = P(x, y, Kerb);
            go.transform.localRotation = Yaw(yaw) * source.localRotation;
            go.layer = Layers.World;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.ContributeGI);
            go.GetComponent<MeshRenderer>().receiveGI = ReceiveGI.LightProbes;
            return go;
        }

        static Light Lamp(string name, Transform parent, Vector3 position, LightType type, Color colour, float intensity, float range, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            var light = go.AddComponent<Light>();
            light.type = type;
            light.color = colour;
            light.intensity = intensity;
            light.range = range;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.enabled = false;                      // the preview turns them on in the evening
            Evening.Add(light);
            return light;
        }

        static void Car(string kind, Transform parent, float width, float length, float x, float y, float yaw, Material paint)
        {
            var model = Model("Cars2");
            var car = new GameObject(kind).transform;
            car.SetParent(parent, false);
            car.localPosition = P(x, y, 0f);
            car.localRotation = Yaw(yaw);
            foreach (Transform part in model.transform)
            {
                if (!part.name.StartsWith(kind)) continue;
                var go = Object.Instantiate(part.gameObject, car);
                go.name = part.name;
                var renderer = go.GetComponent<MeshRenderer>();
                var mats = renderer.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].name == "Paint") mats[i] = paint;
                renderer.sharedMaterials = mats;
                if (part.name.EndsWith("_Details")) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var wheel = model.transform.Find("Wheel2");
            float half = length * 0.31f, track = (width - 0.3f) * 0.5f;      // wheelbase 0.62 x length, track width - 0.3
            foreach (float f in new[] { half, -half })
                foreach (float side in new[] { 1f, -1f })
                {
                    var go = Object.Instantiate(wheel.gameObject, car);
                    go.name = "Wheel";
                    go.transform.localPosition = new Vector3(_sx * side * track, 0.35f, _sz * -f);
                }
        }

        static void Person(Transform parent, float x, float y, float yaw)
        {
            var model = Model("Person2");
            var person = new GameObject("Person").transform;
            person.SetParent(parent, false);
            var part = new Dictionary<string, Transform>();
            foreach (Transform source in model.transform)
            {
                var go = Object.Instantiate(source.gameObject, person);
                go.name = source.name;
                part[source.name] = go.transform;
            }
            // The same tree of joints the game's people have.
            void Under(string child, string under) => part[child].SetParent(part[under], true);
            Under("Torso", "Hips"); Under("Head", "Torso");
            foreach (string side in new[] { "L", "R" })
            {
                Under("Thigh_" + side, "Hips"); Under("Shin_" + side, "Thigh_" + side);
                Under("UpperArm_" + side, "Torso"); Under("Forearm_" + side, "UpperArm_" + side);
            }
            foreach (string legs in new[] { "Hips", "Thigh_L", "Thigh_R", "Shin_L", "Shin_R" })
            {
                var renderer = part[legs].GetComponent<MeshRenderer>();
                var mats = renderer.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].name == "Cloth") mats[i] = SurfaceLibrary.Get("ClothLegs");
                renderer.sharedMaterials = mats;
            }
            // A relaxed stand: weight on one leg, one arm a little forward, the head turned.
            void Turn(string name, float pitch, float yawTurn, float roll) =>
                part[name].localRotation = part[name].localRotation * Quaternion.Euler(pitch, yawTurn, roll);
            Turn("UpperArm_L", -9f, 0f, 0f); Turn("Forearm_L", -22f, 0f, 0f);
            Turn("UpperArm_R", 5f, 0f, 0f); Turn("Forearm_R", -12f, 0f, 0f);
            Turn("Thigh_L", -5f, 0f, 0f); Turn("Shin_L", 7f, 0f, 0f);
            Turn("Torso", 0f, 6f, 0f); Turn("Head", 2f, 14f, 0f);
            person.localPosition = P(x, y, Kerb);
            person.localRotation = Yaw(yaw);
        }

        /// <summary>Import settings for one of the corner's models, and its slots mapped to the surface materials by name.</summary>
        static void ConfigureModel(string file)
        {
            string path = $"{ModelLibrary.Dir}/{file}.fbx";
            if (!(AssetImporter.GetAtPath(path) is ModelImporter importer))
            {
                Debug.LogError($"[BeautyCorner] Missing model {path}: run its script in Tools/Blender.");
                return;
            }
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importNormals = ModelImporterNormals.Import;       // the scripts set the hard edges and the trees' normals
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.globalScale = 1f;
            importer.isReadable = false;
            var slots = new HashSet<string>();
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset is Material m) slots.Add(m.name);
            foreach (var mapped in importer.GetExternalObjectMap())
                if (mapped.Key.type == typeof(Material)) slots.Add(mapped.Key.name);
            foreach (string slot in slots)
            {
                string name = file == "Cars2" && slot == "Glass" ? "CarGlass" : slot;
                var material = SurfaceLibrary.Get(name);
                if (material == null) continue;
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), slot);
                importer.RemoveRemap(id);
                importer.AddRemap(id, material);
            }
            importer.SaveAndReimport();
        }
    }
}

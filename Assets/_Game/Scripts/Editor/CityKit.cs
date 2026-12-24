using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// The greybox city kit (GDD §10, ROADMAP M11.1): square pieces on the 10 m grid that the city builder (M11.2)
    /// puts together from a layout. Every piece is centred on its own origin, its walking surface at y = 0 (sidewalks a
    /// curb higher), and its ground goes down to <see cref="Bottom"/> so a river channel between pieces has banks.
    /// A straight road, a bridge and a corner's first leg run along z; the builder turns them with <see cref="Pick"/>.
    ///
    /// Pieces: road straight / corner / T / cross, sidewalk, grass, river, bridge, and building shells of six heights.
    /// Also a small preview scene (Dev/CityKit) that lays a patch of town out of them, to see that they fit.
    /// </summary>
    public static class CityKit
    {
        public const float Cell = 10f;
        const float Bottom = -3.2f;       // underside of every ground piece
        const float Lane = 3.5f;          // two lanes make the 7 m carriageway
        const float Walk = 1.5f;          // a sidewalk each side
        const float Curb = 0.15f;         // sidewalk height
        const float RiverBed = -3f;
        const float WaterLevel = -1.2f;
        public static readonly int[] BuildingHeights = { 6, 12, 20, 30, 50, 80 };

        const string PrefabDir = ProjectSetup.Root + "/Prefabs/City";
        const string PreviewScenePath = ProjectSetup.Root + "/Scenes/Dev/CityKit.unity";
        const string SandboxScenePath = ProjectSetup.Root + "/Scenes/Dev/Sandbox.unity";

        // Road connections as a bit mask: north (+z), east (+x), south (-z), west (-x).
        public const int N = 1, E = 2, S = 4, W = 8;

        public static string PathOf(string piece) => $"{PrefabDir}/{piece}.prefab";
        public static string BuildingName(int height) => $"Building_H{height}";

        // ------------------------------------------------------------ building the pieces

        [MenuItem("Steal and Run/Setup/City Kit", priority = 48)]
        public static void BuildKit()
        {
            ProjectSetup.EnsureFolder(PrefabDir);
            var asphalt = ProjectSetup.Mat("Grey_Road", new Color(0.40f, 0.40f, 0.42f));
            var line = ProjectSetup.Mat("Grey_Line", new Color(0.9f, 0.85f, 0.4f));
            var pavement = ProjectSetup.Mat("Grey_Sidewalk", new Color(0.62f, 0.62f, 0.6f));
            var grass = ProjectSetup.Mat("Grey_Ground", new Color(0.42f, 0.47f, 0.40f));
            var earth = ProjectSetup.Mat("Grey_RiverBank", new Color(0.36f, 0.32f, 0.27f));
            var water = ProjectSetup.Mat("Grey_Water", new Color(0.2f, 0.4f, 0.55f), 0.8f);
            var concrete = ProjectSetup.Mat("Grey_Concrete", new Color(0.55f, 0.55f, 0.57f));
            Material[] walls =
            {
                ProjectSetup.Mat("Grey_BuildingA", new Color(0.72f, 0.70f, 0.66f)),
                ProjectSetup.Mat("Grey_BuildingB", new Color(0.55f, 0.62f, 0.70f)),
                ProjectSetup.Mat("Grey_BuildingC", new Color(0.70f, 0.52f, 0.45f)),
            };

            float h = Cell * 0.5f, edge = h - Walk * 0.5f;

            // Straight: carriageway along z, a sidewalk each side, a dashed centre line.
            Save("Road_Straight", root =>
            {
                Ground(root, asphalt);
                SidewalkStrip(root, new Vector3(-edge, 0f, 0f), new Vector3(Walk, 0f, Cell), pavement);
                SidewalkStrip(root, new Vector3(edge, 0f, 0f), new Vector3(Walk, 0f, Cell), pavement);
                for (int i = 0; i < 2; i++)
                    ProjectSetup.Deco("Line", root, new Vector3(0f, 0.01f, -2.5f + i * 5f), new Vector3(0.2f, 0.02f, 3f), line);
                CityLook.Lamp(root, new Vector3(-h + Walk - 0.3f, Curb, 0f), Vector3.right);
            });

            // Corner: comes in from the south, leaves to the east. Sidewalk round the outside (west and north) and a
            // corner square on the inside.
            Save("Road_Corner", root =>
            {
                Ground(root, asphalt);
                SidewalkStrip(root, new Vector3(-edge, 0f, 0f), new Vector3(Walk, 0f, Cell), pavement);
                SidewalkStrip(root, new Vector3(Walk * 0.5f, 0f, edge), new Vector3(Cell - Walk, 0f, Walk), pavement);
                SidewalkStrip(root, new Vector3(edge, 0f, -edge), new Vector3(Walk, 0f, Walk), pavement);
            });

            // T: through north-south, a branch to the east.
            Save("Road_T", root =>
            {
                Ground(root, asphalt);
                SidewalkStrip(root, new Vector3(-edge, 0f, 0f), new Vector3(Walk, 0f, Cell), pavement);
                SidewalkStrip(root, new Vector3(edge, 0f, edge), new Vector3(Walk, 0f, Walk), pavement);
                SidewalkStrip(root, new Vector3(edge, 0f, -edge), new Vector3(Walk, 0f, Walk), pavement);
            });

            // Cross: four corner squares.
            Save("Road_Cross", root =>
            {
                Ground(root, asphalt);
                foreach (var x in new[] { -edge, edge })
                    foreach (var z in new[] { -edge, edge })
                        SidewalkStrip(root, new Vector3(x, 0f, z), new Vector3(Walk, 0f, Walk), pavement);
            });

            // A whole cell of pavement (squares, the strip in front of buildings).
            Save("Sidewalk", root =>
            {
                Ground(root, pavement);
                SidewalkStrip(root, Vector3.zero, new Vector3(Cell, 0f, Cell), pavement);
                CityLook.Tree(root, new Vector3(2.2f, Curb, 2.2f), 0.85f, 0);
            });

            // A site under a special building: a paved lot at road level (the building models bring their own floors,
            // sidewalks and aprons; cars drive on and off over the curb), nothing standing on it.
            Save("Lot", root => Ground(root, ProjectSetup.Mat("City_Lot", new Color(0.5f, 0.5f, 0.5f))));

            // A house's lot: grass, no trees (the house model brings its own yard).
            Save("Lawn", root => Ground(root, grass));

            Save("Grass", root =>
            {
                Ground(root, grass);
                CityLook.Tree(root, new Vector3(-2.2f, 0f, -1.8f), 1.1f, 1);
                CityLook.Tree(root, new Vector3(2.4f, 0f, 2.6f), 0.9f, 2);
            });

            // River: a channel 3 m deep with water in it. Its banks are the sides of the cells next to it.
            Save("River", root =>
            {
                ProjectSetup.Box("Bed", root, new Vector3(0f, (Bottom + RiverBed) * 0.5f, 0f), new Vector3(Cell, RiverBed - Bottom, Cell), earth);
                ProjectSetup.Deco("Water", root, new Vector3(0f, WaterLevel, 0f), new Vector3(Cell, 0.05f, Cell), water);
            });

            // Bridge: a river cell with a road deck across it (along z), railings and a pier.
            Save("Bridge", root =>
            {
                ProjectSetup.Box("Bed", root, new Vector3(0f, (Bottom + RiverBed) * 0.5f, 0f), new Vector3(Cell, RiverBed - Bottom, Cell), earth);
                ProjectSetup.Deco("Water", root, new Vector3(0f, WaterLevel, 0f), new Vector3(Cell, 0.05f, Cell), water);
                ProjectSetup.Box("Deck", root, new Vector3(0f, -0.3f, 0f), new Vector3(Cell, 0.6f, Cell), asphalt);
                SidewalkStrip(root, new Vector3(-edge, 0f, 0f), new Vector3(Walk, 0f, Cell), pavement);
                SidewalkStrip(root, new Vector3(edge, 0f, 0f), new Vector3(Walk, 0f, Cell), pavement);
                foreach (var x in new[] { -h + 0.1f, h - 0.1f })
                    ProjectSetup.Box("Railing", root, new Vector3(x, Curb + 0.5f, 0f), new Vector3(0.2f, 1f, Cell), concrete);
                ProjectSetup.Box("Pier", root, new Vector3(0f, (RiverBed - 0.6f) * 0.5f, 0f), new Vector3(Cell - 2f, -RiverBed - 0.6f, 1.2f), concrete);
                for (int i = 0; i < 2; i++)
                    ProjectSetup.Deco("Line", root, new Vector3(0f, 0.01f, -2.5f + i * 5f), new Vector3(0.2f, 0.02f, 3f), line);
            });

            // Tunnel (basic): a covered crossing at road level, a concrete tube over a water cell. A real tunnel under
            // the water is later (GDD §10).
            Save("Tunnel", root =>
            {
                ProjectSetup.Box("Bed", root, new Vector3(0f, (Bottom + RiverBed) * 0.5f, 0f), new Vector3(Cell, RiverBed - Bottom, Cell), earth);
                ProjectSetup.Deco("Water", root, new Vector3(0f, WaterLevel, 0f), new Vector3(Cell, 0.05f, Cell), water);
                ProjectSetup.Box("Deck", root, new Vector3(0f, -0.3f, 0f), new Vector3(Cell, 0.6f, Cell), asphalt);
                SidewalkStrip(root, new Vector3(-edge, 0f, 0f), new Vector3(Walk, 0f, Cell), pavement);
                SidewalkStrip(root, new Vector3(edge, 0f, 0f), new Vector3(Walk, 0f, Cell), pavement);
                foreach (var x in new[] { -h - 0.2f, h + 0.2f })
                    ProjectSetup.Box("Wall", root, new Vector3(x, 2.5f, 0f), new Vector3(0.4f, 5f, Cell), concrete, Layers.VisionBlocker);
                ProjectSetup.Box("Roof", root, new Vector3(0f, 5.2f, 0f), new Vector3(Cell + 0.8f, 0.4f, Cell), concrete, Layers.VisionBlocker);
                for (int i = 0; i < 2; i++)
                    ProjectSetup.Deco("Line", root, new Vector3(0f, 0.01f, -2.5f + i * 5f), new Vector3(0.2f, 0.02f, 3f), line);
            });

            // Building shells: a closed box filling the cell, on a sidewalk-height plinth.
            for (int i = 0; i < BuildingHeights.Length; i++)
            {
                int height = BuildingHeights[i];
                int style = i % walls.Length;
                var wall = CityLook.Facade(style, height);
                Save(BuildingName(height), root =>
                {
                    Ground(root, pavement);
                    ProjectSetup.Box("Shell", root, new Vector3(0f, Curb + height * 0.5f, 0f), new Vector3(Cell, height, Cell), wall, Layers.VisionBlocker);
                    CityLook.Dress(root, Curb, Cell, height, style);
                });
            }
            AssetDatabase.SaveAssets();
        }

        static void Ground(Transform root, Material mat) =>
            ProjectSetup.Box("Ground", root, new Vector3(0f, Bottom * 0.5f, 0f), new Vector3(Cell, -Bottom, Cell), mat);

        static void SidewalkStrip(Transform root, Vector3 centre, Vector3 size, Material mat) =>
            ProjectSetup.Box("Sidewalk", root, centre + Vector3.up * (Curb * 0.5f), new Vector3(size.x, Curb, size.z), mat);

        static void Save(string piece, System.Action<Transform> build)
        {
            var root = new GameObject(piece);
            build(root.transform);
            foreach (var t in root.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
            PrefabUtility.SaveAsPrefabAsset(root, PathOf(piece));
            Object.DestroyImmediate(root);
        }

        // ------------------------------------------------------------ picking a road piece

        /// <summary>Turn a mask a quarter clockwise seen from above (north becomes east).</summary>
        public static int Rotate(int mask) => ((mask << 1) | (mask >> 3)) & 15;

        /// <summary>
        /// The road piece and its yaw for a road cell whose road neighbours are <paramref name="links"/>. A cell with one
        /// or no neighbours gets a straight piece pointing at the one it has.
        /// </summary>
        public static (string piece, float yaw) Pick(int links)
        {
            (string piece, int mask)[] bases =
            {
                ("Road_Cross", N | E | S | W),
                ("Road_T", N | E | S),
                ("Road_Corner", S | E),
                ("Road_Straight", N | S),
            };
            foreach (var b in bases)
            {
                int m = b.mask;
                for (int turn = 0; turn < 4; turn++, m = Rotate(m))
                    if (m == links) return (b.piece, turn * 90f);
            }
            return ("Road_Straight", (links & (E | W)) != 0 ? 90f : 0f);
        }

        // ------------------------------------------------------------ preview

        // A patch of town to see the pieces fit. Rows run north to south.
        // # road  B bridge  ~ river  s sidewalk  . grass  1-6 building, lowest to tallest
        static readonly string[] PreviewLayout =
        {
            "234s56~~s#56",
            "######BB####",
            "#s23s.~~.#1#",
            "#s45s.~~.#2#",
            "#s66s.~~.#3#",
            "######BB####",
            "1.s..s~~.s..",
            "12s34s~~s123",
        };

        /// <summary>A cell cars drive on: road, bridge or tunnel.</summary>
        public static bool IsRoad(char cell) => cell == '#' || cell == 'B' || cell == 'T';

        /// <summary>Lay <paramref name="layout"/> out under <paramref name="parent"/>, its north-west cell at <paramref name="origin"/>.</summary>
        public static void Lay(string[] layout, Transform parent, Vector3 origin)
        {
            bool Road(int c, int r) => r >= 0 && r < layout.Length && c >= 0 && c < layout[r].Length && IsRoad(layout[r][c]);
            for (int r = 0; r < layout.Length; r++)
                for (int c = 0; c < layout[r].Length; c++)
                {
                    char ch = layout[r][c];
                    string piece; float yaw = 0f;
                    int links = (Road(c, r - 1) ? N : 0) | (Road(c + 1, r) ? E : 0) | (Road(c, r + 1) ? S : 0) | (Road(c - 1, r) ? W : 0);
                    switch (ch)
                    {
                        case '#': (piece, yaw) = Pick(links); break;
                        case 'B': piece = "Bridge"; yaw = (links & (E | W)) != 0 ? 90f : 0f; break;
                        case 'T': piece = "Tunnel"; yaw = (links & (E | W)) != 0 ? 90f : 0f; break;
                        case '~': piece = "River"; break;
                        case 's': piece = "Sidewalk"; break;
                        case 'p': piece = "Lot"; break;
                        case '.': piece = "Grass"; break;
                        case 'g': piece = "Lawn"; break;
                        default:
                            int i = ch - '1';
                            if (i < 0 || i >= BuildingHeights.Length) throw new System.ArgumentException($"Unknown city cell '{ch}' at row {r}, column {c}");
                            piece = BuildingName(BuildingHeights[i]);
                            break;
                    }
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PathOf(piece));
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                    instance.name = $"{piece}_{c}_{r}";
                    instance.transform.SetPositionAndRotation(origin + new Vector3(c * Cell, 0f, -r * Cell), Quaternion.Euler(0f, yaw, 0f));
                }
        }

        [MenuItem("Steal and Run/Setup/City Kit Preview Scene", priority = 62)]
        public static void BuildPreviewScene()
        {
            BuildKit();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.2f;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            var town = new GameObject("CityKitPreview").transform;
            Lay(PreviewLayout, town, Vector3.zero);
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), PreviewScenePath);
            EditorSceneManager.OpenScene(SandboxScenePath, OpenSceneMode.Single);
        }
    }
}

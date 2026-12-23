using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// Art for the city kit (art pass, M25 pulled forward): facades drawn in code (a window bay per style: residential,
    /// glass office, brick), a shop-front band at street level, a cornice on the roof line, street lamps and trees.
    /// Everything here is visual only: no colliders, so nothing new for cars, people or the navmesh to catch on.
    /// </summary>
    internal static class CityLook
    {
        const string Dir = "Assets/_Game/Art/Look/City";
        const int Px = 128;

        public static Material Facade(int style, int height)
        {
            var tex = Texture("Facade_" + style, (x, y) => Bay(style, x, y));
            int floors = Mathf.Max(1, Mathf.RoundToInt(height / 3.3f));
            var m = TexturedMat($"Facade_{style}_H{height}", tex, new Vector2(3f, floors));
            return m;
        }

        public static void Dress(Transform root, float baseY, float cell, int height, int style)
        {
            var front = TexturedMat("Storefront_" + style, Texture("Storefront_" + style, (x, y) => Shop(style, x, y)), new Vector2(2f, 1f));
            ProjectSetup.Deco("Storefront", root, new Vector3(0f, baseY + 1.75f, 0f), new Vector3(cell + 0.12f, 3.5f, cell + 0.12f), front);
            var trim = ProjectSetup.Mat("City_Cornice", new Color(0.82f, 0.8f, 0.76f));
            ProjectSetup.Deco("Cornice", root, new Vector3(0f, baseY + height + 0.2f, 0f), new Vector3(cell + 0.3f, 0.4f, cell + 0.3f), trim);
            ProjectSetup.Deco("RoofBox", root, new Vector3(cell * 0.18f, baseY + height + 0.9f, -cell * 0.15f), new Vector3(2.4f, 1.4f, 1.8f), trim);
        }

        /// <summary>A street lamp at <paramref name="foot"/>, its arm reaching along <paramref name="towards"/>.</summary>
        public static void Lamp(Transform root, Vector3 foot, Vector3 towards)
        {
            var metal = ProjectSetup.Mat("City_LampPost", new Color(0.16f, 0.17f, 0.18f), 0.4f);
            var glow = ProjectSetup.Mat("City_LampHead", new Color(1f, 0.9f, 0.7f));
            glow.EnableKeyword("_EMISSION");
            glow.SetColor("_EmissionColor", new Color(1f, 0.82f, 0.55f) * 2.2f);
            glow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            const float height = 5.6f;
            var pole = ProjectSetup.Primitive(PrimitiveType.Cylinder, "LampPost", root, metal, false);
            pole.transform.localPosition = foot + Vector3.up * (height * 0.5f);
            pole.transform.localScale = new Vector3(0.14f, height * 0.5f, 0.14f);
            var arm = ProjectSetup.Deco("LampArm", root, root.TransformPoint(foot + Vector3.up * height + towards * 0.6f), new Vector3(0.08f, 0.08f, 1.3f), metal);
            arm.transform.rotation = Quaternion.LookRotation(towards);
            var head = ProjectSetup.Deco("LampHead", root, root.TransformPoint(foot + Vector3.up * (height - 0.08f) + towards * 1.2f), new Vector3(0.36f, 0.12f, 0.6f), glow);
            head.transform.rotation = Quaternion.LookRotation(towards);
        }

        /// <summary>A rounded tree; <paramref name="size"/> scales it.</summary>
        public static void Tree(Transform root, Vector3 foot, float size, int variant)
        {
            var bark = ProjectSetup.Mat("City_Bark", new Color(0.32f, 0.24f, 0.18f));
            Color[] greens = { new Color(0.28f, 0.45f, 0.22f), new Color(0.34f, 0.5f, 0.24f), new Color(0.24f, 0.4f, 0.26f) };
            var leaves = ProjectSetup.Mat("City_Leaves" + variant % 3, greens[variant % 3]);
            var trunk = ProjectSetup.Primitive(PrimitiveType.Cylinder, "Trunk", root, bark, false);
            trunk.transform.localPosition = foot + Vector3.up * (1.3f * size);
            trunk.transform.localScale = new Vector3(0.22f, 1.3f, 0.22f) * size;
            Vector3[] blobs = { new Vector3(0f, 3.3f, 0f), new Vector3(0.7f, 2.8f, 0.3f), new Vector3(-0.5f, 2.9f, -0.5f), new Vector3(0.1f, 4.0f, -0.2f) };
            float[] radii = { 2.4f, 1.8f, 1.9f, 1.6f };
            for (int i = 0; i < blobs.Length; i++)
            {
                var b = ProjectSetup.Primitive(PrimitiveType.Sphere, "Leaves", root, leaves, false);
                b.transform.localPosition = foot + blobs[i] * size;
                b.transform.localScale = Vector3.one * radii[i] * size;
            }
        }

        // ------------------------------------------------------------ drawing

        delegate Color Pixel(float x, float y);

        static Color Bay(int style, float x, float y)
        {
            float n = Noise(x, y) * 0.04f;
            switch (style)
            {
                case 1: // glass office: a band of glass, a mullion, a spandrel
                {
                    var wall = new Color(0.62f, 0.67f, 0.72f);
                    if (y < 0.18f || y > 0.92f) return Shade(wall, n, 0.15f);
                    if (Mathf.Abs(x - 0.5f) < 0.015f || x < 0.03f || x > 0.97f) return Shade(new Color(0.3f, 0.33f, 0.36f), n, 0.5f);
                    return Glass(x, y, new Color(0.2f, 0.32f, 0.42f));
                }
                case 2: // brick, small windows with a stone lintel and sill
                {
                    var brick = new Color(0.66f, 0.38f, 0.3f);
                    bool mortar = Mathf.Repeat(y * 24f, 1f) < 0.12f || Mathf.Repeat(x * 8f + (Mathf.Floor(y * 24f) % 2) * 0.5f, 1f) < 0.05f;
                    var wall = mortar ? new Color(0.72f, 0.68f, 0.62f) : brick;
                    if (x > 0.27f && x < 0.73f && ((y > 0.8f && y < 0.86f) || (y > 0.2f && y < 0.25f))) return new Color(0.85f, 0.82f, 0.76f, 0.2f);
                    if (x > 0.3f && x < 0.7f && y > 0.25f && y < 0.8f)
                        return Frame(x, y, 0.3f, 0.7f, 0.25f, 0.8f, 0.03f) ? new Color(0.9f, 0.9f, 0.88f, 0.3f) : Glass(x, y, new Color(0.13f, 0.17f, 0.22f));
                    return Shade(wall, n * 2f, 0.08f);
                }
                default: // plaster with tall framed windows
                {
                    var wall = new Color(0.86f, 0.82f, 0.74f);
                    if (x > 0.26f && x < 0.74f && y > 0.2f && y < 0.24f) return new Color(0.95f, 0.94f, 0.9f, 0.2f);
                    if (x > 0.28f && x < 0.72f && y > 0.24f && y < 0.84f)
                    {
                        if (Frame(x, y, 0.28f, 0.72f, 0.24f, 0.84f, 0.025f) || Mathf.Abs(x - 0.5f) < 0.012f) return new Color(0.95f, 0.95f, 0.93f, 0.3f);
                        return Glass(x, y, new Color(0.15f, 0.2f, 0.27f));
                    }
                    return Shade(wall, n, 0.1f);
                }
            }
        }

        static Color Shop(int style, float x, float y)
        {
            Color[] signs = { new Color(0.55f, 0.18f, 0.16f), new Color(0.15f, 0.3f, 0.45f), new Color(0.22f, 0.38f, 0.25f) };
            if (y > 0.8f) return y > 0.96f ? new Color(0.85f, 0.83f, 0.78f, 0.2f) : Shade(signs[style % 3], Noise(x, y) * 0.03f, 0.3f);
            if (y < 0.06f) return new Color(0.35f, 0.34f, 0.33f, 0.1f);
            if (Frame(x, y, 0.04f, 0.96f, 0.06f, 0.78f, 0.02f) || Mathf.Abs(x - 0.5f) < 0.01f || (x > 0.62f && x < 0.64f)) return new Color(0.18f, 0.18f, 0.19f, 0.5f);
            if (x > 0.66f && x < 0.94f && y < 0.66f) return new Color(0.1f, 0.1f, 0.11f, 0.4f); // the door
            return Glass(x, y, new Color(0.16f, 0.2f, 0.24f));
        }

        static Color Glass(float x, float y, Color c)
        {
            float sheen = Mathf.Clamp01(1f - Mathf.Abs((x - y * 0.6f) * 3f - 0.4f)) * 0.12f;
            var g = c * (0.8f + y * 0.4f) + new Color(sheen, sheen, sheen);
            g.a = 0.9f;
            return g;
        }

        static bool Frame(float x, float y, float x0, float x1, float y0, float y1, float w) =>
            x < x0 + w || x > x1 - w || y < y0 + w || y > y1 - w;

        static Color Shade(Color c, float n, float smooth) { var o = c * (1f + n); o.a = smooth; return o; }

        static float Noise(float x, float y) => Mathf.PerlinNoise(x * 23f + 3.1f, y * 23f + 7.7f) - 0.5f;

        static Texture2D Texture(string name, Pixel pixel)
        {
            ProjectSetup.EnsureFolder(Dir);
            string path = $"{Dir}/{name}.png";
            var tex = new Texture2D(Px, Px, TextureFormat.RGBA32, false);
            for (int j = 0; j < Px; j++)
                for (int i = 0; i < Px; i++)
                    tex.SetPixel(i, j, pixel((i + 0.5f) / Px, (j + 0.5f) / Px));
            tex.Apply();
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.alphaIsTransparency = false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material TexturedMat(string name, Texture2D tex, Vector2 tiling)
        {
            string path = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetTexture("_BaseMap", tex);
            m.SetTextureScale("_BaseMap", tiling);
            m.SetColor("_BaseColor", Color.white);
            // Smoothness from the picture's alpha: glass shines, walls do not.
            m.SetFloat("_SmoothnessTextureChannel", 1f);
            m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            m.SetFloat("_Smoothness", 1f);
            m.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}

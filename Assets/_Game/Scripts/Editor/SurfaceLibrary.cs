using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// The game's surfaces as materials (ROADMAP M25.2 / M25.3, GDD §14.14). The texture sets come from code
    /// (<c>Tools/Textures/surfaces.py</c> writes <c>Art/Textures/&lt;Name&gt;_Color / _Normal / _Mask.png</c>); this
    /// sets how they import and builds one material per model slot name under <c>Art/Materials/Surfaces</c>.
    /// Models are mapped at real size (1 UV unit = 1 m), so a material's tiling is 1 / the size of one tile.
    /// The mask is the URP Lit packing: R metallic, G occlusion, A smoothness.
    /// </summary>
    internal static class SurfaceLibrary
    {
        public const string TextureDir = "Assets/_Game/Art/Textures";
        public const string MaterialDir = "Assets/_Game/Art/Materials/Surfaces";
        static readonly string[] CutOuts = { "Leaves", "PaintWhite", "PaintYellow", "Manhole", "Oil" };

        static readonly Dictionary<string, Material> Made = new Dictionary<string, Material>();

        /// <summary>The material for a model's slot name; null (and an error) if there is none.</summary>
        public static Material Get(string slot)
        {
            if (Made.Count == 0) Build();
            if (Made.TryGetValue(slot, out var m)) return m;
            Debug.LogError($"[Surfaces] No material for the slot '{slot}'.");
            return null;
        }

        [MenuItem("Steal and Run/Setup/Surfaces (textures and materials)", priority = 23)]
        public static void Build()
        {
            ConfigureTextures();
            ProjectSetup.EnsureFolder(MaterialDir);
            Made.Clear();
            Color white = Color.white;

            // The street and the stone, brick and metal of the buildings: full texture sets.
            Textured("Asphalt", "Asphalt", 4f, white, grime: 0.9f);
            Textured("Concrete", "Concrete", 3f, white, grime: 0.8f);
            Textured("Granite", "Granite", 1f, white, grime: 0.6f);
            Textured("Limestone", "Limestone", 2.4f, new Color(1f, 0.985f, 0.95f), grime: 1f);
            Textured("LimestonePlain", "LimestonePlain", 2f, new Color(1f, 0.985f, 0.95f), grime: 1f);
            Textured("Brick", "Brick", 1.8f, new Color(0.86f, 0.80f, 0.80f), grime: 1f);
            Textured("BrickDark", "Brick", 1.8f, new Color(0.58f, 0.50f, 0.48f), grime: 1f);
            Textured("Plaster", "Plaster", 2.5f, new Color(1f, 0.96f, 0.88f), grime: 1f);
            Textured("Bronze", "Bronze", 1f, white);
            Textured("PaintedMetal", "PaintedMetal", 1f, white);
            Textured("Bark", "Bark", 1f, white);
            Textured("Tyre", "Tread", 0.22f, white);
            Textured("Cloth", "Weave", 0.02f, new Color(0.20f, 0.27f, 0.22f));        // the jacket
            Textured("ClothLegs", "Weave", 0.02f, new Color(0.13f, 0.16f, 0.23f));    // the trousers
            Textured("Shirt", "Weave", 0.02f, new Color(0.80f, 0.78f, 0.72f));

            // Painted, plain and glowing surfaces.
            Flat("PaintDark", new Color(0.035f, 0.04f, 0.04f), 0.45f);
            Flat("PaintLight", new Color(0.78f, 0.76f, 0.70f), 0.45f);
            Flat("Interior", new Color(0.62f, 0.56f, 0.46f), 0.25f);
            Flat("InteriorFloor", new Color(0.34f, 0.29f, 0.24f), 0.7f);
            Flat("Wood", new Color(0.26f, 0.15f, 0.08f), 0.5f);
            Flat("Shop1", new Color(0.06f, 0.20f, 0.16f), 0.5f);
            Flat("Shop2", new Color(0.34f, 0.06f, 0.05f), 0.5f);
            Flat("Shop3", new Color(0.06f, 0.11f, 0.26f), 0.5f);
            Flat("Awning1", new Color(0.52f, 0.10f, 0.08f), 0.15f);
            Flat("Awning2", new Color(0.10f, 0.26f, 0.21f), 0.15f);
            Flat("SignLetter", new Color(0.92f, 0.88f, 0.74f), 0.4f);
            Flat("Roof", new Color(0.13f, 0.13f, 0.14f), 0.1f);
            Flat("ShopFloor", new Color(0.36f, 0.31f, 0.26f), 0.55f);
            Flat("ShopInterior", new Color(0.72f, 0.68f, 0.60f), 0.2f);
            Flat("Blind", new Color(0.74f, 0.71f, 0.63f), 0.2f);
            Flat("RoomDark", new Color(0.035f, 0.035f, 0.04f), 0.3f);
            Flat("SignalBody", new Color(0.04f, 0.04f, 0.04f), 0.4f);
            Flat("SignalAmber", new Color(0.22f, 0.13f, 0.02f), 0.6f);
            Flat("SignalGreen", new Color(0.02f, 0.18f, 0.09f), 0.6f);
            Flat("HydrantPaint", new Color(0.62f, 0.08f, 0.06f), 0.5f);
            Flat("SignGreen", new Color(0.03f, 0.24f, 0.13f), 0.45f);
            Flat("Soil", new Color(0.08f, 0.06f, 0.045f), 0.05f);
            Glowing("InteriorLight", new Color(0.9f, 0.88f, 0.8f), new Color(1f, 0.90f, 0.72f), 1.5f);
            Glowing("LampGlass", new Color(0.9f, 0.88f, 0.82f), new Color(1f, 0.86f, 0.62f), 0.1f, 0.7f);
            Glowing("WindowLit", new Color(0.035f, 0.035f, 0.04f), new Color(1f, 0.80f, 0.52f), 0f, 0.3f);
            Glowing("LampLens", new Color(0.85f, 0.85f, 0.80f), new Color(1f, 0.84f, 0.60f), 0f, 0.6f);
            Glowing("SignalRed", new Color(0.5f, 0.03f, 0.02f), new Color(1f, 0.10f, 0.05f), 4f, 0.6f);

            // Glass: clear with a strong mirror.
            Glass("Glass", new Color(0.10f, 0.13f, 0.15f, 0.30f));
            Glass("CarGlass", new Color(0.05f, 0.07f, 0.08f, 0.55f));

            // Paint on the road, stains, the cover in it; the leaves of the trees.
            Overlay("PaintWhite", "PaintWhite", false);
            Overlay("PaintYellow", "PaintYellow", false);
            Overlay("Oil", "Oil", false, 0.75f);
            Overlay("Manhole", "Manhole", true);
            Leaves("Leaves", "Leaves");

            // Cars.
            CarPaint("Paint", new Color(0.36f, 0.04f, 0.04f));
            CarPaint("PaintNavy", new Color(0.02f, 0.03f, 0.07f));
            CarPaint("Paint2", new Color(0.86f, 0.86f, 0.84f));
            CarPaint("PaintSilver", new Color(0.42f, 0.45f, 0.48f));
            Flat("Trim", new Color(0.025f, 0.025f, 0.028f), 0.4f);
            Flat("Chrome", new Color(0.86f, 0.86f, 0.88f), 0.92f, 1f);
            Flat("Rim", new Color(0.62f, 0.63f, 0.66f), 0.8f, 1f);
            Flat("Brake", new Color(0.30f, 0.30f, 0.31f), 0.55f, 1f);
            Flat("Grille", new Color(0.02f, 0.02f, 0.02f), 0.5f);
            Flat("Plate", new Color(0.86f, 0.86f, 0.80f), 0.5f);
            Flat("Livery", new Color(0.02f, 0.05f, 0.22f), 0.5f);
            Flat("Indicator", new Color(0.85f, 0.38f, 0.04f), 0.85f);
            Flat("Seat", new Color(0.11f, 0.10f, 0.09f), 0.3f);
            Flat("Dash", new Color(0.045f, 0.045f, 0.05f), 0.35f);
            Flat("Carpet", new Color(0.03f, 0.03f, 0.03f), 0.05f);
            Flat("Housing", new Color(0.03f, 0.03f, 0.03f), 0.5f);
            Glowing("Light", new Color(0.92f, 0.93f, 0.95f), new Color(1f, 0.96f, 0.88f), 0.25f, 0.9f);
            Glowing("Tail", new Color(0.42f, 0.02f, 0.02f), new Color(1f, 0.06f, 0.03f), 0.3f, 0.85f);
            Glowing("LensRed", new Color(0.55f, 0.03f, 0.03f), new Color(1f, 0.08f, 0.05f), 0f, 0.9f);
            Glowing("LensBlue", new Color(0.03f, 0.08f, 0.55f), new Color(0.10f, 0.25f, 1f), 0f, 0.9f);
            Glowing("LensClear", new Color(0.85f, 0.85f, 0.85f), new Color(1f, 1f, 1f), 0f, 0.9f);

            // People.
            Flat("Skin", new Color(0.76f, 0.55f, 0.43f), 0.38f);
            Flat("Hair", new Color(0.10f, 0.07f, 0.05f), 0.45f);
            Flat("Eye", new Color(0.90f, 0.90f, 0.88f), 0.8f);
            Flat("Iris", new Color(0.12f, 0.07f, 0.04f), 0.85f);
            Flat("Lip", new Color(0.60f, 0.34f, 0.31f), 0.5f);
            Flat("Brow", new Color(0.09f, 0.06f, 0.045f), 0.3f);
            Flat("Shoe", new Color(0.50f, 0.12f, 0.09f), 0.35f);
            Flat("Sole", new Color(0.84f, 0.84f, 0.80f), 0.4f);
            Flat("Belt", new Color(0.06f, 0.045f, 0.035f), 0.5f);
            Flat("Metal", new Color(0.60f, 0.60f, 0.62f), 0.75f, 1f);

            AssetDatabase.SaveAssets();
            Debug.Log($"[Surfaces] {Made.Count} materials in {MaterialDir}.");
        }

        static void ConfigureTextures()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TextureDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
                string file = System.IO.Path.GetFileNameWithoutExtension(path);
                string set = file.Substring(0, file.LastIndexOf('_'));
                bool normal = file.EndsWith("_Normal"), mask = file.EndsWith("_Mask");
                bool cut = System.Array.IndexOf(CutOuts, set) >= 0;
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                var wrap = cut ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                bool alpha = cut && !normal && !mask;
                if (importer.textureType == type && importer.sRGBTexture == !(normal || mask) && importer.wrapMode == wrap
                    && importer.anisoLevel == 8 && importer.mipmapEnabled && importer.alphaIsTransparency == alpha
                    && importer.maxTextureSize == 2048) continue;
                importer.textureType = type;
                importer.sRGBTexture = !(normal || mask);
                importer.wrapMode = wrap;
                importer.anisoLevel = 8;
                importer.mipmapEnabled = true;
                importer.alphaIsTransparency = alpha;
                importer.maxTextureSize = 2048;
                importer.SaveAndReimport();
            }
        }

        static Texture2D Tex(string set, string map)
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureDir}/{set}_{map}.png");
            if (t == null && map == "Color") Debug.LogError($"[Surfaces] Missing texture {set}_{map}.png: run Tools/Textures/surfaces.py in Blender.");
            return t;
        }

        static Material Fresh(string name, string shader = "Universal Render Pipeline/Lit")
        {
            string path = $"{MaterialDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find(shader);
            if (m == null)
            {
                m = new Material(sh);
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != sh) m.shader = sh;
            Made[name] = m;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Maps(Material m, string set, float tileMetres)
        {
            var scale = Vector2.one / tileMetres;
            m.SetTexture("_BaseMap", Tex(set, "Color"));
            m.SetTextureScale("_BaseMap", scale);
            var normal = Tex(set, "Normal");
            m.SetTexture("_BumpMap", normal);
            if (normal != null) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            var mask = Tex(set, "Mask");
            m.SetTexture("_MetallicGlossMap", mask);
            m.SetTexture("_OcclusionMap", mask);
            if (mask != null)
            {
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.EnableKeyword("_OCCLUSIONMAP");
                m.SetFloat("_Smoothness", 1f);          // the map's alpha is the smoothness; this scales it
                m.SetFloat("_Metallic", 1f);
                m.SetFloat("_OcclusionStrength", 1f);
            }
        }

        static Material Textured(string name, string set, float tileMetres, Color tint, float grime = 0f)
        {
            var m = Fresh(name);
            m.SetColor("_BaseColor", tint);
            Maps(m, set, tileMetres);
            if (grime > 0f)
            {
                // Large soft variation over the tiling texture, so a long wall or street does not show the tile.
                m.SetTexture("_DetailAlbedoMap", Tex("Grime", "Color"));
                m.SetTextureScale("_DetailAlbedoMap", Vector2.one / 12f);
                m.SetFloat("_DetailAlbedoMapScale", grime);
                m.EnableKeyword("_DETAIL_MULX2");
            }
            else m.DisableKeyword("_DETAIL_MULX2");
            return m;
        }

        static Material Flat(string name, Color colour, float smoothness, float metallic = 0f)
        {
            var m = Fresh(name);
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            return m;
        }

        /// <summary>A surface that can light up. The strength here is its day value; the scene's preview raises it at dusk.</summary>
        static Material Glowing(string name, Color colour, Color glow, float strength, float smoothness = 0.3f)
        {
            var m = Flat(name, colour, smoothness);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", glow.linear * strength);
            return m;
        }

        static Material Glass(string name, Color colour)
        {
            var m = Flat(name, colour, 0.96f);
            ProjectSetup.Transparent(m);
            m.SetFloat("_Cull", (float)CullMode.Back);
            return m;
        }

        static Material CarPaint(string name, Color colour)
        {
            var m = Fresh(name, "Universal Render Pipeline/Complex Lit");
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Metallic", 0.35f);
            m.SetFloat("_Smoothness", 0.55f);
            m.SetFloat("_ClearCoat", 1f);
            m.SetFloat("_ClearCoatMask", 1f);
            m.SetFloat("_ClearCoatSmoothness", 0.93f);
            m.EnableKeyword("_CLEARCOAT");
            m.SetFloat("_Cull", (float)CullMode.Off);       // the cabin shows the inside of the shell through the glass
            m.doubleSidedGI = true;
            return m;
        }

        /// <summary>Something lying on the road: its colour map's alpha is where it covers.</summary>
        static Material Overlay(string name, string set, bool full, float strength = 1f)
        {
            var m = Fresh(name);
            m.SetColor("_BaseColor", new Color(1f, 1f, 1f, strength));
            if (full) Maps(m, set, 1f);
            else
            {
                m.SetTexture("_BaseMap", Tex(set, "Color"));
                m.SetFloat("_Smoothness", 0.3f);
            }
            m.SetTextureScale("_BaseMap", Vector2.one);
            ProjectSetup.Transparent(m);
            m.renderQueue = (int)RenderQueue.Transparent - 10;   // under the glass and everything else see-through
            return m;
        }

        static Material Leaves(string name, string set)
        {
            var m = Fresh(name);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", Tex(set, "Color"));
            m.SetFloat("_Smoothness", 0.25f);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.4f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            m.doubleSidedGI = true;
            return m;
        }
    }
}

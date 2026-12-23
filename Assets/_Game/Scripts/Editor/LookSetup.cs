using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// The game's look (art pass): a post-processing profile (filmic tonemapping, gentle bloom, a little more contrast
    /// and colour, a soft vignette) set as the render pipeline's default for every scene; a procedural sky material
    /// for <see cref="StealAndRun.UI.Daylight"/> to tint per time of day; and longer, softer shadows so streets keep
    /// their shade at third-person distances. Run by Run All.
    /// </summary>
    internal static class LookSetup
    {
        const string Dir = "Assets/_Game/Art/Look";
        public const string ProfilePath = Dir + "/GameLook.asset";
        public const string SkyPath = Dir + "/Sky.mat";

        [MenuItem("Steal and Run/Setup/Look (post, sky, shadows)", priority = 22)]
        public static void Build()
        {
            ProjectSetup.EnsureFolder(Dir);
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            foreach (var c in profile.components.ToArray()) { profile.Remove(c.GetType()); Object.DestroyImmediate(c, true); }

            var tone = Add<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.ACES);
            var bloom = Add<Bloom>(profile);
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.6f);
            var colour = Add<ColorAdjustments>(profile);
            colour.postExposure.Override(0.35f);
            colour.contrast.Override(14f);
            colour.saturation.Override(14f);
            var vignette = Add<Vignette>(profile);
            vignette.intensity.Override(0.2f);
            vignette.smoothness.Override(0.45f);
            EditorUtility.SetDirty(profile);

            var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
            if (sky == null)
            {
                sky = new Material(Shader.Find("Skybox/Procedural"));
                AssetDatabase.CreateAsset(sky, SkyPath);
            }
            sky.SetFloat("_SunSize", 0.04f);
            sky.SetFloat("_AtmosphereThickness", 1.0f);
            sky.SetFloat("_Exposure", 1.2f);
            EditorUtility.SetDirty(sky);

            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                asset.volumeProfile = profile;
                asset.shadowDistance = 140f;
                if (asset.name.StartsWith("PC"))
                {
                    asset.shadowCascadeCount = 4;
                    asset.mainLightShadowmapResolution = 4096;
                    asset.msaaSampleCount = 4;
                }
                EditorUtility.SetDirty(asset);
            }
            AssetDatabase.SaveAssets();
        }

        static T Add<T>(VolumeProfile profile) where T : VolumeComponent
        {
            var c = profile.Add<T>(true);
            c.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }

        public static Material Sky => AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
    }
}

using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// The render foundation (ROADMAP M25.1, GDD §14.14). Builds, by script:
    /// the default post-processing profile (filmic tonemapping, bloom, a soft vignette; <see cref="StealAndRun.UI.Daylight"/>
    /// grades over it per time of day); a procedural sky material; the height-fog material; and four quality tiers,
    /// Low / Medium / High / Ultra, each a render pipeline asset with its own renderer (Forward+, ambient occlusion,
    /// decals, the fog pass, the GPU resident drawer) set as the project's quality levels in that order, which is
    /// the order of <see cref="GraphicsPreset"/>. Run by Run All.
    /// </summary>
    internal static class LookSetup
    {
        const string Dir = "Assets/_Game/Art/Look";
        const string QualityDir = "Assets/Settings/Quality";
        const string TemplatePipeline = "Assets/Settings/PC_RPAsset.asset", TemplateRenderer = "Assets/Settings/PC_Renderer.asset";
        public const string ProfilePath = Dir + "/GameLook.asset";
        public const string SkyPath = Dir + "/Sky.mat";
        public const string FogPath = Dir + "/Fog.mat";
        const string FogShader = "Hidden/StealAndRun/HeightFog";

        struct Tier
        {
            public string name;
            public float renderScale, shadowDistance, lodBias;
            public int shadowResolution, cascades, softShadows; // softShadows: 0 off, 1 low, 2 medium, 3 high
            public bool occlusion, occlusionHalfSize;
            public int occlusionSamples; // 0 high (12), 1 medium (8), 2 low (4)
            public bool deepColour;      // 64-bit HDR buffers instead of 32
            public int anisotropic;      // 0 off, 1 per texture, 2 forced on
            public int mipLimit;         // textures drop this many mip levels
        }

        // The order here is the order of GraphicsPreset and of the quality levels.
        static readonly Tier[] Tiers =
        {
            new Tier { name = "Low", renderScale = 0.8f, shadowDistance = 60f, lodBias = 0.7f, shadowResolution = 1024, cascades = 2, softShadows = 0,
                occlusion = false, occlusionHalfSize = true, occlusionSamples = 2, deepColour = false, anisotropic = 0, mipLimit = 1 },
            new Tier { name = "Medium", renderScale = 1f, shadowDistance = 100f, lodBias = 1f, shadowResolution = 2048, cascades = 3, softShadows = 1,
                occlusion = true, occlusionHalfSize = true, occlusionSamples = 1, deepColour = false, anisotropic = 1, mipLimit = 0 },
            new Tier { name = "High", renderScale = 1f, shadowDistance = 150f, lodBias = 1.5f, shadowResolution = 4096, cascades = 4, softShadows = 2,
                occlusion = true, occlusionHalfSize = false, occlusionSamples = 0, deepColour = false, anisotropic = 2, mipLimit = 0 },
            new Tier { name = "Ultra", renderScale = 1f, shadowDistance = 220f, lodBias = 2f, shadowResolution = 4096, cascades = 4, softShadows = 3,
                occlusion = true, occlusionHalfSize = false, occlusionSamples = 0, deepColour = true, anisotropic = 2, mipLimit = 0 },
        };
        const int DefaultTier = 2; // High

        [MenuItem("Steal and Run/Setup/Look (post, sky, fog, quality tiers)", priority = 22)]
        public static void Build()
        {
            ProjectSetup.EnsureFolder(Dir);
            var profile = BuildProfile();
            BuildSky();
            var fog = BuildFog();

            ProjectSetup.EnsureFolder(QualityDir);
            var pipelines = new UniversalRenderPipelineAsset[Tiers.Length];
            for (int i = 0; i < Tiers.Length; i++) pipelines[i] = BuildTier(Tiers[i], profile, fog);
            SetQualityLevels(pipelines);
            GraphicsSettings.defaultRenderPipeline = pipelines[DefaultTier];
            // The GPU resident drawer needs every BatchRendererGroup shader variant kept in builds.
            var graphics = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            graphics.FindProperty("m_BrgStripping").intValue = (int)BatchRendererGroupStrippingMode.KeepAll;
            graphics.ApplyModifiedPropertiesWithoutUndo();
            // Meshes joined by static batching are out of the resident drawer's reach, and the city is 24,000 of them.
            var player = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            var batching = player.FindProperty("m_BuildTargetBatching");
            for (int i = 0; i < batching.arraySize; i++)
                batching.GetArrayElementAtIndex(i).FindPropertyRelative("m_StaticBatching").boolValue = false;
            player.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ profile, sky, fog

        static VolumeProfile BuildProfile()
        {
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
            bloom.scatter.Override(0.65f);
            bloom.highQualityFiltering.Override(true);
            var colour = Add<ColorAdjustments>(profile);
            colour.postExposure.Override(0.2f);
            colour.contrast.Override(10f);
            colour.saturation.Override(10f);
            var vignette = Add<Vignette>(profile);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.45f);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        static void BuildSky()
        {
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
        }

        static Material BuildFog()
        {
            var shader = Shader.Find(FogShader);
            if (shader == null) { Debug.LogError($"[Look] Shader {FogShader} not found; no haze."); return null; }
            var fog = AssetDatabase.LoadAssetAtPath<Material>(FogPath);
            if (fog == null)
            {
                fog = new Material(shader);
                AssetDatabase.CreateAsset(fog, FogPath);
            }
            fog.shader = shader;
            EditorUtility.SetDirty(fog);
            return fog;
        }

        // ------------------------------------------------------------------ quality tiers

        static UniversalRenderPipelineAsset BuildTier(Tier tier, VolumeProfile profile, Material fog)
        {
            string pipelinePath = $"{QualityDir}/SR_{tier.name}.asset", rendererPath = $"{QualityDir}/SR_{tier.name}_Renderer.asset";
            // Copies of the template the project came with carry every shader and resource reference a renderer needs.
            if (AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath) == null) AssetDatabase.CopyAsset(TemplateRenderer, rendererPath);
            if (AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath) == null) AssetDatabase.CopyAsset(TemplatePipeline, pipelinePath);
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);

            renderer.renderingMode = RenderingMode.ForwardPlus; // the resident drawer needs it; it also lifts the light limit

            var occlusion = Feature<ScreenSpaceAmbientOcclusion>(renderer, "ScreenSpaceAmbientOcclusion");
            var o = new SerializedObject(occlusion);
            var s = o.FindProperty("m_Settings");
            s.FindPropertyRelative("AOMethod").intValue = 1;       // interleaved gradient: no grain once blurred
            s.FindPropertyRelative("Downsample").boolValue = tier.occlusionHalfSize;
            s.FindPropertyRelative("AfterOpaque").boolValue = false;
            s.FindPropertyRelative("Source").intValue = 1;         // depth and normals
            s.FindPropertyRelative("NormalSamples").intValue = 1;
            s.FindPropertyRelative("Intensity").floatValue = 1.2f;
            s.FindPropertyRelative("DirectLightingStrength").floatValue = 0.35f;
            s.FindPropertyRelative("Radius").floatValue = 0.4f;     // metres: corners, sills, under cars
            s.FindPropertyRelative("Samples").intValue = tier.occlusionSamples;
            s.FindPropertyRelative("BlurQuality").intValue = 0;      // bilateral
            s.FindPropertyRelative("Falloff").floatValue = 120f;
            o.ApplyModifiedPropertiesWithoutUndo();
            occlusion.SetActive(tier.occlusion);

            var decals = Feature<DecalRendererFeature>(renderer, "Decals");
            var d = new SerializedObject(decals);
            d.FindProperty("m_Settings").FindPropertyRelative("maxDrawDistance").floatValue = tier.shadowDistance * 1.5f;
            d.ApplyModifiedPropertiesWithoutUndo();

            var haze = Feature<FullScreenPassRendererFeature>(renderer, "HeightFog");
            haze.passMaterial = fog;
            haze.passIndex = 0;
            haze.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingPostProcessing;
            haze.requirements = ScriptableRenderPassInput.Depth;
            haze.fetchColorBuffer = true;
            haze.SetActive(fog != null);
            EditorUtility.SetDirty(haze);
            EditorUtility.SetDirty(renderer);

            pipeline.renderScale = tier.renderScale;
            pipeline.msaaSampleCount = 1; // edges are smoothed in post, per preset (GraphicsQuality.SetUp)
            pipeline.supportsHDR = true;
            pipeline.hdrColorBufferPrecision = tier.deepColour ? HDRColorBufferPrecision._64Bits : HDRColorBufferPrecision._32Bits;
            pipeline.shadowDistance = tier.shadowDistance;
            pipeline.shadowCascadeCount = tier.cascades;
            pipeline.mainLightShadowmapResolution = tier.shadowResolution;
            pipeline.cascadeBorder = 0.15f;
            pipeline.colorGradingMode = ColorGradingMode.HighDynamicRange;
            pipeline.colorGradingLutSize = 32;
            pipeline.supportsCameraDepthTexture = true;
            pipeline.useSRPBatcher = true;
            pipeline.volumeProfile = profile;
            var p = new SerializedObject(pipeline);
            var list = p.FindProperty("m_RendererDataList");
            list.arraySize = 1;
            list.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            p.FindProperty("m_DefaultRendererIndex").intValue = 0;
            p.FindProperty("m_GPUResidentDrawerMode").intValue = 1; // instanced drawing
            p.FindProperty("m_SoftShadowsSupported").boolValue = tier.softShadows > 0;
            p.FindProperty("m_SoftShadowQuality").intValue = Mathf.Max(1, tier.softShadows);
            p.FindProperty("m_AdditionalLightsRenderingMode").intValue = 1; // per pixel
            p.FindProperty("m_ReflectionProbeBlending").boolValue = true;
            p.FindProperty("m_ReflectionProbeBoxProjection").boolValue = true;
            p.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
            return pipeline;
        }

        /// <summary>The renderer's feature of type <typeparamref name="T"/> with this name, added if it has none.</summary>
        static T Feature<T>(UniversalRendererData renderer, string name) where T : ScriptableRendererFeature
        {
            foreach (var existing in renderer.rendererFeatures)
                if (existing is T found && found.name == name) return found;
            var feature = ScriptableObject.CreateInstance<T>();
            feature.name = name;
            AssetDatabase.AddObjectToAsset(feature, renderer);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);
            var so = new SerializedObject(renderer);
            var features = so.FindProperty("m_RendererFeatures");
            features.arraySize++;
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
            var map = so.FindProperty("m_RendererFeatureMap");
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderer);
            return feature;
        }

        /// <summary>Makes the project's quality levels exactly the tiers, in order, each with its own pipeline asset.</summary>
        static void SetQualityLevels(UniversalRenderPipelineAsset[] pipelines)
        {
            var settings = new SerializedObject(QualitySettings.GetQualitySettings());
            var levels = settings.FindProperty("m_QualitySettings");
            levels.arraySize = Tiers.Length; // a new level starts as a copy of the last; every field that matters is set below
            for (int i = 0; i < Tiers.Length; i++)
            {
                var tier = Tiers[i];
                var level = levels.GetArrayElementAtIndex(i);
                level.FindPropertyRelative("name").stringValue = tier.name;
                level.FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipelines[i];
                level.FindPropertyRelative("excludedTargetPlatforms").arraySize = 0;
                level.FindPropertyRelative("antiAliasing").intValue = 0;
                level.FindPropertyRelative("vSyncCount").intValue = 1;
                level.FindPropertyRelative("lodBias").floatValue = tier.lodBias;
                level.FindPropertyRelative("anisotropicTextures").intValue = tier.anisotropic;
                level.FindPropertyRelative("globalTextureMipmapLimit").intValue = tier.mipLimit;
                level.FindPropertyRelative("realtimeReflectionProbes").boolValue = true;
                level.FindPropertyRelative("softParticles").boolValue = i > 0;
                level.FindPropertyRelative("skinWeights").intValue = i == 0 ? 2 : 4;
            }
            settings.FindProperty("m_CurrentQuality").intValue = DefaultTier;
            settings.ApplyModifiedPropertiesWithoutUndo();
            QualitySettings.SetQualityLevel(DefaultTier, true);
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

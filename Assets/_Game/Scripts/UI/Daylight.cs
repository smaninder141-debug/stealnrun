using System;
using StealAndRun.Match;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace StealAndRun.UI
{
    /// <summary>
    /// Lights the scene for this match's <see cref="TimeOfDay"/> (GDD §12, §14.14): one preset each for morning, day
    /// and evening — the sun's direction, colour and strength, the light from the sky, the sky's tint, the haze
    /// (the height fog pass, <c>Art/Look/Shaders/HeightFog</c>) and the colour grade. It also sets up the view camera
    /// for the graphics preset and keeps a reflection probe at the viewer so glass and paint mirror the street.
    /// Lives on the Match object, so it re-lights each scene the session loads. Local presentation only; the server
    /// picks the time.
    /// </summary>
    public sealed class Daylight : MonoBehaviour
    {
        [Serializable]
        public struct Preset
        {
            public Vector3 sunAngles;
            public Color sunColour;
            public float sunIntensity;
            [Tooltip("Light from the sky on surfaces facing up, to the side and down.")]
            public Color skyLight, sideLight, groundLight;
            public Color skyTint;
            [Tooltip("The haze, and the haze looking toward the sun.")]
            public Color fogColour, fogSunColour;
            [Tooltip("Haze per metre at street level.")]
            public float fogDensity;
            [Tooltip("How fast the haze thins with height, per metre.")]
            public float fogFalloff;
            [Tooltip("Grade: exposure in stops, white balance, contrast and saturation in the volume's units, bloom strength.")]
            public float exposure, temperature, contrast, saturation, bloom;
        }

        static readonly int FogColorId = Shader.PropertyToID("_SRFogColor"), FogSunColorId = Shader.PropertyToID("_SRFogSunColor"),
            FogParamsId = Shader.PropertyToID("_SRFogParams"), FogSunDirId = Shader.PropertyToID("_SRFogSunDir");

        [Tooltip("Morning, day, evening, in that order.")]
        [SerializeField] Preset[] presets = new Preset[3];
        [Tooltip("The procedural sky (Art/Look/Sky.mat); a copy is tinted per preset.")]
        [SerializeField] Material sky;

        Material _sky;
        Volume _grade;
        VolumeProfile _profile;
        ColorAdjustments _adjust;
        WhiteBalance _white;
        Bloom _bloom;

        MatchManager _match;
        Light _sun;
        Camera _camera;
        TimeOfDay _applied;
        bool _any;

        void Awake() => _match = GetComponent<MatchManager>();

        void OnEnable() => GraphicsQuality.Changed += OnQualityChanged;

        void OnDisable()
        {
            GraphicsQuality.Changed -= OnQualityChanged;
            Shader.SetGlobalVector(FogParamsId, Vector4.zero); // no haze once the session is over
        }

        void OnQualityChanged() => _camera = null; // set the camera up again on the next frame

        void Update()
        {
            if (_match == null || !_match.IsSpawned || presets == null || presets.Length < 3) return;
            if (_sun == null) _sun = FindSun();
            if (_sun == null) return;
            var cam = Camera.main;
            if (cam != null && cam != _camera)
            {
                _camera = cam;
                cam.clearFlags = CameraClearFlags.Skybox;
                GraphicsQuality.SetUp(cam);
                if (cam.GetComponent<ViewProbe>() == null) cam.gameObject.AddComponent<ViewProbe>();
            }
            var time = _match.TimeOfDay;
            if (_any && time == _applied && _sun == RenderSettings.sun) return;
            Apply(presets[(int)time]);
            _applied = time;
            _any = true;
        }

        void Apply(Preset p)
        {
            _sun.transform.rotation = Quaternion.Euler(p.sunAngles);
            _sun.color = p.sunColour;
            _sun.intensity = p.sunIntensity;
            _sun.shadows = LightShadows.Soft;
            RenderSettings.sun = _sun;

            // The sky, and the light it throws into the shade. The sky's own ground half takes the haze's colour, so
            // the horizon closes without a seam.
            if (sky != null)
            {
                if (_sky == null) _sky = new Material(sky);
                _sky.SetColor("_SkyTint", p.skyTint);
                _sky.SetColor("_GroundColor", p.fogColour);
                RenderSettings.skybox = _sky;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = p.skyLight;
            RenderSettings.ambientEquatorColor = p.sideLight;
            RenderSettings.ambientGroundColor = p.groundLight;
            DynamicGI.UpdateEnvironment(); // the sky's reflection follows the new sky

            // Haze: the full-screen pass does it; the built-in fog would lay a second one on top.
            RenderSettings.fog = false;
            Shader.SetGlobalColor(FogColorId, p.fogColour.linear);
            var sunHaze = p.fogSunColour.linear;
            Shader.SetGlobalVector(FogSunColorId, new Vector4(sunHaze.r, sunHaze.g, sunHaze.b, 6f));
            Shader.SetGlobalVector(FogParamsId, new Vector4(p.fogDensity, p.fogFalloff, 0f, 0.92f));
            Vector3 toSun = -_sun.transform.forward;
            Shader.SetGlobalVector(FogSunDirId, new Vector4(toSun.x, toSun.y, toSun.z, 1f));

            // The grade for this time of day, over the project's default look.
            if (_grade == null)
            {
                var go = new GameObject("Daylight Grade");
                go.transform.SetParent(transform, false);
                _grade = go.AddComponent<Volume>();
                _grade.isGlobal = true;
                _grade.priority = 10f;
                _profile = ScriptableObject.CreateInstance<VolumeProfile>();
                _adjust = _profile.Add<ColorAdjustments>(true);
                _white = _profile.Add<WhiteBalance>(true);
                _bloom = _profile.Add<Bloom>(true);
                _grade.sharedProfile = _profile;
            }
            _adjust.active = true; _white.active = true; _bloom.active = true;
            _adjust.postExposure.Override(p.exposure);
            _adjust.contrast.Override(p.contrast);
            _adjust.saturation.Override(p.saturation);
            _white.temperature.Override(p.temperature);
            _bloom.intensity.Override(p.bloom);
        }

        void OnDestroy()
        {
            if (_sky != null) Destroy(_sky);
            if (_profile != null) Destroy(_profile);
        }

        static Light FindSun()
        {
            foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                if (light.type == LightType.Directional) return light;
            return null;
        }
    }
}

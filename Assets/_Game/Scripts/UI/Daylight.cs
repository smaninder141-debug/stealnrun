using System;
using StealAndRun.Match;
using UnityEngine;
using UnityEngine.Rendering;

namespace StealAndRun.UI
{
    /// <summary>
    /// Lights the scene for this match's <see cref="TimeOfDay"/> (GDD §12), basic: one preset each for morning, day and
    /// evening — the sun's direction, colour and strength, the ambient light, the sky's tint and the haze; it also turns
    /// on the view camera's post-processing. Lives on the Match object, so it
    /// re-lights each scene the session loads. Local presentation only; the server picks the time.
    /// </summary>
    public sealed class Daylight : MonoBehaviour
    {
        [Serializable]
        public struct Preset
        {
            public Vector3 sunAngles;
            public Color sunColour;
            public float sunIntensity;
            public Color ambient;
            public Color skyTint;
            public Color fogColour;
            public float fogDensity;
        }

        [Tooltip("Morning, day, evening, in that order.")]
        [SerializeField] Preset[] presets = new Preset[3];
        [Tooltip("The procedural sky (Art/Look/Sky.mat); a copy is tinted per preset.")]
        [SerializeField] Material sky;

        Material _sky;

        MatchManager _match;
        Light _sun;
        TimeOfDay _applied;
        bool _any;

        void Awake() => _match = GetComponent<MatchManager>();

        void Update()
        {
            if (_match == null || !_match.IsSpawned || presets == null || presets.Length < 3) return;
            if (_sun == null) _sun = FindSun();
            if (_sun == null) return;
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
            RenderSettings.sun = _sun;

            // Sky, light from the sky and ground, and haze that softens the far streets.
            if (sky != null)
            {
                if (_sky == null) _sky = new Material(sky);
                _sky.SetColor("_SkyTint", p.skyTint);
                RenderSettings.skybox = _sky;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = p.ambient * 1.25f;
            RenderSettings.ambientEquatorColor = p.ambient;
            RenderSettings.ambientGroundColor = p.ambient * 0.55f;
            RenderSettings.fog = p.fogDensity > 0f;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = p.fogColour;
            RenderSettings.fogDensity = p.fogDensity;

            // The view camera draws the sky and the post-processing (filmic colour, bloom), smoothed edges.
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.Skybox;
                var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
                data.renderPostProcessing = true;
                data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            }
        }

        void OnDestroy()
        {
            if (_sky != null) Destroy(_sky);
        }

        static Light FindSun()
        {
            foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                if (light.type == LightType.Directional) return light;
            return null;
        }
    }
}

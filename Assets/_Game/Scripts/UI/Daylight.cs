using System;
using StealAndRun.Match;
using UnityEngine;

namespace StealAndRun.UI
{
    /// <summary>
    /// Lights the scene for this match's <see cref="TimeOfDay"/> (GDD §12, §14.14): one preset each for morning, day
    /// and evening — the sun's direction, colour and strength, the light from the sky, the sky's tint, the haze
    /// and the colour grade (all put on the scene by <see cref="DaylightRig"/>). It also sets up the view camera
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

        [Tooltip("Morning, day, evening, in that order.")]
        [SerializeField] Preset[] presets = new Preset[3];
        [Tooltip("The procedural sky (Art/Look/Sky.mat); a copy is tinted per preset.")]
        [SerializeField] Material sky;

        readonly DaylightRig _rig = new DaylightRig();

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
            DaylightRig.ClearHaze(); // no haze once the session is over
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
            _rig.Apply(presets[(int)time], _sun, sky, transform);
            _applied = time;
            _any = true;
        }

        void OnDestroy() => _rig.Dispose();

        static Light FindSun()
        {
            foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                if (light.type == LightType.Directional) return light;
            return null;
        }
    }
}

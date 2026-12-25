using System;
using System.Collections.Generic;
using StealAndRun.Match;
using UnityEngine;

namespace StealAndRun.UI
{
    /// <summary>
    /// The game's light on an art scene that has no match (the beauty corner, ROADMAP M25.2): the same presets as
    /// <see cref="Daylight"/> through the same <see cref="DaylightRig"/>, with the time of day picked here instead of
    /// by the server. It also does what the city will do at dusk: street and shop lights come on in the evening and
    /// the listed materials glow (lit windows, lamp lenses, headlights). Dev scenes only; nothing in a match uses it.
    /// </summary>
    public sealed class LookPreview : MonoBehaviour
    {
        /// <summary>A material that lights up: its emission is the colour times a strength per time of day.</summary>
        [Serializable]
        public struct Glow
        {
            public Material material;
            public Color colour;
            public float morning, day, evening;
        }

        [Tooltip("Morning, day, evening, in that order: copied from the Match prefab's Daylight.")]
        [SerializeField] Daylight.Preset[] presets = new Daylight.Preset[3];
        [SerializeField] Material sky;
        [SerializeField] Light sun;
        [SerializeField] TimeOfDay time = TimeOfDay.Day;
        [Tooltip("On in the evening only.")]
        [SerializeField] Light[] eveningLights = new Light[0];
        [SerializeField] Glow[] glows = new Glow[0];

        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        readonly DaylightRig _rig = new DaylightRig();
        Material[] _copies;
        Camera _camera;
        bool _applied;

        /// <summary>The time of day shown; change it and the scene re-lights on the next frame.</summary>
        public TimeOfDay Time
        {
            get => time;
            set { time = value; _applied = false; }
        }

        void OnEnable() => GraphicsQuality.Changed += OnQualityChanged;

        void OnDisable()
        {
            GraphicsQuality.Changed -= OnQualityChanged;
            DaylightRig.ClearHaze();
        }

        void OnQualityChanged() => _camera = null;

        void Start()
        {
            // The glowing materials are copied for this run, so playing the scene never rewrites the assets.
            _copies = new Material[glows.Length];
            var swap = new Dictionary<Material, Material>();
            for (int i = 0; i < glows.Length; i++)
            {
                if (glows[i].material == null) continue;
                _copies[i] = new Material(glows[i].material);
                _copies[i].EnableKeyword("_EMISSION");
                _copies[i].globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                swap[glows[i].material] = _copies[i];
            }
            foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                var mats = renderer.sharedMaterials;
                bool changed = false;
                for (int m = 0; m < mats.Length; m++)
                    if (mats[m] != null && swap.TryGetValue(mats[m], out var copy)) { mats[m] = copy; changed = true; }
                if (changed) renderer.sharedMaterials = mats;
            }
        }

        void Update()
        {
            if (sun == null || presets == null || presets.Length < 3) return;
            var cam = Camera.main;
            if (cam != null && cam != _camera)
            {
                _camera = cam;
                cam.clearFlags = CameraClearFlags.Skybox;
                GraphicsQuality.SetUp(cam);
                if (cam.GetComponent<ViewProbe>() == null) cam.gameObject.AddComponent<ViewProbe>();
            }
            if (_applied && sun == RenderSettings.sun) return;
            _rig.Apply(presets[(int)time], sun, sky, transform);
            bool evening = time == TimeOfDay.Evening;
            foreach (var light in eveningLights)
                if (light != null) light.enabled = evening;
            for (int i = 0; i < glows.Length; i++)
            {
                if (_copies == null || _copies[i] == null) continue;
                float strength = time == TimeOfDay.Morning ? glows[i].morning : evening ? glows[i].evening : glows[i].day;
                _copies[i].SetColor(EmissionId, glows[i].colour.linear * strength);
            }
            _applied = true;
        }

        void OnDestroy()
        {
            _rig.Dispose();
            if (_copies == null) return;
            foreach (var copy in _copies)
                if (copy != null) Destroy(copy);
        }
    }
}

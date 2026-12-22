using System;
using StealAndRun.Match;
using UnityEngine;
using UnityEngine.Rendering;

namespace StealAndRun.UI
{
    /// <summary>
    /// Lights the scene for this match's <see cref="TimeOfDay"/> (GDD §12), basic: one preset each for morning, day and
    /// evening — the sun's direction, colour and strength, and the ambient light. Lives on the Match object, so it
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
        }

        [Tooltip("Morning, day, evening, in that order.")]
        [SerializeField] Preset[] presets = new Preset[3];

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
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = p.ambient;
        }

        static Light FindSun()
        {
            foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                if (light.type == LightType.Directional) return light;
            return null;
        }
    }
}

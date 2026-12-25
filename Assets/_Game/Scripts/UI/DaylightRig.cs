using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace StealAndRun.UI
{
    /// <summary>
    /// Puts one <see cref="Daylight.Preset"/> on the scene (GDD §12, §14.14): the sun, the sky and the light it
    /// throws into the shade, the haze (the height fog pass, <c>Art/Look/Shaders/HeightFog</c>) and the colour grade.
    /// <see cref="Daylight"/> uses it for a match; <see cref="LookPreview"/> uses it for an art scene with no match,
    /// so both show exactly the same light. Local presentation only.
    /// </summary>
    public sealed class DaylightRig
    {
        static readonly int FogColorId = Shader.PropertyToID("_SRFogColor"), FogSunColorId = Shader.PropertyToID("_SRFogSunColor"),
            FogParamsId = Shader.PropertyToID("_SRFogParams"), FogSunDirId = Shader.PropertyToID("_SRFogSunDir");

        Material _sky;
        Volume _grade;
        VolumeProfile _profile;
        ColorAdjustments _adjust;
        WhiteBalance _white;
        Bloom _bloom;

        /// <summary>No haze: for when the session (or the preview) is over.</summary>
        public static void ClearHaze() => Shader.SetGlobalVector(FogParamsId, Vector4.zero);

        /// <param name="sky">The procedural sky material; a copy is tinted.</param>
        /// <param name="owner">The grade's volume is made under this object.</param>
        public void Apply(in Daylight.Preset p, Light sun, Material sky, Transform owner)
        {
            sun.transform.rotation = Quaternion.Euler(p.sunAngles);
            sun.color = p.sunColour;
            sun.intensity = p.sunIntensity;
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;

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
            Vector3 toSun = -sun.transform.forward;
            Shader.SetGlobalVector(FogSunDirId, new Vector4(toSun.x, toSun.y, toSun.z, 1f));

            // The grade for this time of day, over the project's default look.
            if (_grade == null)
            {
                var go = new GameObject("Daylight Grade");
                go.transform.SetParent(owner, false);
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

        public void Dispose()
        {
            if (_sky != null) Object.Destroy(_sky);
            if (_profile != null) Object.Destroy(_profile);
            _sky = null; _profile = null;
        }
    }
}

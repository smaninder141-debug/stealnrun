using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace StealAndRun
{
    /// <summary>The four graphics presets (GDD §14.14). Their order is the order of the project's quality levels.</summary>
    public enum GraphicsPreset { Low = 0, Medium = 1, High = 2, Ultra = 3 }

    /// <summary>
    /// Applies a graphics preset on this machine: the quality level (each level has its own render pipeline asset,
    /// made by the editor's Look setup), vertical sync, and what a view camera needs from it (post-processing and
    /// the anti-aliasing method). Presentation only: nothing here is sent over the network or changes play.
    /// </summary>
    public static class GraphicsQuality
    {
        /// <summary>Raised after a preset has been applied, so cameras and probes can follow.</summary>
        public static event Action Changed;

        /// <summary>The preset in force (the current quality level).</summary>
        public static GraphicsPreset Preset => (GraphicsPreset)Mathf.Clamp(QualitySettings.GetQualityLevel(), 0, 3);

        public static void Apply(GraphicsPreset preset, bool vsync)
        {
            int level = Mathf.Clamp((int)preset, 0, QualitySettings.names.Length - 1);
            if (QualitySettings.GetQualityLevel() != level) QualitySettings.SetQualityLevel(level, true);
            QualitySettings.vSyncCount = vsync ? 1 : 0;
            Changed?.Invoke();
        }

        /// <summary>
        /// Post-processing and smoothed edges for a camera the player looks through. One method per preset: fast
        /// approximate on Low, morphological on Medium, temporal on High and Ultra (it also steadies thin lines and
        /// far windows, which the others cannot).
        /// </summary>
        public static void SetUp(Camera camera)
        {
            if (camera == null) return;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            switch (Preset)
            {
                case GraphicsPreset.Low:
                    data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                    break;
                case GraphicsPreset.Medium:
                    data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    data.antialiasingQuality = AntialiasingQuality.High;
                    break;
                default:
                    data.antialiasing = AntialiasingMode.TemporalAntiAliasing;
                    data.taaSettings.quality = Preset == GraphicsPreset.Ultra ? TemporalAAQuality.VeryHigh : TemporalAAQuality.High;
                    data.taaSettings.contrastAdaptiveSharpening = 0.35f;
                    break;
            }
        }

        /// <summary>Side of the cube the view's reflection probe renders, in pixels; 0 = the sky only.</summary>
        public static int ProbeResolution
        {
            get
            {
                switch (Preset)
                {
                    case GraphicsPreset.Ultra: return 256;
                    case GraphicsPreset.High: return 128;
                    default: return 0;
                }
            }
        }

        /// <summary>Seconds between two renders of the view's reflection probe.</summary>
        public static float ProbeInterval => Preset == GraphicsPreset.Ultra ? 1f : 2f;
    }
}

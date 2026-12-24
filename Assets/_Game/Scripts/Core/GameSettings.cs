using UnityEngine;

namespace StealAndRun
{
    /// <summary>
    /// The player's own settings, basic (GDD §11): master volume, mouse sensitivity and graphics (preset, vertical
    /// sync, full screen), kept on this machine in PlayerPrefs. Not gameplay: each player tunes their own; nothing
    /// is sent over the network.
    /// </summary>
    public static class GameSettings
    {
        const string VolumeKey = "settings.volume", MouseKey = "settings.mouse";
        const string QualityKey = "settings.quality", VSyncKey = "settings.vsync";
        public const float MinMouse = 0.25f, MaxMouse = 3f;
        /// <summary>Height of <see cref="DrawSliders"/>, for panels of a fixed size.</summary>
        public const float PanelHeight = 184f;

        static readonly string[] PresetNames = { "Low", "Medium", "High", "Ultra" };

        /// <summary>Master volume, 0 to 1 (every sound in the game).</summary>
        public static float Volume
        {
            get => PlayerPrefs.GetFloat(VolumeKey, 1f);
            set { PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value)); Apply(); }
        }

        /// <summary>Mouse look speed as a multiple of the normal (1).</summary>
        public static float MouseScale
        {
            get => PlayerPrefs.GetFloat(MouseKey, 1f);
            set => PlayerPrefs.SetFloat(MouseKey, Mathf.Clamp(value, MinMouse, MaxMouse));
        }

        /// <summary>The graphics preset (GDD §14.14). High unless the player chose another.</summary>
        public static GraphicsPreset Quality
        {
            get => (GraphicsPreset)Mathf.Clamp(PlayerPrefs.GetInt(QualityKey, (int)GraphicsPreset.High), 0, 3);
            set { PlayerPrefs.SetInt(QualityKey, (int)value); Apply(); }
        }

        /// <summary>Wait for the screen's refresh before showing a frame.</summary>
        public static bool VSync
        {
            get => PlayerPrefs.GetInt(VSyncKey, 1) != 0;
            set { PlayerPrefs.SetInt(VSyncKey, value ? 1 : 0); Apply(); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Apply()
        {
            AudioListener.volume = Volume;
            GraphicsQuality.Apply(Quality, VSync);
        }

        /// <summary>The settings, for IMGUI menus (main menu and the in-session panel).</summary>
        public static void DrawSliders()
        {
            GUILayout.Label($"Volume  {Mathf.RoundToInt(Volume * 100f)}%");
            float v = GUILayout.HorizontalSlider(Volume, 0f, 1f);
            if (!Mathf.Approximately(v, Volume)) Volume = v;
            GUILayout.Space(10f);
            GUILayout.Label($"Mouse sensitivity  {MouseScale:0.00}x");
            float m = GUILayout.HorizontalSlider(MouseScale, MinMouse, MaxMouse);
            if (!Mathf.Approximately(m, MouseScale)) MouseScale = m;
            GUILayout.Space(10f);

            GUILayout.Label("Graphics");
            int quality = (int)Quality;
            int picked = GUILayout.Toolbar(quality, PresetNames);
            if (picked != quality) Quality = (GraphicsPreset)picked;
            GUILayout.BeginHorizontal();
            bool vsync = GUILayout.Toggle(VSync, " V-sync");
            if (vsync != VSync) VSync = vsync;
            bool full = Screen.fullScreen;
            bool wantFull = GUILayout.Toggle(full, " Full screen");
            if (wantFull != full) Screen.fullScreenMode = wantFull ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);
        }
    }
}

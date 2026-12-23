using UnityEngine;

namespace StealAndRun
{
    /// <summary>
    /// The player's own settings, basic (GDD §11): master volume and mouse sensitivity, kept on this machine in
    /// PlayerPrefs. Not gameplay: each player tunes their own; nothing is sent over the network.
    /// </summary>
    public static class GameSettings
    {
        const string VolumeKey = "settings.volume", MouseKey = "settings.mouse";
        public const float MinMouse = 0.25f, MaxMouse = 3f;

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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Apply() => AudioListener.volume = Volume;

        /// <summary>The two sliders, for IMGUI menus (main menu and the in-session panel).</summary>
        public static void DrawSliders()
        {
            GUILayout.Label($"Volume  {Mathf.RoundToInt(Volume * 100f)}%");
            float v = GUILayout.HorizontalSlider(Volume, 0f, 1f);
            if (!Mathf.Approximately(v, Volume)) Volume = v;
            GUILayout.Space(10f);
            GUILayout.Label($"Mouse sensitivity  {MouseScale:0.00}x");
            float m = GUILayout.HorizontalSlider(MouseScale, MinMouse, MaxMouse);
            if (!Mathf.Approximately(m, MouseScale)) MouseScale = m;
            GUILayout.Space(6f);
        }
    }
}

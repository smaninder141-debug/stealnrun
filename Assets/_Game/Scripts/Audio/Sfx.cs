using UnityEngine;

namespace StealAndRun.Audio
{
    /// <summary>Plays the one-shot sounds (GDD §12): gunshots in the world, and the UI click.</summary>
    public static class Sfx
    {
        static AudioSource s_ui;

        /// <summary>A gunshot at <paramref name="at"/>: heavier guns (more damage, or pellets) sound lower.</summary>
        public static void Shot(Vector3 at, float damage, int pellets)
        {
            var go = new GameObject("Sfx_Shot");
            go.transform.position = at;
            var source = go.AddComponent<AudioSource>();
            Spatial(source, 4f, 140f);
            source.clip = SoundBank.Shot;
            source.pitch = pellets > 1 ? 0.7f : Mathf.Clamp(1.35f - damage / 80f, 0.75f, 1.3f) * Random.Range(0.95f, 1.05f);
            source.volume = 0.9f;
            source.Play();
            Object.Destroy(go, SoundBank.Shot.length / source.pitch + 0.1f);
        }

        /// <summary>The UI tick. Returns true, so it can sit in a button's condition: <c>if (GUI.Button(...) &amp;&amp; Sfx.Click())</c>.</summary>
        public static bool Click()
        {
            if (s_ui == null)
            {
                var go = new GameObject("Sfx_UI");
                Object.DontDestroyOnLoad(go);
                s_ui = go.AddComponent<AudioSource>();
                s_ui.spatialBlend = 0f;
            }
            s_ui.PlayOneShot(SoundBank.Click, 0.7f);
            return true;
        }

        /// <summary>A 3D source that fades out linearly to nothing at <paramref name="far"/> metres.</summary>
        public static void Spatial(AudioSource source, float near, float far)
        {
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = near;
            source.maxDistance = far;
            source.dopplerLevel = 0f;
            source.playOnAwake = false;
        }
    }
}

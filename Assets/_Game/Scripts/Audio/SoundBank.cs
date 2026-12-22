using UnityEngine;

namespace StealAndRun.Audio
{
    /// <summary>
    /// The essential sounds (GDD §12), basic: made in code from sine waves and noise the first time they are asked for,
    /// so every one is original and nothing is downloaded. Greybox quality until the audio pass (M26).
    /// </summary>
    public static class SoundBank
    {
        const int Rate = 44100;
        static AudioClip s_shot, s_engine, s_siren, s_alarm, s_carAlarm, s_click;

        /// <summary>A crack of noise over a low thump, 0.35 s.</summary>
        public static AudioClip Shot => s_shot != null ? s_shot : s_shot = Make("Shot", 0.35f, (t, rnd) =>
        {
            float crack = (rnd() * 2f - 1f) * Mathf.Exp(-t * 28f);
            float thump = Mathf.Sin(2f * Mathf.PI * 70f * t * (1f - t)) * Mathf.Exp(-t * 14f);
            return Mathf.Clamp(crack * 0.8f + thump * 0.7f, -1f, 1f);
        });

        /// <summary>One second of engine hum (a whole number of cycles, so it loops); pitch follows speed.</summary>
        public static AudioClip Engine => s_engine != null ? s_engine : s_engine = Make("Engine", 1f, (t, rnd) =>
        {
            float f = 40f; // Hz; 40 cycles in the clip
            float s = Mathf.Sin(2f * Mathf.PI * f * t) * 0.5f
                    + Mathf.Sin(2f * Mathf.PI * f * 2f * t) * 0.3f
                    + Mathf.Sin(2f * Mathf.PI * f * 3f * t) * 0.15f
                    + Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * 0.5f * t)) * 0.12f;
            return s * (0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * 8f * t)) + (rnd() * 2f - 1f) * 0.04f;
        });

        /// <summary>A police wail rising and falling between 650 and 1300 Hz, 2.4 s, looped.</summary>
        public static AudioClip Siren => s_siren != null ? s_siren : s_siren = MakePhase("Siren", 2.4f, t =>
        {
            float u = t / 2.4f;
            float sweep = u < 0.5f ? u * 2f : (1f - u) * 2f;
            return 650f + 650f * Mathf.SmoothStep(0f, 1f, sweep);
        }, (phase, t) => Mathf.Sin(phase) * 0.6f + Mathf.Sin(phase * 3f) * 0.15f);

        /// <summary>A shop alarm bell: a 1 kHz buzz, on and off four times a second, 1 s looped.</summary>
        public static AudioClip Alarm => s_alarm != null ? s_alarm : s_alarm = Make("Alarm", 1f, (t, rnd) =>
        {
            bool on = (t * 4f) % 1f < 0.6f;
            return on ? (Mathf.Sin(2f * Mathf.PI * 1000f * t) * 0.5f + Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 1000f * t)) * 0.15f) : 0f;
        });

        /// <summary>A car alarm: two tones taking turns, 1 s looped.</summary>
        public static AudioClip CarAlarm => s_carAlarm != null ? s_carAlarm : s_carAlarm = Make("CarAlarm", 1f, (t, rnd) =>
        {
            float f = (t * 6f) % 1f < 0.5f ? 900f : 1200f;
            return Mathf.Sign(Mathf.Sin(2f * Mathf.PI * f * t)) * 0.3f;
        });

        /// <summary>A short tick for buttons, 40 ms.</summary>
        public static AudioClip Click => s_click != null ? s_click : s_click = Make("Click", 0.04f, (t, rnd) =>
            Mathf.Sin(2f * Mathf.PI * 1800f * t) * Mathf.Exp(-t * 120f) * 0.6f);

        delegate float Wave(float t, System.Func<float> random);

        static AudioClip Make(string name, float seconds, Wave wave)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            var data = new float[n];
            var random = new System.Random(name.GetHashCode());
            System.Func<float> rnd = () => (float)random.NextDouble();
            for (int i = 0; i < n; i++) data[i] = wave((float)i / Rate, rnd);
            Fade(data);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A tone whose frequency moves: the phase is added up sample by sample.</summary>
        static AudioClip MakePhase(string name, float seconds, System.Func<float, float> frequency, System.Func<float, float, float> wave)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            var data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                phase += 2f * Mathf.PI * frequency(t) / Rate;
                if (phase > 2f * Mathf.PI) phase -= 2f * Mathf.PI;
                data[i] = wave(phase, t);
            }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A few samples of fade at each end, so a one-shot never clicks.</summary>
        static void Fade(float[] data)
        {
            int k = Mathf.Min(64, data.Length / 4);
            for (int i = 0; i < k; i++) data[i] *= (float)i / k;
        }
    }
}

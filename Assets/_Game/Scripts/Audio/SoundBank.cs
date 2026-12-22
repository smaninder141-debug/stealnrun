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

        /// <summary>
        /// A gunshot in layers, as sound designers build them: a sharp crack (a few milliseconds of bright noise), the body
        /// (noise through a falling low-pass), a low boom whose pitch drops, and the street's echo (a quieter, darker tail
        /// with a couple of late reflections). 1.2 s.
        /// </summary>
        public static AudioClip Shot => s_shot != null ? s_shot : s_shot = Shape("Shot", 1.2f, (data, rate) =>
        {
            var noise = new Noise(7);
            var body = Biquad.LowPass(3000f, 0.7f, rate);
            var tail = Biquad.LowPass(900f, 0.6f, rate);
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / rate;
                float w = noise.Next();
                float crack = w * Mathf.Exp(-t * 900f) * 1.2f;
                float bodyPart = body.Run(w) * Mathf.Exp(-t * 35f) * 1.4f;
                phase += 2f * Mathf.PI * (45f + 90f * Mathf.Exp(-t * 30f)) / rate;
                float boom = Mathf.Sin(phase) * Mathf.Exp(-t * 12f) * 0.9f;
                float echo = tail.Run(w) * (Mathf.Exp(-t * 4.5f) * 0.25f + Reflection(t, 0.09f) * 0.35f + Reflection(t, 0.21f) * 0.2f);
                data[i] = Soft(crack + bodyPart + boom + echo);
            }
        });

        static float Reflection(float t, float at) => t < at ? 0f : Mathf.Exp(-(t - at) * 40f);

        /// <summary>
        /// A police wail: a sweep that rises and falls like a capacitor charging and draining (600–1350 Hz, 3.2 s), a
        /// buzzy pulse wave through the resonances of a horn speaker, slightly clipped, as the classic siren designs do.
        /// </summary>
        public static AudioClip Siren => s_siren != null ? s_siren : s_siren = Shape("Siren", 3.2f, (data, rate) =>
        {
            var hornLow = Biquad.BandPass(1100f, 1.6f, rate);
            var hornHigh = Biquad.BandPass(2400f, 2.2f, rate);
            var cut = Biquad.HighPass(350f, 0.7f, rate);
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float u = (float)i / data.Length;
                float sweep = u < 0.5f ? 1f - Mathf.Exp(-u * 2f * 4f) : Mathf.Exp(-(u - 0.5f) * 2f * 4f);
                phase += 2f * Mathf.PI * (600f + 750f * sweep) / rate;
                float x = Mathf.Sin(phase);
                float pulse = x > 0.3f ? 1f : -1f;                       // a buzzy pulse wave
                float s = hornLow.Run(pulse) * 0.8f + hornHigh.Run(pulse) * 0.5f + x * 0.25f;
                data[i] = Soft(cut.Run(s) * 1.6f) * 0.7f;
            }
        });

        /// <summary>A shop alarm bell: a clapper striking metal 14 times a second; each strike rings inharmonic partials.</summary>
        public static AudioClip Alarm => s_alarm != null ? s_alarm : s_alarm = Shape("Alarm", 1f, (data, rate) =>
        {
            float[] partials = { 1f, 2.76f, 5.4f, 8.93f };
            float[] levels = { 1f, 0.6f, 0.35f, 0.2f };
            float[] decays = { 18f, 26f, 40f, 60f };
            const float strikes = 14f, pitch = 820f;
            var noise = new Noise(3);
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / rate;
                float since = t % (1f / strikes);
                float s = noise.Next() * Mathf.Exp(-since * 2000f) * 0.3f; // the clapper's hit
                for (int k = 0; k < partials.Length; k++)
                    s += Mathf.Sin(2f * Mathf.PI * pitch * partials[k] * t) * levels[k] * (0.35f + 0.65f * Mathf.Exp(-since * decays[k]));
                data[i] = Soft(s * 0.45f);
            }
        });

        /// <summary>A car alarm cycling through its patterns: a fast warble, then rising chirps. 2 s looped.</summary>
        public static AudioClip CarAlarm => s_carAlarm != null ? s_carAlarm : s_carAlarm = Shape("CarAlarm", 2f, (data, rate) =>
        {
            var horn = Biquad.BandPass(1600f, 1.1f, rate);
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / rate;
                float f = t < 1f
                    ? 1300f + 500f * Mathf.Sin(2f * Mathf.PI * 9f * t)              // warble
                    : 900f + 1300f * ((t - 1f) * 5f % 1f);                            // chirps
                phase += 2f * Mathf.PI * f / rate;
                float square = Mathf.Sin(phase) > 0f ? 1f : -1f;
                data[i] = Soft(horn.Run(square) * 1.5f) * 0.55f;
            }
        });

        /// <summary>A short tick for buttons, 40 ms.</summary>
        public static AudioClip Click => s_click != null ? s_click : s_click = Make("Click", 0.04f, (t, rnd) =>
            Mathf.Sin(2f * Mathf.PI * 1800f * t) * Mathf.Exp(-t * 120f) * 0.6f);

        delegate float Wave(float t, System.Func<float> random);

        /// <summary>A clip filled by <paramref name="fill"/> (data, sample rate), faded at the ends.</summary>
        static AudioClip Shape(string name, float seconds, System.Action<float[], int> fill)
        {
            int n = Mathf.RoundToInt(seconds * Rate);
            var data = new float[n];
            fill(data, Rate);
            Fade(data);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>A gentle clip that keeps a loud sum from going past full scale.</summary>
        static float Soft(float x) => (float)System.Math.Tanh(x);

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

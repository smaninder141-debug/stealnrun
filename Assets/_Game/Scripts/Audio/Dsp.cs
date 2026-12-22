using UnityEngine;

namespace StealAndRun.Audio
{
    /// <summary>A second-order filter (the usual "cookbook" biquad): low-pass, high-pass or band-pass.</summary>
    public struct Biquad
    {
        float b0, b1, b2, a1, a2, x1, x2, y1, y2;

        public static Biquad LowPass(float hz, float q, float rate) => Make(hz, q, rate, 0);
        public static Biquad HighPass(float hz, float q, float rate) => Make(hz, q, rate, 1);
        public static Biquad BandPass(float hz, float q, float rate) => Make(hz, q, rate, 2);

        static Biquad Make(float hz, float q, float rate, int kind)
        {
            float w = 2f * Mathf.PI * Mathf.Clamp(hz, 10f, rate * 0.45f) / rate;
            float cos = Mathf.Cos(w), alpha = Mathf.Sin(w) / (2f * q);
            float n0, n1, n2;
            if (kind == 0) { n0 = (1f - cos) * 0.5f; n1 = 1f - cos; n2 = n0; }
            else if (kind == 1) { n0 = (1f + cos) * 0.5f; n1 = -(1f + cos); n2 = n0; }
            else { n0 = alpha; n1 = 0f; n2 = -alpha; }
            float a0 = 1f + alpha;
            return new Biquad { b0 = n0 / a0, b1 = n1 / a0, b2 = n2 / a0, a1 = -2f * cos / a0, a2 = (1f - alpha) / a0 };
        }

        public float Run(float x)
        {
            float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            return y;
        }
    }

    /// <summary>
    /// A pipe: a delay line whose output feeds back through a one-pole low-pass (Karplus–Strong). A pulse sent in rings at
    /// the pipe's resonance (rate / length) and its overtones, losing its highs on each trip — how an exhaust or intake sounds.
    /// </summary>
    public sealed class Waveguide
    {
        readonly float[] _line;
        int _at;
        float _lp;
        readonly float _feedback, _damping;

        public Waveguide(int length, float feedback, float damping)
        {
            _line = new float[Mathf.Max(2, length)];
            _feedback = feedback;
            _damping = damping;
        }

        public float Run(float x)
        {
            float back = _line[_at];
            _lp += (back - _lp) * (1f - _damping);
            float y = x + _lp * _feedback;
            _line[_at] = y;
            _at = (_at + 1) % _line.Length;
            return y;
        }
    }

    /// <summary>A fast xorshift noise source that is safe to use on the audio thread.</summary>
    public struct Noise
    {
        uint _state;
        public Noise(uint seed) { _state = seed == 0 ? 0x9E3779B9u : seed; }
        /// <summary>White noise in -1..1.</summary>
        public float Next()
        {
            _state ^= _state << 13; _state ^= _state >> 17; _state ^= _state << 5;
            return (_state & 0xFFFFFF) / 8388608f - 1f;
        }
    }
}

using StealAndRun.Vehicles;
using UnityEngine;

namespace StealAndRun.Audio
{
    /// <summary>
    /// A car engine made live, sample by sample (GDD §12), the way procedural engine synths do it: every cylinder fires a
    /// pressure pulse once per two crank turns, in firing order (a V8's uneven gaps give its burble); the pulses ring
    /// through an exhaust pipe and muffler (waveguides) and an intake (a resonant filter with throttle hiss), with a
    /// little valve-train ticking; then a soft clip adds grit. RPM comes from road speed through a simple gearbox, load
    /// from how hard the car is speeding up, so it shifts, revs and idles like a car. Each kind of car has its own engine.
    ///
    /// The source plays a clip of constant ones and this filter multiplies its signal into it, so Unity's 3D distance
    /// and panning still apply. Silent (and nearly free) when the engine is off or the listener is far away.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class EngineSynth : MonoBehaviour
    {
        /// <summary>One kind of engine.</summary>
        public struct Spec
        {
            public int cylinders;
            public float[] firing;      // where in the 2-turn cycle each cylinder fires, 0..1 (uneven for a cross-plane V8)
            public float idleRpm, redlineRpm;
            public float pipeMetres;    // exhaust length: sets the main resonance
            public float muffler;       // 0 straight pipe .. 1 quiet family car
            public float gruff;         // how hard the soft clip drives
            public float volume;
        }

        static readonly float[] Inline4 = { 0f, 0.25f, 0.5f, 0.75f };
        static readonly float[] Inline3 = { 0f, 0.333f, 0.667f };
        static readonly float[] V6 = { 0f, 0.167f, 0.333f, 0.5f, 0.667f, 0.833f };
        static readonly float[] CrossV8 = { 0f, 0.1f, 0.25f, 0.375f, 0.5f, 0.6f, 0.75f, 0.875f }; // two cylinders close together, twice a cycle

        /// <summary>The engine for a car, by its kind (GDD §6).</summary>
        public static Spec For(VehicleDef def)
        {
            string id = def != null ? def.id : "";
            if (id.Contains("compact")) return new Spec { cylinders = 3, firing = Inline3, idleRpm = 900, redlineRpm = 6200, pipeMetres = 1.6f, muffler = 0.75f, gruff = 1.6f, volume = 0.8f };
            if (id.Contains("sports")) return new Spec { cylinders = 6, firing = V6, idleRpm = 1000, redlineRpm = 7800, pipeMetres = 1.1f, muffler = 0.35f, gruff = 2.2f, volume = 1f };
            if (id.Contains("muscle")) return new Spec { cylinders = 8, firing = CrossV8, idleRpm = 750, redlineRpm = 6200, pipeMetres = 2.2f, muffler = 0.2f, gruff = 3f, volume = 1.1f };
            if (id.Contains("van") || id.Contains("pickup")) return new Spec { cylinders = 4, firing = Inline4, idleRpm = 750, redlineRpm = 4800, pipeMetres = 2.6f, muffler = 0.6f, gruff = 2.4f, volume = 0.9f };
            if (id.Contains("cruiser") || id.Contains("police") || def != null && def.police) return new Spec { cylinders = 8, firing = CrossV8, idleRpm = 700, redlineRpm = 5800, pipeMetres = 2.4f, muffler = 0.55f, gruff = 2f, volume = 1f };
            if (id.Contains("suv")) return new Spec { cylinders = 6, firing = V6, idleRpm = 750, redlineRpm = 6000, pipeMetres = 2.4f, muffler = 0.65f, gruff = 1.8f, volume = 0.9f };
            return new Spec { cylinders = 4, firing = Inline4, idleRpm = 800, redlineRpm = 6500, pipeMetres = 1.8f, muffler = 0.7f, gruff = 1.6f, volume = 0.85f }; // sedan
        }

        // Gearbox: ratios, final drive and wheel radius turn road speed into engine RPM.
        static readonly float[] Gears = { 3.4f, 2.1f, 1.45f, 1.1f, 0.88f, 0.72f };
        const float FinalDrive = 3.6f, WheelRadius = 0.33f, ShiftUpAt = 0.82f, ShiftDownAt = 0.35f;
        const float HearingRange = 70f;

        Spec _spec;
        int _rate;
        Waveguide _exhaust, _muffler, _intake;
        Biquad _exhaustTone, _intakeTone, _tickTone, _raspTone, _dcBlock, _cabin;
        Noise _noise = new Noise(1);
        double _cycle;              // 0..1 over two crank turns
        float[] _jitter;            // each firing's own strength, for a slightly uneven, living sound

        // Set on the main thread, read on the audio thread.
        volatile float _rpm, _load, _gain;
        int _gear;
        float _smoothedRpm, _lastSpeed;
        Vector3 _lastPosition;
        bool _ready;

        /// <summary>True while the car rolls (a parked car that is pushed or towed still sounds alive).</summary>
        public bool Moving => _lastSpeed > 0.5f;

        /// <summary>Starts the engine sound for a car of this kind.</summary>
        public void Init(VehicleDef def)
        {
            _spec = For(def);
            _rate = AudioSettings.outputSampleRate;
            int pipe = Mathf.RoundToInt(_rate * 2f * _spec.pipeMetres / 343f);       // there and back at the speed of sound
            _exhaust = new Waveguide(pipe, 0.55f + 0.3f * (1f - _spec.muffler), 0.35f + 0.4f * _spec.muffler);
            _muffler = new Waveguide(Mathf.RoundToInt(pipe * 0.37f), 0.35f * _spec.muffler, 0.6f);
            _intake = new Waveguide(Mathf.RoundToInt(pipe * 0.55f), 0.4f, 0.5f);
            _exhaustTone = Biquad.LowPass(Mathf.Lerp(4200f, 1600f, _spec.muffler), 0.8f, _rate);
            _raspTone = Biquad.BandPass(Mathf.Lerp(1500f, 900f, _spec.muffler), 0.9f, _rate);
            _intakeTone = Biquad.BandPass(420f, 1.2f, _rate);
            _tickTone = Biquad.HighPass(3500f, 0.7f, _rate);
            _dcBlock = Biquad.HighPass(25f, 0.7f, _rate);
            _cabin = Biquad.LowPass(5200f, 0.7f, _rate);
            _jitter = new float[_spec.cylinders];
            for (int i = 0; i < _jitter.Length; i++) _jitter[i] = 1f;
            _noise = new Noise((uint)GetInstanceID() * 2654435761u);
            _smoothedRpm = _spec.idleRpm;
            _lastPosition = transform.position;

            var source = GetComponent<AudioSource>();
            source.clip = Ones();
            source.loop = true;
            source.Play();
            _ready = true;
        }

        /// <summary>Main thread, every frame: how fast the car goes and whether its engine runs.</summary>
        public void Drive(bool running, Vector3 listener)
        {
            if (!_ready) return;
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            float speed = (transform.position - _lastPosition).magnitude / dt;
            _lastPosition = transform.position;
            float accel = (speed - _lastSpeed) / dt;
            _lastSpeed = Mathf.Lerp(_lastSpeed, speed, 0.5f);

            bool near = (transform.position - listener).sqrMagnitude < HearingRange * HearingRange;
            if (!running || !near) { _gain = 0f; return; }

            // Gearbox: shift up near the redline, down when the revs sag.
            float wheelRpm = speed / (2f * Mathf.PI * WheelRadius) * 60f;
            float rpm = wheelRpm * Gears[_gear] * FinalDrive;
            if (rpm > _spec.redlineRpm * ShiftUpAt && _gear < Gears.Length - 1) _gear++;
            else if (_gear > 0 && wheelRpm * Gears[_gear - 1] * FinalDrive < _spec.redlineRpm * ShiftUpAt * 0.9f && rpm < _spec.redlineRpm * ShiftDownAt) _gear--;
            rpm = Mathf.Max(_spec.idleRpm, wheelRpm * Gears[_gear] * FinalDrive);
            if (speed < 0.5f) _gear = 0;
            _smoothedRpm = Mathf.Lerp(_smoothedRpm, Mathf.Min(rpm, _spec.redlineRpm), 1f - Mathf.Exp(-dt * 8f));

            _rpm = _smoothedRpm;
            _load = Mathf.Clamp01(0.25f + accel * 0.18f);
            _gain = _spec.volume;
        }

        void OnAudioFilterRead(float[] data, int channels) => Render(data, channels);

        /// <summary>Editor tools: run the engine at a set RPM and load, without a car (for the sound previews).</summary>
        public void Preview(float rpm, float load)
        {
            _rpm = rpm;
            _load = load;
            _gain = _spec.volume;
        }

        public Spec Engine => _spec;

        /// <summary>Multiplies the engine's sound into <paramref name="data"/> (interleaved, <paramref name="channels"/>).</summary>
        public void Render(float[] data, int channels)
        {
            float gain = _gain;
            if (!_ready || gain <= 0f)
            {
                System.Array.Clear(data, 0, data.Length);
                return;
            }
            float rpm = _rpm, load = _load;
            double step = rpm / 120.0 / _rate;              // one cycle = two crank turns
            int n = _spec.cylinders;
            float width = Mathf.Lerp(0.5f, 0.75f, load) / n;  // how long each exhaust valve stays open, as a share of the cycle
            float drive = 1f + _spec.gruff * load;

            for (int i = 0; i < data.Length; i += channels)
            {
                double before = _cycle;
                _cycle += step;
                if (_cycle >= 1.0) _cycle -= 1.0;

                // Firing pulses: a smooth hump while each cylinder's valve is open.
                float pulse = 0f;
                for (int c = 0; c < n; c++)
                {
                    float x = (float)(_cycle - _spec.firing[c]);
                    if (x < 0f) x += 1f;
                    if (x < width)
                    {
                        if (x < (float)step * 1.5f) _jitter[c] = 0.85f + 0.3f * (_noise.Next() * 0.5f + 0.5f); // a new firing
                        float u = x / width;
                        pulse += Mathf.Sin(u * Mathf.PI) * (1f - u) * _jitter[c];
                    }
                }
                pulse = pulse * (0.4f + 0.6f * load) - 0.25f;   // pressure swings around rest

                float exhaust = _exhaust.Run(pulse);
                exhaust = _exhaustTone.Run(exhaust + _muffler.Run(exhaust) * 0.5f);
                float intake = _intakeTone.Run(_intake.Run(pulse * 0.3f) + _noise.Next() * 0.15f * load);
                float hump = Mathf.Max(0f, pulse + 0.25f);
                float tick = _tickTone.Run(_noise.Next()) * hump * 0.04f;
                // Rasp: turbulent gas rushing out with each firing — noise that pulses with the cylinders.
                float rasp = _raspTone.Run(_noise.Next()) * hump * (0.25f + 0.75f * load) * (1.2f - 0.7f * _spec.muffler);

                float s = exhaust + intake * 0.5f + tick + rasp * 1.4f;
                s = _dcBlock.Run(s);
                s = (float)System.Math.Tanh(s * drive) / drive * 1.15f;
                s = _cabin.Run(s) * gain;

                for (int ch = 0; ch < channels; ch++) data[i + ch] *= s;
            }
        }

        static AudioClip s_ones;

        /// <summary>A clip of constant ones: the carrier the synth multiplies into, so 3D sound still applies.</summary>
        static AudioClip Ones()
        {
            if (s_ones != null) return s_ones;
            int rate = AudioSettings.outputSampleRate;
            var data = new float[rate];
            for (int i = 0; i < data.Length; i++) data[i] = 1f;
            s_ones = AudioClip.Create("Ones", data.Length, 1, rate, false);
            s_ones.SetData(data, 0);
            return s_ones;
        }
    }
}

using StealAndRun.Vehicles;
using UnityEngine;

namespace StealAndRun.Audio
{
    /// <summary>
    /// A car engine made live, sample by sample (GDD §12): every cylinder fires once per two crank turns, in firing order
    /// (a V8's uneven gaps give its burble). Each firing is a sharp pressure pulse plus a burst of turbulent noise, a little
    /// random in strength and timing as real combustion is; they pass through fixed resonances of the body and the
    /// exhaust pipe and a rasp band that the muffler tames, then a soft clip adds grit. (A first version rang the pulses
    /// through sustaining delay-line pipes: it droned like a spaceship. Fixed band-pass resonances keep the firings sharp.) RPM comes from road speed through a simple gearbox, load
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
        // Body and exhaust resonances (fixed, like the real pipe and shell; not ringing delay lines), the rasp band,
        // the intake hiss, and clean-up.
        Biquad _thump, _pipe, _pipeOvertone, _rasp, _intake, _dcBlock, _cabin;
        Noise _noise = new Noise(1);
        static uint _seeds;         // each engine its own noise, so no two cars sound identical
        // Firings: each is an impulse with a fast attack and a quick decay (two one-pole envelopes), so overlapping
        // firings add up. _fast and _slow make the pressure pulse; _burst shapes its noise.
        float _fast, _slow, _burst;
        double _untilNext;          // samples to the next firing
        int _nextCylinder;
        // No two cylinders are quite alike: each has its own strength and timing. This puts sound at half and quarter
        // the firing rate ("half orders"), the lumpy, mechanical character that tells an engine from an electronic buzz.
        float[] _cylinderStrength, _cylinderTiming;
        Biquad _mechanical;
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
            float pipeHz = 343f / (2f * _spec.pipeMetres);                          // the exhaust's first resonance
            _thump = Biquad.LowPass(220f, 0.7f, _rate);
            _pipe = Biquad.BandPass(pipeHz, 0.9f, _rate);
            _pipeOvertone = Biquad.BandPass(pipeHz * 3.1f, 1.1f, _rate);
            _rasp = Biquad.BandPass(Mathf.Lerp(1700f, 1000f, _spec.muffler), 0.7f, _rate);
            _intake = Biquad.BandPass(520f, 1.0f, _rate);
            _dcBlock = Biquad.HighPass(28f, 0.7f, _rate);
            _cabin = Biquad.LowPass(Mathf.Lerp(7000f, 4000f, _spec.muffler), 0.7f, _rate);
            _noise = new Noise(++_seeds * 2654435761u);
            var shape = new Noise((uint)(_spec.cylinders * 7919 + (int)_spec.idleRpm)); // the same imbalance for every car of a kind
            _cylinderStrength = new float[_spec.cylinders];
            _cylinderTiming = new float[_spec.cylinders];
            for (int c = 0; c < _spec.cylinders; c++)
            {
                _cylinderStrength[c] = 1f + shape.Next() * 0.28f;
                _cylinderTiming[c] = shape.Next() * 0.06f;
            }
            _mechanical = Biquad.BandPass(2400f, 0.6f, _rate);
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

        void OnAudioFilterRead(float[] data, int channels)
        {
            // Not set up yet (or torn down by a script reload while playing): stay silent.
            if (_spec.cylinders <= 0 || _cylinderStrength == null || _cylinderStrength.Length != _spec.cylinders)
            {
                System.Array.Clear(data, 0, data.Length);
                return;
            }
            Render(data, channels);
        }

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
            float rpm = Mathf.Max(200f, _rpm), load = _load;
            int n = _spec.cylinders;
            double cycleSamples = 120.0 / rpm * _rate;           // one cycle = two crank turns
            // A firing's pressure pulse: attack ~0.3 ms, decay a share of the gap between firings (short and punchy at
            // idle, smoother when revving), as a blast of gas leaves the valve and the pipe.
            float gap = (float)(cycleSamples / n);
            float decay = Mathf.Clamp(gap * 0.22f, 0.0015f * _rate, 0.006f * _rate);
            float slowK = Mathf.Exp(-1f / decay), fastK = Mathf.Exp(-1f / (0.0003f * _rate)), burstK = Mathf.Exp(-1f / (decay * 1.1f));
            float drive = 1f + _spec.gruff * (0.3f + 0.7f * load);
            float noisy = 0.9f + 0.9f * load;                   // how much of each firing is turbulence rather than thump
            float open = 1f - 0.6f * _spec.muffler;

            for (int i = 0; i < data.Length; i += channels)
            {
                _untilNext -= 1.0;
                if (_untilNext <= 0.0)
                {
                    // Fire: a little random in strength and timing, as real combustion is.
                    float strength = (0.55f + 0.45f * load) * _cylinderStrength[_nextCylinder] * (0.85f + 0.3f * (_noise.Next() * 0.5f + 0.5f));
                    _fast += strength;
                    _slow += strength;
                    _burst += strength;
                    int c = _nextCylinder;
                    _nextCylinder = (c + 1) % n;
                    float share = _spec.firing[_nextCylinder] - _spec.firing[c];
                    if (share <= 0f) share += 1f;
                    share += _cylinderTiming[_nextCylinder] / n - _cylinderTiming[c] / n;
                    _untilNext += cycleSamples * Mathf.Max(0.2f / n, share) * (1.0 + _noise.Next() * 0.02);
                }
                _fast *= fastK; _slow *= slowK; _burst *= burstK;
                float pressure = _slow - _fast;                   // rises in ~0.3 ms, dies away over the decay
                float turbulence = _noise.Next() * _burst;

                float x = pressure + turbulence * noisy;
                float s = _thump.Run(x) * 1.2f
                        + _pipe.Run(x) * 1.1f
                        + _pipeOvertone.Run(x) * 0.45f * open
                        + _rasp.Run(turbulence) * 0.9f * open * (0.4f + 0.6f * load)
                        + _intake.Run(_noise.Next()) * 0.05f * load
                        + _mechanical.Run(_noise.Next()) * 0.025f;      // valve train and belts, always there
                s = _dcBlock.Run(s);
                s = (float)System.Math.Tanh(s * drive) / drive * 1.1f;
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

using System.Collections.Generic;
using StealAndRun.AI;
using StealAndRun.Loot;
using StealAndRun.Vehicles;
using UnityEngine;

namespace StealAndRun.Audio
{
    /// <summary>
    /// The looping sounds of the world (GDD §12), basic: car engines (a live <see cref="EngineSynth"/> per car), sirens, robbery alarms and car
    /// alarms. Each follows replicated state, so every player hears the same. Lives on the Match object; local only.
    /// </summary>
    public sealed class WorldAudio : MonoBehaviour
    {
        sealed class Loop
        {
            public AudioSource source;
            public Vector3 lastPosition;
        }

        readonly Dictionary<Object, EngineSynth> _engines = new Dictionary<Object, EngineSynth>();
        AudioListener _listener;
        readonly Dictionary<Object, Loop> _sirens = new Dictionary<Object, Loop>();
        readonly Dictionary<Object, Loop> _alarms = new Dictionary<Object, Loop>();
        readonly Dictionary<Object, Loop> _carAlarms = new Dictionary<Object, Loop>();
        readonly List<Object> _gone = new List<Object>();

        void Update()
        {
            var listener = FindListener();
            foreach (var car in Vehicle.All)
            {
                if (!_engines.TryGetValue(car, out var engine) || engine == null)
                {
                    var go = new GameObject("Audio_Engine");
                    go.transform.SetParent(car.transform, false);
                    var source = go.AddComponent<AudioSource>();
                    Sfx.Spatial(source, 4f, 70f);
                    source.volume = 0.8f;
                    engine = go.AddComponent<EngineSynth>();
                    engine.Init(car.Def);
                    _engines[car] = engine;
                }
                bool running = car.HasDriver || car.GetComponent<TrafficCar>() != null || car.AiPolice;
                engine.Drive(running || engine.Moving, listener);
            }
            foreach (var siren in Siren.All)
                Set(Get(_sirens, siren, siren.transform, SoundBank.Siren, 8f, 160f), siren.IsOn, 1f, 0.8f);
            foreach (var target in RobberyTarget.All)
                Set(Get(_alarms, target, target.transform, SoundBank.Alarm, 6f, 90f), target.AlarmOn && !(target is Bank) /* the bank's alarm is silent (GDD §4.1) */, 1f, 0.7f);
            foreach (var theft in CarTheft.All)
                Set(Get(_carAlarms, theft, theft.transform, SoundBank.CarAlarm, 5f, 70f), theft.AlarmRinging, 1f, 0.6f);

            SweepEngines(); Sweep(_sirens); Sweep(_alarms); Sweep(_carAlarms);
        }

        Loop Get(Dictionary<Object, Loop> loops, Object owner, Transform at, AudioClip clip, float near, float far)
        {
            if (loops.TryGetValue(owner, out var loop) && loop.source != null) return loop;
            var go = new GameObject("Audio_" + clip.name);
            go.transform.SetParent(at, false);
            var source = go.AddComponent<AudioSource>();
            Sfx.Spatial(source, near, far);
            source.clip = clip;
            source.loop = true;
            source.time = Random.Range(0f, clip.length); // so many cars do not hum in step
            loop = new Loop { source = source, lastPosition = at.position };
            loops[owner] = loop;
            return loop;
        }

        static void Set(Loop loop, bool on, float pitch, float volume)
        {
            var s = loop.source;
            s.pitch = pitch;
            s.volume = volume;
            if (on && !s.isPlaying) s.Play();
            else if (!on && s.isPlaying) s.Stop();
        }

        Vector3 FindListener()
        {
            if (_listener == null || !_listener.isActiveAndEnabled) _listener = FindAnyObjectByType<AudioListener>();
            return _listener != null ? _listener.transform.position : Vector3.zero;
        }

        void SweepEngines()
        {
            _gone.Clear();
            foreach (var pair in _engines) if (pair.Key == null || pair.Value == null) _gone.Add(pair.Key);
            foreach (var key in _gone) _engines.Remove(key);
        }

        void Sweep(Dictionary<Object, Loop> loops)
        {
            _gone.Clear();
            foreach (var pair in loops) if (pair.Key == null || pair.Value.source == null) _gone.Add(pair.Key);
            foreach (var key in _gone) loops.Remove(key);
        }
    }
}

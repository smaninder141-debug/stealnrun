using System.IO;
using StealAndRun.Audio;
using StealAndRun.Vehicles;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// Renders the game's code-made sounds to WAV files in <c>Builds/SoundSamples</c> (not in git), so they can be heard
    /// and checked without playing: each car's engine revving up through the gears and back to idle, the gunshot, siren,
    /// alarm bell, car alarm and click. Writes a summary (peak, loudness, any broken samples) to Temp/sound-samples.txt.
    /// </summary>
    public static class SoundPreview
    {
        const string Folder = "Builds/SoundSamples";

        [MenuItem("Steal and Run/Audio/Export Sound Samples")]
        public static void Export()
        {
            Directory.CreateDirectory(Folder);
            var report = new System.Text.StringBuilder();
            foreach (var guid in AssetDatabase.FindAssets("t:VehicleDef"))
            {
                var def = AssetDatabase.LoadAssetAtPath<VehicleDef>(AssetDatabase.GUIDToAssetPath(guid));
                report.AppendLine(Write("Engine_" + def.displayName, RenderEngine(def)));
            }
            report.AppendLine(Write("Gunshot", Samples(SoundBank.Shot)));
            report.AppendLine(Write("Siren", Repeat(Samples(SoundBank.Siren), 2)));
            report.AppendLine(Write("AlarmBell", Repeat(Samples(SoundBank.Alarm), 3)));
            report.AppendLine(Write("CarAlarm", Repeat(Samples(SoundBank.CarAlarm), 2)));
            report.AppendLine(Write("Click", Samples(SoundBank.Click)));
            File.WriteAllText("Temp/sound-samples.txt", report.ToString());
            Debug.Log("[Audio] Sound samples written to " + Folder + "\n" + report);
        }

        /// <summary>Idle, then full throttle through three gears, then lift off back to idle: 10 s.</summary>
        static float[] RenderEngine(VehicleDef def)
        {
            var go = new GameObject("EnginePreview") { hideFlags = HideFlags.HideAndDontSave };
            go.AddComponent<AudioSource>();
            var engine = go.AddComponent<EngineSynth>();
            engine.Init(def);
            var spec = engine.Engine;
            int rate = AudioSettings.outputSampleRate, block = 256;
            var output = new float[rate * 10];
            var buffer = new float[block];
            float rpm = spec.idleRpm;
            for (int at = 0; at + block <= output.Length; at += block)
            {
                float t = (float)at / rate, load;
                if (t < 1.5f) { rpm = spec.idleRpm; load = 0.15f; }
                else if (t < 7.5f)
                {
                    // three pulls, each ending in a shift that drops the revs
                    float pull = (t - 1.5f) % 2f;
                    float low = t < 3.5f ? spec.idleRpm * 1.4f : spec.redlineRpm * 0.5f;
                    rpm = Mathf.Lerp(low, spec.redlineRpm * 0.85f, pull / 2f);
                    load = 1f;
                }
                else { rpm = Mathf.Lerp(rpm, spec.idleRpm, 0.02f); load = 0.1f; }
                engine.Preview(rpm, load);
                for (int i = 0; i < block; i++) buffer[i] = 1f;
                engine.Render(buffer, 1);
                System.Array.Copy(buffer, 0, output, at, block);
            }
            Object.DestroyImmediate(go);
            return output;
        }

        static float[] Samples(AudioClip clip)
        {
            var data = new float[clip.samples * clip.channels];
            clip.GetData(data, 0);
            return data;
        }

        static float[] Repeat(float[] data, int times)
        {
            var all = new float[data.Length * times];
            for (int k = 0; k < times; k++) System.Array.Copy(data, 0, all, k * data.Length, data.Length);
            return all;
        }

        /// <summary>Writes a 16-bit mono WAV and returns its line for the report.</summary>
        static string Write(string name, float[] data)
        {
            int rate = name.StartsWith("Engine_") ? AudioSettings.outputSampleRate : 44100;
            float peak = 0f; double sum = 0; int broken = 0;
            foreach (float x in data)
            {
                if (float.IsNaN(x) || float.IsInfinity(x)) { broken++; continue; }
                peak = Mathf.Max(peak, Mathf.Abs(x));
                sum += x * x;
            }
            float rms = Mathf.Sqrt((float)(sum / Mathf.Max(1, data.Length)));
            float scale = peak > 1f ? 1f / peak : 1f;
            using (var file = new BinaryWriter(File.Create(Path.Combine(Folder, name + ".wav"))))
            {
                int bytes = data.Length * 2;
                file.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); file.Write(36 + bytes);
                file.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); file.Write(16); file.Write((short)1); file.Write((short)1);
                file.Write(rate); file.Write(rate * 2); file.Write((short)2); file.Write((short)16);
                file.Write(System.Text.Encoding.ASCII.GetBytes("data")); file.Write(bytes);
                foreach (float x in data)
                    file.Write((short)Mathf.Clamp(Mathf.RoundToInt((float.IsNaN(x) ? 0f : x) * scale * 32767f), -32768, 32767));
            }
            return $"{name}: {data.Length / (float)rate:0.0} s, peak {peak:0.00}, rms {rms:0.000}, broken {broken}";
        }
    }
}

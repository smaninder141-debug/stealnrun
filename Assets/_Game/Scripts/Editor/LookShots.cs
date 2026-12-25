using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// Pictures of the City (or of the beauty corner, when that scene is the one playing) from fixed cameras, for comparing the look before and after an art change (ROADMAP v3:
    /// every look task ends with pictures from the same camera and the frame time). Play the City, then call
    /// <see cref="Run"/> (or the menu): the player's camera is parked at each pose in turn, the game view is saved to
    /// <c>Temp/shots/&lt;tag&gt;_&lt;pose&gt;.png</c>, and the average frame time at the street pose goes to
    /// <c>Temp/shots/&lt;tag&gt;.txt</c>. Dev tool: nothing here ships.
    /// </summary>
    public static class LookShots
    {
        struct Pose
        {
            public string name; public Vector3 position; public Vector3 angles; public float fov;
            public Pose(string name, Vector3 position, Vector3 angles, float fov = 0f) { this.name = name; this.position = position; this.angles = angles; this.fov = fov; }
        }

        // Bay City (GDD §10): the bank front on the island, a Midtown street, the island from the air, a Maple Heights
        // street and the Bay Bridge.
        static readonly Pose[] CityPoses =
        {
            new Pose("street", new Vector3(-150f, 1.7f, 33.2f), new Vector3(1f, 90f, 0f)),
            new Pose("bank", new Vector3(139f, 6f, 140f), new Vector3(6f, 38f, 0f)),
            new Pose("aerial", new Vector3(60f, 140f, -40f), new Vector3(28f, 25f, 0f)),
            new Pose("houses", new Vector3(-250f, 1.7f, -85f), new Vector3(0f, 90f, 0f)),
            new Pose("bridge", new Vector3(15f, 3f, 153.2f), new Vector3(-2f, 90f, 0f)),
        };

        // The beauty corner (Scenes/Dev/BeautyCorner, ROADMAP M25.2): the bank from across the crossing, square on and
        // from the foot of its steps, along the street, the cruiser, the person at 3 m, the shops.
        static readonly Pose[] CornerPoses =
        {
            new Pose("hero", new Vector3(-8.5f, 1.7f, -3.2f), new Vector3(-6.4f, 56.7f, 0f), 50f),
            new Pose("front", new Vector3(21f, 1.7f, -7.5f), new Vector3(-11f, 0f, 0f), 62f),
            new Pose("steps", new Vector3(15.5f, 1.7f, 8.4f), new Vector3(-16f, 44.6f, 0f), 60f),
            new Pose("street", new Vector3(-22f, 1.7f, -2.8f), new Vector3(-3f, 85f, 0f), 50f),
            new Pose("cars", new Vector3(11.5f, 1.3f, 1.2f), new Vector3(4f, 63.9f, 0f), 45f),
            new Pose("person", new Vector3(8.3f, 1.55f, 4.7f), new Vector3(3.5f, 45f, 0f), 40f),
            new Pose("shops", new Vector3(24f, 1.7f, 7f), new Vector3(-5f, -120f, 0f), 55f),
        };
        static Pose[] Poses = CityPoses;

        const int SettleFrames = 50, MeasureFrames = 200;
        // What draws over the picture: the HUDs and the session panel.
        static readonly string[] Overlays = { "MatchHud", "GameHud", "DevHud", "ConnectUI", "CopMarkers", "CopTools" };
        const string Dir = "Temp/shots";

        static string _tag;
        static int _pose, _frame, _measured;
        static double _sum, _worst;
        static Camera _camera;
        static readonly List<Behaviour> Parked = new List<Behaviour>();
        static int _vsync, _targetRate;
        static StringBuilder _report;

        public static bool Running { get; private set; }

        [MenuItem("Steal and Run/Dev/Look Shots (play the City first)")]
        static void Menu() => Run("shot");

        /// <summary>Starts a round of pictures named after <paramref name="tag"/>. Play mode only.</summary>
        public static bool Run(string tag)
        {
            if (!EditorApplication.isPlaying || Running) return false;
            _camera = Camera.main;
            if (_camera == null) return false;
            _tag = tag;
            Poses = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "BeautyCorner" ? CornerPoses : CityPoses;
            _pose = 0; _frame = 0; _measured = 0; _sum = 0; _worst = 0;
            Directory.CreateDirectory(Dir);
            // Whatever drives the camera or draws over the picture waits while the round runs.
            Parked.Clear();
            foreach (var cam in Object.FindObjectsByType<StealAndRun.Player.PlayerCamera>(FindObjectsInactive.Exclude))
                if (cam.enabled) { cam.enabled = false; Parked.Add(cam); }
            foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude))
                if (behaviour.enabled && System.Array.IndexOf(Overlays, behaviour.GetType().Name) >= 0) { behaviour.enabled = false; Parked.Add(behaviour); }
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                if (canvas.enabled) { canvas.enabled = false; Parked.Add(canvas); }
            _vsync = QualitySettings.vSyncCount; _targetRate = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            _report = new StringBuilder();
            _report.AppendLine($"tag {tag}  quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}  screen {Screen.width}x{Screen.height}  {SystemInfo.graphicsDeviceName}");
            Place();
            Running = true;
            EditorApplication.update += Tick;
            return true;
        }

        static void Place()
        {
            var p = Poses[_pose];
            _camera.transform.SetPositionAndRotation(p.position, Quaternion.Euler(p.angles));
            if (p.fov > 0f) _camera.fieldOfView = p.fov;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || _camera == null) { Finish(); return; }
            Place();
            _frame++;
            bool street = _pose == 0;
            if (street && _frame > SettleFrames && _measured < MeasureFrames)
            {
                double ms = Time.unscaledDeltaTime * 1000.0;
                _sum += ms; if (ms > _worst) _worst = ms; _measured++;
                return;
            }
            if (_frame < SettleFrames) return;
            if (_frame == (street ? SettleFrames + MeasureFrames + 1 : SettleFrames))
            {
                if (street) _report.AppendLine($"street  {_sum / Mathf.Max(1, _measured):0.00} ms average over {_measured} frames, worst {_worst:0.0} ms (editor game view, vsync off)");
                ScreenCapture.CaptureScreenshot($"{Dir}/{_tag}_{Poses[_pose].name}.png");
                return;
            }
            if (_frame < (street ? SettleFrames + MeasureFrames + 4 : SettleFrames + 3)) return; // the picture is written at the end of the frame
            _pose++; _frame = 0;
            if (_pose >= Poses.Length) Finish(); else Place();
        }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            Running = false;
            foreach (var b in Parked) if (b != null) b.enabled = true;
            Parked.Clear();
            QualitySettings.vSyncCount = _vsync; Application.targetFrameRate = _targetRate;
            if (_report != null) File.WriteAllText($"{Dir}/{_tag}.txt", _report.ToString());
            Debug.Log($"[LookShots] {_tag} finished: {_pose} of {Poses.Length} pictures.");
        }
    }
}

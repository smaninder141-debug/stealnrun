using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    public static class BuildTools
    {
        public const string DevClientPath = "Builds/DevClient/StealAndRun.exe";
        const string ResultPath = "Temp/build-result.txt";

        /// <summary>
        /// Development build that starts directly in the Sandbox. Run next to a hosting editor it joins as a
        /// client (see DevAutoHost); with -batchmode -nographics it is a headless network test client.
        /// </summary>
        [MenuItem("Steal and Run/Build/Dev Client (Sandbox)")]
        public static void BuildDevClient() =>
            Build(new[] { "Assets/_Game/Scenes/Dev/Sandbox.unity" }, DevClientPath, BuildOptions.Development);

        public const string GamePath = "Builds/Game/StealAndRun.exe";

        /// <summary>
        /// The game for players (M12.3): starts at the main menu (Boot) and plays in the City. Not a development
        /// build, so the dev tools (auto-host, bots, dev keys) are left out. Zip the folder to share it.
        /// </summary>
        [MenuItem("Steal and Run/Build/Game (Windows)")]
        public static void BuildGame() =>
            Build(new[] { "Assets/_Game/Scenes/Boot.unity", "Assets/_Game/Scenes/City.unity" }, GamePath, BuildOptions.None);

        static void Build(string[] scenes, string path, BuildOptions buildOptions)
        {
            File.WriteAllText(ResultPath, "RUNNING\n");
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = BuildTarget.StandaloneWindows64,
                options = buildOptions,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            string line = $"FINISHED result={s.result} errors={s.totalErrors} warnings={s.totalWarnings} " +
                          $"seconds={s.totalTime.TotalSeconds:0} size={s.totalSize / (1024 * 1024)}MB";
            File.WriteAllText(ResultPath, line + "\n");
            Debug.Log("[Build] " + line);
        }
    }
}

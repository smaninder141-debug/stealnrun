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
        public static void BuildDevClient()
        {
            File.WriteAllText(ResultPath, "RUNNING\n");
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/_Game/Scenes/Dev/Sandbox.unity" },
                locationPathName = DevClientPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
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

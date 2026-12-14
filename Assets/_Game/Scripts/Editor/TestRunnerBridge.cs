using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace StealAndRun.EditorTools
{
    /// <summary>
    /// Runs the project's tests from a menu item and writes a plain-text summary to
    /// Temp/test-results.txt, so results can be read without the Test Runner window.
    /// Callbacks are re-registered on every domain load because PlayMode runs reload scripts.
    /// </summary>
    [InitializeOnLoad]
    public static class TestRunnerBridge
    {
        public const string ResultPath = "Temp/test-results.txt";

        static readonly TestRunnerApi s_api;

        static TestRunnerBridge()
        {
            s_api = ScriptableObject.CreateInstance<TestRunnerApi>();
            s_api.hideFlags = HideFlags.HideAndDontSave;
            s_api.RegisterCallbacks(new Callbacks());
        }

        [MenuItem("Steal and Run/Tests/Run EditMode")]
        public static void RunEditMode() => Run(TestMode.EditMode, "StealAndRun.Tests.EditMode");

        [MenuItem("Steal and Run/Tests/Run PlayMode")]
        public static void RunPlayMode() => Run(TestMode.PlayMode, "StealAndRun.Tests.PlayMode");

        static void Run(TestMode mode, string assembly)
        {
            File.WriteAllText(ResultPath, "RUNNING\n");
            s_api.Execute(new ExecutionSettings(new Filter { testMode = mode, assemblyNames = new[] { assembly } }));
        }

        sealed class Callbacks : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                var log = new StringBuilder();
                log.AppendLine($"FINISHED status={result.TestStatus} passed={result.PassCount} " +
                               $"failed={result.FailCount} skipped={result.SkipCount}");
                Append(result, log);
                File.WriteAllText(ResultPath, log.ToString());
                Debug.Log("[Tests] " + log.ToString().Split('\n')[0]);
            }

            static void Append(ITestResultAdaptor result, StringBuilder log)
            {
                if (!result.HasChildren)
                {
                    log.AppendLine($"{result.TestStatus}  {result.FullName}  ({result.Duration:0.0}s)");
                    if (result.TestStatus == TestStatus.Failed) log.AppendLine("    " + result.Message);
                    return;
                }
                foreach (var child in result.Children) Append(child, log);
            }
        }
    }
}

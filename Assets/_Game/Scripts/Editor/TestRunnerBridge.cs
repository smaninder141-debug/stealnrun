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
    /// </summary>
    public static class TestRunnerBridge
    {
        public const string ResultPath = "Temp/test-results.txt";

        [MenuItem("Steal and Run/Tests/Run EditMode")]
        public static void RunEditMode() => Run(TestMode.EditMode, "StealAndRun.Tests.EditMode");

        [MenuItem("Steal and Run/Tests/Run PlayMode")]
        public static void RunPlayMode() => Run(TestMode.PlayMode, "StealAndRun.Tests.PlayMode");

        static void Run(TestMode mode, string assembly)
        {
            File.WriteAllText(ResultPath, "RUNNING\n");
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new Callbacks());
            api.Execute(new ExecutionSettings(new Filter { testMode = mode, assemblyNames = new[] { assembly } }));
        }

        sealed class Callbacks : ICallbacks
        {
            readonly StringBuilder _log = new StringBuilder();

            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }

            public void TestFinished(ITestResultAdaptor result)
            {
                if (result.HasChildren) return;
                _log.AppendLine($"{result.TestStatus}  {result.FullName}");
                if (result.TestStatus == TestStatus.Failed) _log.AppendLine("    " + result.Message);
            }

            public void RunFinished(ITestResultAdaptor result)
            {
                string summary = $"FINISHED status={result.TestStatus} passed={result.PassCount} " +
                                 $"failed={result.FailCount} skipped={result.SkipCount}";
                File.WriteAllText(ResultPath, summary + "\n" + _log);
                Debug.Log("[Tests] " + summary);
            }
        }
    }
}

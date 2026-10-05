using System;
using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Runs EditMode/PlayMode tests for the AgentBridge and writes NUnit XML plus a one-line summary to
    /// Temp/AgentBridge/tests/. Callbacks are re-registered after every domain reload so PlayMode runs report back.
    /// </summary>
    [InitializeOnLoad]
    public static class AgentBridgeTests
    {
        private static readonly string Dir = Path.GetFullPath("Temp/AgentBridge/tests");
        private const string PendingRunKey = "SubGame.AgentBridge.PendingRun";

        static AgentBridgeTests()
        {
            TestRunnerApi.RegisterTestCallback(new Callbacks());
        }

        public static string Run(string mode, string filter)
        {
            Directory.CreateDirectory(Dir);
            string runId = "run_" + DateTime.Now.ToString("HHmmss_fff");
            SessionState.SetString(PendingRunKey, runId);

            var testMode = mode == "PlayMode" ? TestMode.PlayMode : TestMode.EditMode;
            var f = new Filter { testMode = testMode };
            if (!string.IsNullOrEmpty(filter)) f.groupNames = new[] { filter };

            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.Execute(new ExecutionSettings(f));
            return runId;
        }

        private class Callbacks : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun)
            {
            }

            public void RunFinished(ITestResultAdaptor result)
            {
                string runId = SessionState.GetString(PendingRunKey, "run_unknown");
                Directory.CreateDirectory(Dir);
                TestRunnerApi.SaveResultToFile(result, Path.Combine(Dir, runId + ".xml"));
                File.WriteAllText(Path.Combine(Dir, runId + ".summary.txt"),
                    $"{result.ResultState} passed={result.PassCount} failed={result.FailCount} skipped={result.SkipCount} inconclusive={result.InconclusiveCount} duration={result.Duration:F2}s");
            }

            public void TestStarted(ITestAdaptor test)
            {
            }

            public void TestFinished(ITestResultAdaptor result)
            {
            }
        }
    }
}

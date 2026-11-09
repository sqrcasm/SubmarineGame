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

        /// <summary>
        /// Clears test runs the Test Framework still holds as running. A PlayMode run whose cleanup is interrupted (play
        /// mode entered a few seconds after its results were written) stays "running", and the framework resumes it after
        /// every domain reload: its first test starts again whenever play mode starts (seen 2026-10-25).
        /// </summary>
        public static string CancelStuckRuns()
        {
            Type holderType = typeof(TestRunnerApi).Assembly.GetType("UnityEditor.TestTools.TestRunner.TestRun.TestJobDataHolder");
            object holder = holderType?.BaseType?.GetProperty("instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
            if (!(holderType?.GetField("TestRuns")?.GetValue(holder) is System.Collections.IList runs)) return "no test job holder";
            int cancelled = 0, cleared = 0;
            for (int i = runs.Count - 1; i >= 0; i--)
            {
                object run = runs[i];
                string guid = run.GetType().GetField("guid")?.GetValue(run) as string;
                if (guid != null && TestRunnerApi.CancelTestRun(guid))
                {
                    cancelled++;
                    continue;
                }

                runs.RemoveAt(i);
                cleared++;
            }

            SessionState.EraseString(PendingRunKey);
            // The framework's PlayMode runner starts play mode in its own init-test scene; a run cut short can leave that as
            // the play mode start scene, and then every play session boots the test controller and its first test.
            SceneAsset start = UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene;
            string startScene = start != null ? AssetDatabase.GetAssetPath(start) : "none";
            if (start != null) UnityEditor.SceneManagement.EditorSceneManager.playModeStartScene = null;
            // ...or leave its init-test scene (with the "Code-based tests runner" in it) as the open scene, which plays
            // the tests again on every play: reopen the game's first scene.
            // By name, not an empty path: an untitled scene of someone's would be discarded without a prompt (pass 2, R2-6).
            UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            string active = string.IsNullOrEmpty(scene.path) ? scene.name : scene.path;
            string reopened = "kept";
            if (scene.name.StartsWith("InitTestScene") && EditorBuildSettings.scenes.Length > 0 && !EditorApplication.isPlaying)
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path, UnityEditor.SceneManagement.OpenSceneMode.Single);
                reopened = "reopened " + EditorBuildSettings.scenes[0].path;
            }

            return $"test runs: {cancelled} cancelled, {cleared} cleared; play mode start scene was {startScene}; active scene {active}: {reopened}";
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

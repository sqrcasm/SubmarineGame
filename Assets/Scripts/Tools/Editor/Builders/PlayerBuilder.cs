using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Windows 64-bit player of the station scene (Builds/Win64). Frame timing stats are enabled so PerfCapture can
    /// read GPU times. Batch: -executeMethod SubGame.EditorTools.PlayerBuilder.BuildBatch [-development]
    /// </summary>
    public static class PlayerBuilder
    {
        public const string Output = "Builds/Win64/SubmarineGame.exe";

        [MenuItem("SubGame/Build Windows Player")]
        public static string Build() => Build(true);

        public static string Build(bool development)
        {
            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.runInBackground = true;
            var options = new BuildPlayerOptions
            {
                scenes = new[] { SceneBuilder.ScenePath },
                locationPathName = Output,
                target = BuildTarget.StandaloneWindows64,
                options = development ? BuildOptions.Development : BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary s = report.summary;
            string msg = $"player build {s.result}: {s.totalSize / (1024 * 1024)} MB in {s.totalTime.TotalSeconds:0}s, errors {s.totalErrors}, warnings {s.totalWarnings}";
            BuildUtil.Log(msg);
            if (s.result != BuildResult.Succeeded) throw new Exception(msg);
            return msg;
        }

        public static void BuildBatch()
        {
            try
            {
                Build(Array.IndexOf(Environment.GetCommandLineArgs(), "-release") < 0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}

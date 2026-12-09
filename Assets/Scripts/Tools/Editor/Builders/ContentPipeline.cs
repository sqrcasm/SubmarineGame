using System;
using UnityEditor;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// One-shot rebuild of all generated content, in dependency order. Safe to re-run: assets are refreshed in place
    /// (GUIDs kept) and the station scene is regenerated. Batch: -executeMethod SubGame.EditorTools.ContentPipeline.BuildAllBatch
    /// </summary>
    public static class ContentPipeline
    {
        [MenuItem("SubGame/Build All Content")]
        public static string BuildAll()
        {
            double t0 = EditorApplication.timeSinceStartup;
            ProjectSetup.Run();
            DataAssetBuilder.Build();
            DiverImportSetup.Setup();
            AnimatorBuilder.Build();
            FontBuilder.Build();
            UiAssetBuilder.Build();
            ManualBuilder.Build();
            LookBuilder.Build();
            FxBuilder.Build();
            UnderwaterSetup.Build();
            MixerBuilder.Build();
            PrefabBuilder.BuildAll();
            SceneBuilder.Build();
            AssetDatabase.SaveAssets();
            string msg = $"content built in {EditorApplication.timeSinceStartup - t0:0.0}s";
            BuildUtil.Log(msg);
            return msg;
        }

        public static void BuildAllBatch()
        {
            try
            {
                BuildAll();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}

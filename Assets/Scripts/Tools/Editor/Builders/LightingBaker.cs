using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Bakes the station scene: lightmaps (baked hangar lamps), Adaptive Probe Volume, baked reflection probes, then
    /// occlusion culling. Batch: -executeMethod SubGame.EditorTools.LightingBaker.BakeBatch
    /// </summary>
    public static class LightingBaker
    {
        [MenuItem("SubGame/Bake Station Lighting")]
        public static string Bake()
        {
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            double t0 = EditorApplication.timeSinceStartup;
            bool ok = Lightmapping.Bake();
            double t1 = EditorApplication.timeSinceStartup;
            if (!ok) throw new Exception("Lightmapping.Bake failed");

            StaticOcclusionCulling.smallestOccluder = 1.5f;
            StaticOcclusionCulling.smallestHole = 0.2f;
            StaticOcclusionCulling.backfaceThreshold = 100f;
            StaticOcclusionCulling.Compute();
            double t2 = EditorApplication.timeSinceStartup;

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            LightmapData[] maps = LightmapSettings.lightmaps;
            string msg = $"bake: lighting {t1 - t0:0.0}s ({maps.Length} lightmaps"
                         + (maps.Length > 0 && maps[0].lightmapColor != null ? $", {maps[0].lightmapColor.width}px" : "")
                         + $"), occlusion {t2 - t1:0.0}s, {OcclusionDataBytes()} bytes of occlusion data";
            BuildUtil.Log(msg);
            return msg;
        }

        // StaticOcclusionCulling.umbraDataSize reports 0 in Unity 6.5 even after a successful bake, so read the size of the
        // scene's OcclusionCullingData asset instead.
        private static long OcclusionDataBytes()
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(SceneBuilder.ScenePath) ?? "Assets",
                System.IO.Path.GetFileNameWithoutExtension(SceneBuilder.ScenePath), "OcclusionCullingData.asset");
            return System.IO.File.Exists(path) ? new System.IO.FileInfo(path).Length : 0;
        }

        public static void BakeBatch()
        {
            try
            {
                Bake();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}

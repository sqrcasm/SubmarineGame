using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>Imports the generated Shader Graphs and logs every compile error/warning (batch-friendly).</summary>
    public static class ShaderCheck
    {
        public static readonly string[] Graphs =
        {
            "Assets/Shaders/SG_WaterSurface.shadergraph",
            "Assets/Shaders/SG_LightShaft.shadergraph",
            "Assets/Shaders/SG_SonarScreen.shadergraph",
            "Assets/Shaders/SG_Bioluminescence.shadergraph",
            "Assets/Shaders/SG_WaterlineOverlay.shadergraph",
        };

        public static string Run()
        {
            int errors = 0;
            foreach (string path in Graphs)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (shader == null)
                {
                    BuildUtil.Log($"shader {path}: FAILED TO IMPORT");
                    errors++;
                    continue;
                }

                ShaderMessage[] messages = ShaderUtil.GetShaderMessages(shader);
                bool hasError = ShaderUtil.ShaderHasError(shader);
                BuildUtil.Log($"shader {shader.name}: error={hasError} messages={messages.Length} passes={shader.passCount}");
                foreach (ShaderMessage m in messages.Take(12))
                {
                    BuildUtil.Log($"   [{m.severity}] {m.message} ({m.file}:{m.line}) {m.platform}");
                }

                if (hasError) errors++;
            }

            return errors == 0 ? "shaders ok" : errors + " shader(s) with errors";
        }

        public static void RunBatch()
        {
            string result = Run();
            BuildUtil.Log(result);
        }
    }
}

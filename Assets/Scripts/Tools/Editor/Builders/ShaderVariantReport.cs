using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Build-time report on the URP Lit forward-pass fragment variants that survive stripping. It logs the total, and
    /// for each keyword, how many variants carry it. A keyword found in about half the variants doubles the count, so
    /// that is where the quality tiers' settings should be aligned. It runs after URP's own stripping and only reads.
    /// </summary>
    internal class ShaderVariantReport : IPreprocessShaders, IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private static readonly Dictionary<string, int> KeywordCounts = new Dictionary<string, int>();
        private static int total;

        public int callbackOrder => int.MaxValue;

        public void OnPreprocessBuild(BuildReport report)
        {
            KeywordCounts.Clear();
            total = 0;
        }

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (shader.name != "Universal Render Pipeline/Lit" || snippet.passName != "ForwardLit" || snippet.shaderType != ShaderType.Fragment)
                return;
            foreach (ShaderCompilerData d in data)
            {
                total++;
                foreach (ShaderKeyword k in d.shaderKeywordSet.GetShaderKeywords())
                {
                    string name = k.name;
                    KeywordCounts[name] = KeywordCounts.TryGetValue(name, out int c) ? c + 1 : 1;
                }
            }
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"[AGENT] Lit ForwardLit fragment variants kept: {total}");
            foreach (KeyValuePair<string, int> kv in KeywordCounts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key))
                sb.AppendLine($"[AGENT]   {kv.Key}: {kv.Value}");
            Debug.Log(sb.ToString());
        }
    }
}

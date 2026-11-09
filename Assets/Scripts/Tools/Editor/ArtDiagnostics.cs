using System.Text;
using UnityEditor;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>Batch-mode inspection helpers. Output lines start with [AGENT] so the automation can grep them.</summary>
    public static class ArtDiagnostics
    {
        public static void Log(string message) => Debug.Log("[AGENT] " + message);

        /// <summary>Reimport one model and print renderers, materials, bounds and triangle counts.</summary>
        public static string ReportModel(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) return "not found: " + path;
            var sb = new StringBuilder();
            sb.Append("model ").Append(path).Append('\n');
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                int tris = mf && mf.sharedMesh ? mf.sharedMesh.triangles.Length / 3 : 0;
                sb.Append($"  renderer {r.name} pos={r.transform.localPosition} rot={r.transform.localEulerAngles} scale={r.transform.localScale} tris={tris} bounds={r.bounds.center}/{r.bounds.size}\n");
                foreach (var m in r.sharedMaterials)
                    sb.Append("     mat ").Append(m ? m.name + " (" + AssetDatabase.GetAssetPath(m) + ")" : "null").Append('\n');
            }

            foreach (var c in go.GetComponentsInChildren<Collider>(true))
                sb.Append("  collider ").Append(c.name).Append(' ').Append(c.GetType().Name).Append('\n');
            Log(sb.ToString());
            return sb.ToString();
        }

        public static void BuildMaterialsAndReport()
        {
            Log(MaterialLibraryBuilder.BuildAll());
            ReportModel("Assets/Art/_Test/SM_SmokeTest.fbx");
        }
    }
}

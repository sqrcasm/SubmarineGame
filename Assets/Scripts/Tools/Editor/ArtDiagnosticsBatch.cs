using UnityEditor;
using UnityEngine;

namespace SubGame.EditorTools
{
    public static class ArtDiagnosticsBatch
    {
        public static void ReportTransforms()
        {
            foreach (string path in new[] { "Assets/Art/_Test/SM_HierBake.fbx", "Assets/Art/_Test/SM_HierNoBake.fbx" })
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                importer.bakeAxisConversion = path.Contains("NoBake");
                importer.SaveAndReimport();
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                {
                    var r = t.GetComponent<Renderer>();
                    string b = r ? $" worldBounds={r.bounds.center.ToString("F2")}/{r.bounds.size.ToString("F2")}" : "";
                    ArtDiagnostics.Log($"{path} :: {t.name} worldPos={t.position.ToString("F2")} worldEuler={t.eulerAngles.ToString("F1")}{b}");
                }
            }
        }
    }
}

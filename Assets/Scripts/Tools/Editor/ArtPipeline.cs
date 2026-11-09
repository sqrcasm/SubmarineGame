using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>Batch entry points that bring freshly generated Blender art into the project in the right order.</summary>
    public static class ArtPipeline
    {
        private static readonly string[] ModelRoots = { "Assets/Art/Kit", "Assets/Art/Props", "Assets/Art/Submarine/Explorer", "Assets/Art/Environment", "Assets/Art/Characters/Diver",
                                                         "Assets/Art/Chapel" };

        /// <summary>Materials first (the import postprocessor remaps by name), then force-reimport every generated model.</summary>
        public static void ImportAll()
        {
            AssetDatabase.Refresh();
            ArtDiagnostics.Log(MaterialLibraryBuilder.BuildAll());
            string[] roots = ModelRoots.Where(AssetDatabase.IsValidFolder).ToArray();
            string[] guids = AssetDatabase.FindAssets("t:Model", roots);
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string guid in guids)
                    AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(guid), ImportAssetOptions.ForceUpdate);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            ArtDiagnostics.Log($"reimported {guids.Length} models");
            ReportHierarchy("Assets/Art/Submarine/Explorer/SM_Sub_Explorer.fbx");
        }

        public static void ReportHierarchy(string path)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null)
            {
                ArtDiagnostics.Log("missing " + path);
                return;
            }

            var sb = new StringBuilder();
            Walk(go.transform, 0, sb);
            ArtDiagnostics.Log("hierarchy " + path + "\n" + sb);
        }

        private static void Walk(Transform t, int depth, StringBuilder sb)
        {
            sb.Append(new string(' ', depth * 2)).Append(t.name);
            var mf = t.GetComponent<MeshFilter>();
            if (mf && mf.sharedMesh) sb.Append($" tris={mf.sharedMesh.triangles.Length / 3}");
            var r = t.GetComponent<Renderer>();
            if (r) sb.Append(" mats=").Append(string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "null")));
            if (t.GetComponent<LODGroup>()) sb.Append(" [LODGroup]");
            if (t.GetComponent<MeshCollider>()) sb.Append(" [MeshCollider]");
            if (depth > 0 && (t.localPosition != Vector3.zero || t.localRotation != Quaternion.identity))
                sb.Append($" pos={t.localPosition.ToString("F2")} rot={t.localEulerAngles.ToString("F0")}");
            sb.Append('\n');
            if (depth < 3)
                foreach (Transform c in t) Walk(c, depth + 1, sb);
        }
    }
}

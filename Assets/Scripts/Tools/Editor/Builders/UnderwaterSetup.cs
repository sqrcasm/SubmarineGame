using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Playtest pass D1: the underwater volume (WaterTechDecision.md). Creates the SubGame/UnderwaterVolume material and
    /// adds its two passes to every tier's renderer as URP Full Screen Pass features, before transparents, depth only
    /// (no colour copy): "Underwater Absorb" multiplies the scene by the per-channel transmittance, then "Underwater
    /// Inscatter" adds the in-scatter and the Snell's window. Re-running updates them in place.
    /// </summary>
    public static class UnderwaterSetup
    {
        public const string MaterialPath = "Assets/Art/Materials/FX/M_FX_UnderwaterVolume.mat";
        private static readonly string[] Renderers =
        {
            "Assets/Settings/Rendering/URP_Low_Renderer.asset",
            "Assets/Settings/Rendering/URP_Medium_Renderer.asset",
            "Assets/Settings/Rendering/URP_High_Renderer.asset",
        };

        [MenuItem("SubGame/Build/Underwater Volume")]
        public static string Build()
        {
            Shader shader = Shader.Find("SubGame/UnderwaterVolume");
            if (shader == null)
            {
                Debug.LogError("[AGENT] SubGame/UnderwaterVolume shader missing");
                return "shader missing";
            }

            BuildUtil.EnsureFolder("Assets/Art/Materials/FX");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = "M_FX_UnderwaterVolume" };
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }

            mat.shader = shader;
            EditorUtility.SetDirty(mat);

            int added = 0;
            foreach (string path in Renderers)
            {
                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (data == null) continue;
                added += Ensure(data, "Underwater Absorb", mat, 0);
                added += Ensure(data, "Underwater Inscatter", mat, 1);
            }

            AssetDatabase.SaveAssets();
            string msg = $"underwater volume: material + features ({added} added) on {Renderers.Length} renderers";
            BuildUtil.Log(msg);
            return msg;
        }

        private static int Ensure(UniversalRendererData data, string name, Material mat, int pass)
        {
            FullScreenPassRendererFeature feature = null;
            foreach (ScriptableRendererFeature f in data.rendererFeatures)
            {
                if (f is FullScreenPassRendererFeature fs && f.name == name) feature = fs;
            }

            int added = 0;
            if (feature == null)
            {
                feature = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
                feature.name = name;
                AssetDatabase.AddObjectToAsset(feature, data);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);
                var so = new SerializedObject(data);
                SerializedProperty list = so.FindProperty("m_RendererFeatures");
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
                SerializedProperty map = so.FindProperty("m_RendererFeatureMap");
                map.arraySize++;
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
                so.ApplyModifiedPropertiesWithoutUndo();
                added = 1;
            }

            feature.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingTransparents;
            feature.requirements = ScriptableRenderPassInput.Depth;
            feature.fetchColorBuffer = false;
            feature.bindDepthStencilAttachment = false;
            feature.passMaterial = mat;
            feature.passIndex = pass;
            feature.SetActive(true);
            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(data);
            return added;
        }
    }
}

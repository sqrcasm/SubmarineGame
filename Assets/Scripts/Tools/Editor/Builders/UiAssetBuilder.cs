using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Playtest pass C: the runtime UI assets outside the main UIDocument. The CRT screen material (SubGame/CrtScreen),
    /// the thermal-paper material for receipts, and the UiRuntimeAssets holder in Resources that the CRT and receipt
    /// panels read (theme + materials), so builds keep the CRT shader.
    /// </summary>
    public static class UiAssetBuilder
    {
        public const string CrtMaterialPath = "Assets/Resources/Materials/M_CrtScreen.mat";
        public const string ReceiptMaterialPath = "Assets/Resources/Materials/M_Receipt.mat";
        public const string HolderPath = "Assets/Resources/UiRuntimeAssets.asset";

        [MenuItem("SubGame/Build/UI Runtime Assets")]
        public static string Build()
        {
            BuildUtil.EnsureFolder("Assets/Resources/Materials");
            var crtShader = Shader.Find("SubGame/CrtScreen");
            if (crtShader == null)
            {
                Debug.LogError("[AGENT] SubGame/CrtScreen shader missing");
                return "crt shader missing";
            }

            Material crt = AssetDatabase.LoadAssetAtPath<Material>(CrtMaterialPath);
            if (crt == null)
            {
                crt = new Material(crtShader);
                AssetDatabase.CreateAsset(crt, CrtMaterialPath);
            }

            crt.shader = crtShader;
            crt.SetFloat("_Brightness", 1.7f);
            crt.SetColor("_Black", new Color(0.018f, 0.024f, 0.024f, 1f));
            EditorUtility.SetDirty(crt);

            Material receipt = AssetDatabase.LoadAssetAtPath<Material>(ReceiptMaterialPath);
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (receipt == null)
            {
                receipt = new Material(lit);
                AssetDatabase.CreateAsset(receipt, ReceiptMaterialPath);
            }

            receipt.shader = lit;
            receipt.SetColor("_BaseColor", Color.white);
            receipt.SetFloat("_Smoothness", 0.22f);
            receipt.SetFloat("_Metallic", 0f);
            receipt.SetFloat("_Cull", 0f);   // both faces: the slip curls and swings
            EditorUtility.SetDirty(receipt);

            var holder = BuildUtil.LoadOrCreate<UiRuntimeAssets>(HolderPath);
            holder.theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>("Assets/UI/SubGameTheme.tss");
            holder.crtMaterial = crt;
            holder.receiptMaterial = receipt;
            EditorUtility.SetDirty(holder);
            AssetDatabase.SaveAssets();
            string msg = $"ui runtime assets: theme={(holder.theme != null)} crt={crt.shader.name} receipt={receipt.shader.name}";
            BuildUtil.Log(msg);
            return msg;
        }
    }
}

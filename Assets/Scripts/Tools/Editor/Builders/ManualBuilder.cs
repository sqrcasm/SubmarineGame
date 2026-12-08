using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;

namespace SubGame.EditorTools
{
    /// <summary>
    /// The diver's manual (D-157): imports the book art make_manual.py draws (Assets/UI/Manual) and the plates
    /// build_manual_plates.py inks (Assets/UI/Manual/Plates) as UI textures, and fills the ManualAssets holder in
    /// Resources with them, the page rectangles from T_Manual_Book.layout.json, EB Garamond (FontBuilder) and the
    /// controls asset. Run after FontBuilder.
    /// </summary>
    public static class ManualBuilder
    {
        public const string Folder = "Assets/UI/Manual";
        public const string PlateFolder = Folder + "/Plates";
        public const string HolderPath = "Assets/Resources/ManualAssets.asset";
        public const string ControlsPath = "Assets/Settings/Input/SubGameControls.inputactions";

        [System.Serializable]
        private class Layout
        {
            public float[] canvas, cover, pageLeft, pageRight, outer;
            public float gutter;
        }

        [MenuItem("SubGame/Build/Manual")]
        public static string Build()
        {
            int reimported = ConfigureImports();
            var holder = BuildUtil.LoadOrCreate<ManualAssets>(HolderPath);
            holder.book = Tex("T_Manual_Book");
            holder.leafLeft = Tex("T_Manual_LeafLeft");
            holder.leafRight = Tex("T_Manual_LeafRight");
            holder.vignette = Tex("T_Manual_Vignette");
            holder.divider = Tex("T_Manual_Divider");
            holder.plates = Directory.Exists(PlateFolder)
                ? AssetDatabase.FindAssets("t:Texture2D", new[] { PlateFolder }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p)
                    .Select(AssetDatabase.LoadAssetAtPath<Texture2D>).Where(t => t != null).ToArray()
                : new Texture2D[0];
            string layoutPath = Folder + "/T_Manual_Book.layout.json";
            if (File.Exists(layoutPath))
            {
                Layout l = JsonUtility.FromJson<Layout>(File.ReadAllText(layoutPath));
                holder.canvas = new Vector2(l.canvas[0], l.canvas[1]);
                holder.pageLeft = Rect.MinMaxRect(l.pageLeft[0], l.pageLeft[1], l.pageLeft[2], l.pageLeft[3]);
                holder.pageRight = Rect.MinMaxRect(l.pageRight[0], l.pageRight[1], l.pageRight[2], l.pageRight[3]);
            }
            else
            {
                Debug.LogError("[AGENT] manual layout missing: run Art/BlenderSource/scripts/make_manual.py");
            }

            holder.serif = AssetDatabase.LoadAssetAtPath<FontAsset>(FontBuilder.AssetFolder + "/EBGaramond-Regular SDF.asset");
            holder.serifBold = AssetDatabase.LoadAssetAtPath<FontAsset>(FontBuilder.AssetFolder + "/EBGaramond-Bold SDF.asset");
            holder.controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
            EditorUtility.SetDirty(holder);
            AssetDatabase.SaveAssets();
            string missing = string.Join(", ", new[]
            {
                holder.book == null ? "book" : null, holder.leafLeft == null ? "leaves" : null, holder.serif == null ? "EB Garamond" : null,
                holder.controls == null ? "controls" : null,
            }.Where(s => s != null));
            string msg = $"manual: {holder.plates.Length} plates, canvas {holder.canvas.x}x{holder.canvas.y}, {reimported} textures reimported"
                         + (missing.Length > 0 ? ", MISSING " + missing : string.Empty);
            if (missing.Length > 0) Debug.LogError("[AGENT] " + msg);
            else BuildUtil.Log(msg);
            return msg;
        }

        private static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/" + name + ".png");

        /// <summary>UI textures at full size (the book is drawn at up to 4K), sRGB with real alpha, mipmapped so the
        /// art stays clean when a smaller screen draws it at half size or less.</summary>
        private static int ConfigureImports()
        {
            int count = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                bool same = ti.textureType == TextureImporterType.Default && ti.sRGBTexture && ti.alphaIsTransparency && ti.mipmapEnabled
                            && ti.wrapMode == TextureWrapMode.Clamp && ti.filterMode == FilterMode.Trilinear && ti.npotScale == TextureImporterNPOTScale.None
                            && ti.maxTextureSize == 4096 && ti.textureCompression == TextureImporterCompression.CompressedHQ && !ti.isReadable;
                if (same) continue;
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Trilinear;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.maxTextureSize = 4096;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.isReadable = false;
                ti.SaveAndReimport();
                count++;
            }

            return count;
        }
    }
}

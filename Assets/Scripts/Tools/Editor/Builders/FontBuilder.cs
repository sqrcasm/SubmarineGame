using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Playtest pass C (C2): imports Barlow Condensed and VT323 (SIL OFL 1.1, google/fonts) from Art/FontSource into
    /// Assets/UI/Fonts and builds dynamic SDF font assets in Resources/Fonts, pre-populated with the printable ASCII set plus
    /// the few symbols the UI uses (the advanced text generator needs dynamic assets). The diver's manual (D-157) adds EB
    /// Garamond, regular and bold (SIL OFL 1.1, the EB Garamond Project Authors), set in its pages; Art/FontSource has the
    /// WOFF2 originals and woff2_to_ttf.cjs, which unpacked them to the TTFs used here.
    /// </summary>
    public static class FontBuilder
    {
        public const string FontFolder = "Assets/UI/Fonts";
        public const string AssetFolder = "Assets/Resources/Fonts";
        private const string Source = "Art/FontSource";

        private static readonly (string source, string file, string asset)[] Fonts =
        {
            ("barlowcondensed_BarlowCondensed-Medium.ttf", "BarlowCondensed-Medium.ttf", "BarlowCondensed-Medium SDF"),
            ("barlowcondensed_BarlowCondensed-SemiBold.ttf", "BarlowCondensed-SemiBold.ttf", "BarlowCondensed-SemiBold SDF"),
            ("barlowcondensed_BarlowCondensed-Bold.ttf", "BarlowCondensed-Bold.ttf", "BarlowCondensed-Bold SDF"),
            ("vt323_VT323-Regular.ttf", "VT323-Regular.ttf", "VT323 SDF"),
            ("ebgaramond_EBGaramond-Regular.ttf", "EBGaramond-Regular.ttf", "EBGaramond-Regular SDF"),
            ("ebgaramond_EBGaramond-Bold.ttf", "EBGaramond-Bold.ttf", "EBGaramond-Bold SDF"),
        };

        [MenuItem("SubGame/Build/Fonts")]
        public static string Build()
        {
            Directory.CreateDirectory(FontFolder);
            Directory.CreateDirectory(AssetFolder);
            foreach (string lic in new[] { "barlowcondensed_OFL.txt", "vt323_OFL.txt", "ebgaramond_OFL.txt" })
            {
                string src = Path.Combine(Source, lic);
                if (File.Exists(src)) File.Copy(src, Path.Combine(FontFolder, lic.Replace("_OFL", "-OFL")), true);
            }

            string chars = "";
            for (int c = 32; c < 127; c++) chars += (char)c;
            chars += "°·×—–’‘“”…▲▼►◄■□";
            int built = 0;
            foreach ((string source, string file, string asset) in Fonts)
            {
                string src = Path.Combine(Source, source);
                string dst = Path.Combine(FontFolder, file);
                if (!File.Exists(dst) && File.Exists(src)) File.Copy(src, dst, true);
            }

            AssetDatabase.Refresh();
            foreach ((string source, string file, string asset) in Fonts)
            {
                var font = AssetDatabase.LoadAssetAtPath<Font>(Path.Combine(FontFolder, file).Replace('\\', '/'));
                if (font == null)
                {
                    Debug.LogError("[AGENT] font missing: " + file);
                    continue;
                }

                string path = Path.Combine(AssetFolder, asset + ".asset").Replace('\\', '/');
                // Built once: rebuilding would give the asset a new GUID on every pipeline run.
                if (AssetDatabase.LoadAssetAtPath<FontAsset>(path) != null)
                {
                    built++;
                    continue;
                }

                bool pixel = file.StartsWith("VT323");
                FontAsset fa = FontAsset.CreateFontAsset(font, pixel ? 64 : 72, 8, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, false);
                fa.name = asset;
                // Dynamic (with the source font kept): Unity 6's advanced text generator cannot render static font
                // assets. The printable set is pre-populated so normal text never waits on the atlas.
                fa.TryAddCharacters(chars, out string missing);
                AssetDatabase.CreateAsset(fa, path);
                foreach (Texture2D tex in fa.atlasTextures)
                {
                    if (tex == null) continue;
                    tex.name = asset + " Atlas";
                    AssetDatabase.AddObjectToAsset(tex, fa);
                }

                if (fa.material != null)
                {
                    fa.material.name = asset + " Material";
                    AssetDatabase.AddObjectToAsset(fa.material, fa);
                }

                EditorUtility.SetDirty(fa);
                built++;
                if (!string.IsNullOrEmpty(missing)) Debug.Log($"[AGENT] font {asset}: no glyphs for '{missing}'");
            }

            AssetDatabase.SaveAssets();
            string msg = $"fonts: {built} SDF assets in {AssetFolder}";
            BuildUtil.Log(msg);
            return msg;
        }
    }
}

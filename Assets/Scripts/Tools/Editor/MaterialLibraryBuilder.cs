using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor.Rendering.Universal.ShaderGUI;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Creates/updates the shared URP Lit material library (Assets/Art/Materials) from the procedural textures, and
    /// enforces texture import settings (sRGB only for color, BC5 normals, 2K cap, mipmaps). Idempotent.
    /// </summary>
    public static class MaterialLibraryBuilder
    {
        private const string TexRoot = "Assets/Art/Textures";

        private struct LitSpec
        {
            public string Name;
            public string BaseMap;
            public string NormalMap;
            public string MaskMap;
            public Color Tint;
            public float NormalScale;
            public float Smoothness;
        }

        private static LitSpec Lit(string name, string set, float normalScale = 1f, Color? tint = null, string bc = null, string n = null, string mask = null,
                                   float smoothness = 1f)
        {
            return new LitSpec
            {
                Name = name,
                BaseMap = bc ?? set + "_BC",
                NormalMap = n ?? set + "_N",
                MaskMap = mask ?? set + "_MAS",
                Tint = tint ?? Color.white,
                NormalScale = normalScale,
                Smoothness = smoothness   // multiplies the mask's smoothness (URP Lit)
            };
        }

        private static IEnumerable<LitSpec> LitMaterials()
        {
            yield return Lit("M_Kit_IronPlate", "Kit/T_Kit_IronPlate");
            // Aged rather than polished: at 0.70 smoothness on a fully metallic map every bevel caught the lamps as a
            // hot spot (the cockpit console glare).
            yield return Lit("M_Kit_Brass", "Kit/T_Kit_Brass", smoothness: 0.8f);
            yield return Lit("M_Kit_Verdigris", "Kit/T_Kit_Verdigris");
            yield return Lit("M_Kit_Grate", "Kit/T_Kit_Grate");
            yield return Lit("M_Kit_TreadPlate", "Kit/T_Kit_TreadPlate");
            yield return Lit("M_Kit_Hazard", "Kit/T_Kit_Hazard");
            yield return Lit("M_Kit_Wood", "Kit/T_Kit_Wood");
            yield return Lit("M_Kit_Rubber", "Kit/T_Kit_Rubber");
            yield return Lit("M_Kit_Leather", "Kit/T_Kit_Leather");
            foreach (string c in new[] { "Green", "Ochre", "Red", "Cream", "Black" })
                yield return Lit("M_Kit_Paint" + c, null, 1f, null, $"Kit/T_Kit_Paint{c}_BC", "Kit/T_Kit_Paint_N", "Kit/T_Kit_Paint_MAS");
            yield return Lit("M_Env_Rock", "Environment/T_Env_Rock", 1.2f);
            yield return Lit("M_Env_Silt", "Environment/T_Env_Silt", 0.8f);
            yield return Lit("M_Prop_Signs", "Props/T_Prop_Signs");
            yield return Lit("M_Prop_Notices", "Props/T_Prop_Notices");
        }

        public static string BuildAll()
        {
            ConfigureTextureImports();
            Directory.CreateDirectory(ArtImportPostprocessor.MaterialFolder);
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            int count = 0;
            foreach (LitSpec spec in LitMaterials())
            {
                Material m = GetOrCreate(spec.Name, lit);
                m.SetFloat("_WorkflowMode", 1f);
                m.SetTexture("_BaseMap", LoadTex(spec.BaseMap));
                m.SetColor("_BaseColor", spec.Tint);
                Texture2D normal = LoadTex(spec.NormalMap);
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", spec.NormalScale);
                Texture2D mask = LoadTex(spec.MaskMap);
                m.SetTexture("_MetallicGlossMap", mask);
                m.SetTexture("_OcclusionMap", mask);
                m.SetFloat("_OcclusionStrength", 1f);
                m.SetFloat("_Smoothness", spec.Smoothness);
                m.SetFloat("_SmoothnessTextureChannel", 0f);
                SetKeyword(m, "_NORMALMAP", normal != null);
                SetKeyword(m, "_METALLICSPECGLOSSMAP", mask != null);
                SetKeyword(m, "_OCCLUSIONMAP", mask != null);
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                count++;
            }

            // Flat / special materials.
            // Glass is a cheap transparent (no refraction / opaque texture): portholes and the dome look out into the sea.
            Material glass = GetOrCreate("M_Kit_Glass", lit);
            glass.SetColor("_BaseColor", new Color(0.05f, 0.11f, 0.12f, 0.22f));
            glass.SetFloat("_Metallic", 0f);
            glass.SetFloat("_Smoothness", 0.95f);
            glass.SetTexture("_MetallicGlossMap", null);
            glass.SetFloat("_Surface", 1f);
            glass.SetFloat("_Blend", 0f);
            glass.SetFloat("_Cull", 0f);
            BaseShaderGUI.SetMaterialKeywords(glass, LitGUI.SetMaterialKeywords);
            glass.enableInstancing = true;

            Emissive(lit, "M_Emit_Tungsten", new Color(1f, 0.62f, 0.32f), 6f);
            Emissive(lit, "M_Emit_Teal", new Color(0.27f, 0.84f, 0.78f), 3f);
            Emissive(lit, "M_Emit_Red", new Color(1f, 0.2f, 0.12f), 4f);
            Emissive(lit, "M_Emit_Amber", new Color(1f, 0.68f, 0.38f), 2.2f);
            Emissive(lit, "M_Sub_HeadlightLens", new Color(1f, 0.95f, 0.86f), 8f, bakedGI: false);
            Emissive(lit, "M_Sub_HeadlightLens_Off", new Color(0.35f, 0.33f, 0.3f), 0.05f, bakedGI: false);
            Emissive(lit, "M_Sub_NavRed", new Color(1f, 0.12f, 0.06f), 5f, bakedGI: false);
            Emissive(lit, "M_Sub_NavGreen", new Color(0.12f, 1f, 0.35f), 5f, bakedGI: false);

            // The sub hull reuses the riveted plate maps at a larger UV scale (authored in Blender), a touch warmer.
            Material hull = GetOrCreate("M_Sub_Hull", lit);
            hull.CopyPropertiesFromMaterial(AssetDatabase.LoadAssetAtPath<Material>($"{ArtImportPostprocessor.MaterialFolder}/M_Kit_IronPlate.mat"));
            hull.SetColor("_BaseColor", new Color(1f, 0.93f, 0.86f));
            hull.enableInstancing = true;

            Material chart = GetOrCreate("M_Prop_Chart", lit);
            chart.SetTexture("_BaseMap", LoadTex("Props/T_Prop_Chart_BC"));
            chart.SetColor("_BaseColor", Color.white);
            chart.SetFloat("_Smoothness", 0.18f);
            chart.SetFloat("_Metallic", 0f);
            chart.enableInstancing = true;

            Material black = GetOrCreate("M_Black", lit);
            black.SetColor("_BaseColor", new Color(0.015f, 0.014f, 0.013f));
            black.SetFloat("_Smoothness", 0.3f);
            black.enableInstancing = true;

            // Printed dials (build_gauges.py atlas). The face glows faintly like luminous paint, through the same map so
            // the ink stays dark. The old flat cream with strong emission bloomed into blank white discs.
            Material face = GetOrCreate("M_Gauge_Face", lit);
            Texture2D dials = LoadTex("Props/T_Gauge_Dials_BC");
            face.SetTexture("_BaseMap", dials);
            face.SetColor("_BaseColor", new Color(0.8f, 0.78f, 0.75f));   // the cream dial still read as white under the cockpit lamp
            face.SetFloat("_Smoothness", 0.55f);
            face.SetFloat("_Metallic", 0f);
            SetKeyword(face, "_EMISSION", true);
            face.SetTexture("_EmissionMap", dials);
            face.SetColor("_EmissionColor", new Color(0.11f, 0.08f, 0.04f));
            face.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            face.enableInstancing = true;

            AssetDatabase.SaveAssets();
            return $"materials: {count + 7}";
        }

        private static void Emissive(Shader lit, string name, Color color, float intensity, bool bakedGI = true)
        {
            Material m = GetOrCreate(name, lit);
            m.SetColor("_BaseColor", color * 0.6f);
            m.SetFloat("_Smoothness", 0.5f);
            SetKeyword(m, "_EMISSION", true);
            m.SetColor("_EmissionColor", color * intensity);
            // Bulbs/strips feed baked GI in the static station; on the moving sub they are just bloom sources.
            m.globalIlluminationFlags = bakedGI ? MaterialGlobalIlluminationFlags.BakedEmissive : MaterialGlobalIlluminationFlags.None;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
        }

        private static Material GetOrCreate(string name, Shader shader)
        {
            string path = $"{ArtImportPostprocessor.MaterialFolder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != shader)
            {
                m.shader = shader;
            }

            return m;
        }

        private static void SetKeyword(Material m, string keyword, bool on)
        {
            if (on) m.EnableKeyword(keyword);
            else m.DisableKeyword(keyword);
        }

        private static Texture2D LoadTex(string rel)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            return AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{rel}.png");
        }

        /// <summary>Import settings by naming convention: _BC/_E color, _N normal, _MAS/_M linear masks, FX/UI special-cased.</summary>
        public static void ConfigureTextureImports()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { TexRoot });
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string guid in guids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (ti == null) continue;
                    string file = Path.GetFileNameWithoutExtension(path);
                    bool changed = ApplyRules(ti, file, path);
                    if (changed) ti.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        private static bool ApplyRules(TextureImporter ti, string file, string path)
        {
            string before = EditorJsonUtility.ToJson(ti) + JsonUtility.ToJson(ti.GetPlatformTextureSettings("Standalone"));
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.anisoLevel = 4;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.Compressed;
            var pc = ti.GetPlatformTextureSettings("Standalone");
            pc.overridden = true;
            pc.maxTextureSize = 2048;

            if (file.EndsWith("_N"))
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.sRGBTexture = false;
                pc.format = TextureImporterFormat.BC5;
            }
            else if (file.EndsWith("_MAS"))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                pc.format = TextureImporterFormat.BC7;
            }
            else if (path.Contains("/FX/"))
            {
                ti.textureType = TextureImporterType.Default;
                bool cookie = file.Contains("Caustics") || file.Contains("Cookie");
                ti.sRGBTexture = !cookie && !file.Contains("LightShaft");
                ti.alphaSource = file.Contains("SoftDot") || file.Contains("Glow") ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.wrapMode = file.Contains("Cookie") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                pc.format = ti.alphaSource == TextureImporterAlphaSource.FromInput ? TextureImporterFormat.BC7 : TextureImporterFormat.BC4;
                if (file.Contains("Caustics")) pc.maxTextureSize = 256;
            }
            else
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.alphaSource = TextureImporterAlphaSource.None;
                pc.format = TextureImporterFormat.DXT1;
            }

            ti.SetPlatformTextureSettings(pc);
            return before != EditorJsonUtility.ToJson(ti) + JsonUtility.ToJson(ti.GetPlatformTextureSettings("Standalone"));
        }
    }
}

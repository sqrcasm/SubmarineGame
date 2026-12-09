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
            public Vector2 Tiling;
            public bool AlphaClip;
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
                Smoothness = smoothness,   // multiplies the mask's smoothness (URP Lit)
                Tiling = Vector2.one
            };
        }

        /// <summary>
        /// A material on a scanned CC0 PBR set (Assets/Art/Textures/PBR, made by make_pbr_materials.py). The meshes' UVs are
        /// world-scale (blib.TILE metres per UV unit), so the tiling is meshTileMetres / scanSizeMetres to keep the scan's
        /// real-world scale.
        /// </summary>
        private static LitSpec Pbr(string name, string set, float meshTileMetres, float scanSizeMetres, float normalScale = 1f, Color? tint = null,
                                   float smoothness = 1f, bool alphaClip = false)
        {
            string root = $"PBR/{set}/T_PBR_{set}";
            LitSpec spec = Lit(name, null, normalScale, tint, root + "_BC", root + "_N", root + "_MAS", smoothness);
            float t = meshTileMetres / Mathf.Max(0.01f, scanSizeMetres);
            spec.Tiling = new Vector2(t, t);
            spec.AlphaClip = alphaClip;
            return spec;
        }

        private static IEnumerable<LitSpec> LitMaterials()
        {
            // Playtest pass (Pass D): the shared library moved from procedural noise textures to scanned CC0 PBR sets
            // (Poly Haven / ambientCG, Docs/Credits.md). Arguments: mesh UV tile (blib.TILE) and scan size in metres.
            yield return Pbr("M_Kit_IronPlate", "IronPlate", 2.0f, 2.0f);
            yield return Pbr("M_Kit_Brass", "Brass", 0.5f, 2.0f, smoothness: 0.85f);
            yield return Pbr("M_Kit_Verdigris", "Verdigris", 1.0f, 1.0f);
            yield return Pbr("M_Kit_Grate", "Grate", 0.5f, 1.0f, alphaClip: true);
            yield return Pbr("M_Kit_TreadPlate", "TreadPlate", 0.5f, 0.5f);
            yield return Pbr("M_Kit_TreadRusty", "TreadRusty", 0.5f, 0.5f);
            yield return Pbr("M_Kit_Hazard", "Hazard", 1.0f, 1.0f);
            yield return Pbr("M_Kit_Wood", "Wood", 1.0f, 1.4f);
            yield return Pbr("M_Kit_Rubber", "Rubber", 0.5f, 1.0f);
            yield return Pbr("M_Kit_Leather", "Leather", 0.5f, 0.4f);
            yield return Pbr("M_Kit_Canvas", "Canvas", 0.5f, 0.27f);
            yield return Pbr("M_Kit_Rust", "Rust", 1.0f, 2.2f);
            yield return Pbr("M_Kit_PaintGreen", "PaintGreen", 1.0f, 1.0f);
            yield return Pbr("M_Kit_PaintOchre", "PaintOchre", 1.0f, 1.35f);
            yield return Pbr("M_Kit_PaintRed", "PaintRed", 1.0f, 1.0f);
            yield return Pbr("M_Kit_PaintCream", "PaintCream", 1.0f, 1.0f);
            yield return Pbr("M_Kit_PaintBlack", "PaintBlack", 1.0f, 1.0f);
            yield return Pbr("M_Env_MarineGrowth", "MarineGrowth", 2.0f, 3.0f);
            // The Sunken Chapel (milestone 2): scanned stone at its real size (build_chapel.py tiles match the scans).
            yield return Pbr("M_Chapel_Ashlar", "ChapelAshlar", 2.0f, 2.0f);
            yield return Pbr("M_Chapel_Slate", "ChapelSlate", 2.0f, 2.0f);
            yield return Pbr("M_Chapel_Flagstone", "ChapelFlagstone", 3.0f, 3.0f);
            yield return Pbr("M_Chapel_Paving", "ChapelPaving", 1.8f, 1.8f);
            // Pass D2 sub paints: faded international orange (sail, planes, duct) and oxide anti-fouling below the line.
            yield return Pbr("M_Sub_PaintOrange", "SubPaintOrange", 1.0f, 1.5f);
            yield return Pbr("M_Sub_AntiFouling", "PaintRed", 4.0f, 2.0f, tint: new Color(0.62f, 0.5f, 0.47f));
            yield return Pbr("M_Env_Rock", "Rock", 6.0f, 2.42f, 1.2f);
            yield return Pbr("M_Env_RockGrowth", "RockGrowth", 6.0f, 2.0f, 1.2f);
            // Deep-water silt reads grey-brown, not beach sand.
            yield return Pbr("M_Env_Silt", "Silt", 8.0f, 2.0f, 0.9f, new Color(0.55f, 0.52f, 0.48f));
            yield return Lit("M_Prop_Signs", "Props/T_Prop_Signs");
            yield return Lit("M_Prop_Notices", "Props/T_Prop_Notices");
            yield return Lit("M_Prop_Manual", "Props/T_Prop_Manual");   // the manual on its lectern (D-157)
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
                m.SetTextureScale("_BaseMap", spec.Tiling);
                m.SetFloat("_AlphaClip", spec.AlphaClip ? 1f : 0f);
                m.SetFloat("_Cutoff", 0.5f);
                SetKeyword(m, "_ALPHATEST_ON", spec.AlphaClip);
                m.renderQueue = spec.AlphaClip ? (int)RenderQueue.AlphaTest : -1;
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
            // Station exterior (pass D4, approach readability): lamps bright enough to carry through 50 m of water, where
            // the volume pass leaves about 5 % of green and nothing of red.
            Emissive(lit, "M_Emit_Marker", new Color(1f, 0.82f, 0.62f), 28f, bakedGI: false);
            Jewel(lit, "M_Emit_StrobeLens", new Color(0.62f, 0.68f, 0.72f, 1f));
            // Gauge glass (ART-006): nearly clear, very smooth, so the dials keep their reading and catch the cabin lamps.
            Material gaugeGlass = GetOrCreate("M_Sub_GaugeGlass", lit);
            gaugeGlass.SetColor("_BaseColor", new Color(0.78f, 0.84f, 0.84f, 0.07f));
            gaugeGlass.SetFloat("_Metallic", 0f);
            gaugeGlass.SetFloat("_Smoothness", 0.97f);
            gaugeGlass.SetTexture("_MetallicGlossMap", null);
            gaugeGlass.SetFloat("_Surface", 1f);
            gaugeGlass.SetFloat("_Blend", 0f);
            BaseShaderGUI.SetMaterialKeywords(gaugeGlass, LitGUI.SetMaterialKeywords);
            gaugeGlass.enableInstancing = true;
            EditorUtility.SetDirty(gaugeGlass);
            // Lettered enamel placards in the sub (build_placards.py atlas; they were bars standing in for text).
            Material placards = GetOrCreate("M_Sub_Placards", lit);
            placards.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture>("Assets/Art/Textures/Props/T_Sub_Placards_BC.png"));
            placards.SetColor("_BaseColor", Color.white);
            placards.SetTexture("_MetallicGlossMap", null);
            placards.SetFloat("_Metallic", 0f);
            placards.SetFloat("_Smoothness", 0.52f);
            placards.enableInstancing = true;
            EditorUtility.SetDirty(placards);
            Material window = GetOrCreate("M_Emit_WindowGlow", lit);
            window.SetColor("_BaseColor", Color.black);
            window.SetFloat("_Smoothness", 0.2f);
            window.SetFloat("_Metallic", 0f);
            window.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture>("Assets/Art/Textures/FX/T_FX_WindowGlow_E.png"));
            window.SetColor("_EmissionColor", new Color(1f, 0.9f, 0.8f) * 3.2f);
            SetKeyword(window, "_EMISSION", true);
            window.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            window.enableInstancing = true;
            EditorUtility.SetDirty(window);

            // Sub hull (pass D2, StyleGuide 2): dark steel-grey paint over the scanned rust chips, mesh UVs at 4 m per unit.
            Material hull = GetOrCreate("M_Sub_Hull", lit);
            LitSpec hs = Pbr("M_Sub_Hull", "SubPaintGrey", 4.0f, 1.0f);
            hull.SetFloat("_WorkflowMode", 1f);
            hull.SetTexture("_BaseMap", LoadTex(hs.BaseMap));
            hull.SetTextureScale("_BaseMap", hs.Tiling);
            hull.SetColor("_BaseColor", Color.white);
            hull.SetTexture("_BumpMap", LoadTex(hs.NormalMap));
            hull.SetFloat("_BumpScale", 1f);
            hull.SetTexture("_MetallicGlossMap", LoadTex(hs.MaskMap));
            hull.SetTexture("_OcclusionMap", LoadTex(hs.MaskMap));
            hull.SetFloat("_Smoothness", 1f);
            SetKeyword(hull, "_NORMALMAP", true);
            SetKeyword(hull, "_METALLICSPECGLOSSMAP", true);
            SetKeyword(hull, "_OCCLUSIONMAP", true);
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
            // BakedEmissive like the bulbs: with None the editor dropped _EMISSION on load (the faces never glowed).
            // The sub is not lightmapped, so nothing bakes from it.
            face.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            SetKeyword(face, "_EMISSION", true);
            face.enableInstancing = true;
            EditorUtility.SetDirty(face);

            // The salvage exchange's weighing dial (pass D3): same printed face, its own texture (KILOGRAMS 0-50).
            Material scaleFace = GetOrCreate("M_Gauge_Scale", lit);
            Texture2D scaleDial = LoadTex("Props/T_Gauge_Scale_BC");
            scaleFace.SetTexture("_BaseMap", scaleDial);
            scaleFace.SetColor("_BaseColor", new Color(0.8f, 0.78f, 0.75f));
            scaleFace.SetFloat("_Smoothness", 0.55f);
            scaleFace.SetFloat("_Metallic", 0f);
            scaleFace.SetTexture("_EmissionMap", scaleDial);
            scaleFace.SetColor("_EmissionColor", new Color(0.11f, 0.08f, 0.04f));
            scaleFace.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            SetKeyword(scaleFace, "_EMISSION", true);
            scaleFace.enableInstancing = true;
            EditorUtility.SetDirty(scaleFace);

            // Milestone 3: the air dials (AIR BANKS on the dash, BAIL-OUT on the diver's wrist), the same printed face on
            // their own 2 x 1 texture, so the shared dial atlas and every prop mapped onto it stay as they are.
            Material airFace = GetOrCreate("M_Gauge_Air", lit);
            Texture2D airDials = LoadTex("Props/T_Gauge_Air_BC");
            airFace.SetTexture("_BaseMap", airDials);
            airFace.SetColor("_BaseColor", new Color(0.8f, 0.78f, 0.75f));
            airFace.SetFloat("_Smoothness", 0.55f);
            airFace.SetFloat("_Metallic", 0f);
            airFace.SetTexture("_EmissionMap", airDials);
            airFace.SetColor("_EmissionColor", new Color(0.11f, 0.08f, 0.04f));
            airFace.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            SetKeyword(airFace, "_EMISSION", true);
            airFace.enableInstancing = true;
            EditorUtility.SetDirty(airFace);

            // Annunciator lenses at the helm (build_annunciators.py atlas, playtest pass C). Dark tinted glass with an
            // opaque legend; the backlight is the emission map, coloured and switched per lamp by HelmDisplay.
            Material lamp = GetOrCreate("M_Helm_Annunciator", lit);
            lamp.SetTexture("_BaseMap", LoadTex("Props/T_Helm_Annunciator_BC"));
            lamp.SetColor("_BaseColor", Color.white);
            lamp.SetFloat("_Smoothness", 0.35f);
            lamp.SetFloat("_Metallic", 0f);
            SetKeyword(lamp, "_EMISSION", true);
            lamp.SetTexture("_EmissionMap", LoadTex("Props/T_Helm_Annunciator_E"));
            // Not quite black, and BakedEmissive: a black emission or GI flags of None made the editor drop _EMISSION
            // on load, and the per-lamp property blocks then lit nothing.
            lamp.SetColor("_EmissionColor", new Color(0.002f, 0.002f, 0.002f));
            lamp.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            SetKeyword(lamp, "_EMISSION", true);
            lamp.enableInstancing = true;
            EditorUtility.SetDirty(lamp);

            // Jewel lamps on the pre-dive checklist board (PT-008): tinted glass, dark until LaunchChecklist lights one
            // through a property block. Same emission rule as the annunciators.
            Jewel(lit, "M_Lamp_JewelAmber", new Color(0.42f, 0.2f, 0.03f));
            Jewel(lit, "M_Lamp_JewelGreen", new Color(0.09f, 0.24f, 0.12f));
            // Milestone 3: the air gauge's reserve jewel on the dash, red glass. (First built in the emergency bulbs' red,
            // whose bright base read as lit with the banks full.)
            Jewel(lit, "M_Lamp_JewelRed", new Color(0.3f, 0.04f, 0.03f));

            // Mesh decals (build_decals.py atlas, pass D2): rust streaks, grime washes, rust blooms, hull numbers. Alpha
            // blended but drawn in the opaque queue (2450) so the underwater pass absorbs them with the hull; no shadows.
            Material decal = GetOrCreate("M_Decal_Grime", lit);
            decal.SetTexture("_BaseMap", LoadTex("Props/T_Decal_Grime_BC"));
            decal.SetColor("_BaseColor", Color.white);
            decal.SetFloat("_Smoothness", 0.28f);
            decal.SetFloat("_Metallic", 0f);
            decal.SetFloat("_Surface", 1f);
            decal.SetFloat("_Blend", 0f);
            decal.SetFloat("_ZWrite", 0f);
            decal.SetFloat("_Cull", 2f);
            BaseShaderGUI.SetMaterialKeywords(decal, LitGUI.SetMaterialKeywords);
            decal.renderQueue = 2450;
            decal.SetShaderPassEnabled("ShadowCaster", false);
            decal.enableInstancing = true;
            EditorUtility.SetDirty(decal);

            AssetDatabase.SaveAssets();
            return $"materials: {count + 9}";
        }

        private static void Emissive(Shader lit, string name, Color color, float intensity, bool bakedGI = true)
        {
            Material m = GetOrCreate(name, lit);
            m.SetColor("_BaseColor", color * 0.6f);
            m.SetFloat("_Smoothness", 0.5f);
            SetKeyword(m, "_EMISSION", true);
            m.SetColor("_EmissionColor", color * intensity);
            // Bulbs/strips feed baked GI in the static station; on the moving sub they are just bloom sources.
            m.globalIlluminationFlags = bakedGI ? MaterialGlobalIlluminationFlags.BakedEmissive : MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
        }

        /// <summary>A switched jewel lamp: glossy tinted glass, emission on but near black until a property block lights it.</summary>
        private static void Jewel(Shader lit, string name, Color glass)
        {
            Material m = GetOrCreate(name, lit);
            m.SetColor("_BaseColor", glass);
            m.SetFloat("_Smoothness", 0.88f);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_EmissionMap", null);
            m.SetColor("_EmissionColor", new Color(0.002f, 0.002f, 0.002f));
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            SetKeyword(m, "_EMISSION", true);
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
            return AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{rel}.png") ?? AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{rel}.jpg");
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
                // Albedo with an alpha cut-out (the grating) keeps its alpha in BC7; opaque albedo stays BC1 (half the memory).
                bool alpha = (path.EndsWith(".png") && path.Contains("/PBR/") && ti.DoesSourceTextureHaveAlpha() && file.Contains("Grate"))
                             || file.StartsWith("T_Decal_");   // decal atlases carry their coverage in alpha
                ti.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.alphaIsTransparency = alpha;
                pc.format = alpha ? TextureImporterFormat.BC7 : TextureImporterFormat.DXT1;
            }

            // Scanned sets stream their mips, so the Low tier's half-resolution texture limit costs nothing up front.
            ti.streamingMipmaps = path.Contains("/PBR/");

            ti.SetPlatformTextureSettings(pc);
            return before != EditorJsonUtility.ToJson(ti) + JsonUtility.ToJson(ti.GetPlatformTextureSettings("Standalone"));
        }
    }
}

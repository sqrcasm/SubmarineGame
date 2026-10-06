using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Project-level configuration: physics layers and collision matrix for the interior proxy, and the URP
    /// Low/Medium/High pipeline assets wired into Quality Settings (copied from the existing PC asset, which is kept).
    /// </summary>
    public static class ProjectSetup
    {
        private const string RenderingFolder = "Assets/Settings/Rendering";

        public static string Run()
        {
            SetupLayers();
            SetupCollisionMatrix();
            SetupRenderingTiers();
            SetupGraphicsSettings();
            AssetDatabase.SaveAssets();
            return "project setup done";
        }

        // ------------------------------------------------------------------ layers

        private static void SetupLayers()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            SetLayer(layers, GameLayers.InteriorProxy, "InteriorProxy");
            SetLayer(layers, GameLayers.PlayerProxy, "PlayerProxy");
            SetLayer(layers, GameLayers.Interactable, "Interactable");
            SetLayer(layers, GameLayers.SubWalk, "SubWalk");
            tagManager.ApplyModifiedPropertiesWithoutUndo();
            BuildUtil.Log($"layers: 6={LayerMask.LayerToName(6)} 7={LayerMask.LayerToName(7)} 8={LayerMask.LayerToName(8)} 9..12 set");
        }

        private static void SetLayer(SerializedProperty layers, int index, string name)
        {
            SerializedProperty p = layers.GetArrayElementAtIndex(index);
            if (!string.IsNullOrEmpty(p.stringValue) && p.stringValue != name)
                Debug.LogWarning($"[AGENT] layer {index} was '{p.stringValue}', now '{name}'");
            p.stringValue = name;
        }

        private static void SetupCollisionMatrix()
        {
            int proxy = GameLayers.InteriorProxy, pproxy = GameLayers.PlayerProxy, interact = GameLayers.Interactable;
            for (int i = 0; i < 32; i++)
            {
                // The proxy world only talks to proxy characters.
                Physics.IgnoreLayerCollision(proxy, i, i != pproxy);
                Physics.IgnoreLayerCollision(pproxy, i, i != proxy);
            }

            // Interaction volumes are query-only.
            Physics.IgnoreLayerCollision(interact, GameLayers.Submarine, true);
            Physics.IgnoreLayerCollision(interact, interact, true);
            Physics.IgnoreLayerCollision(interact, GameLayers.Monster, true);
            var dyn = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset")[0]);
            dyn.Update();
            BuildUtil.Log("collision matrix: proxy layers isolated");
        }

        // ------------------------------------------------------------------ rendering tiers

        private struct Tier
        {
            public string Name;
            public float RenderScale;
            public UpscalingFilterSelection Upscaler;
            public int Msaa;
            public float ShadowDistance;
            public int Cascades;
            public int MainShadowRes;
            public int AdditionalShadowRes;
            public bool SoftShadows;
            public bool Ssao;
            public bool ResidentDrawer;
            public float LodBias;
            public int TextureMipLimit;
            public int Aniso;
            public int SkinWeights;
            public int MaxLod;
        }

        private static readonly Tier[] Tiers =
        {
            new Tier
            {
                Name = "Low", RenderScale = 0.77f, Upscaler = UpscalingFilterSelection.FSR, Msaa = 1, ShadowDistance = 25f, Cascades = 1,
                MainShadowRes = 1024, AdditionalShadowRes = 1024, SoftShadows = false, Ssao = false, ResidentDrawer = false,
                LodBias = 0.7f, TextureMipLimit = 1, Aniso = 0, SkinWeights = 2, MaxLod = 0,
            },
            new Tier
            {
                Name = "Medium", RenderScale = 1f, Upscaler = UpscalingFilterSelection.Auto, Msaa = 1, ShadowDistance = 40f, Cascades = 2,
                MainShadowRes = 2048, AdditionalShadowRes = 2048, SoftShadows = true, Ssao = false, ResidentDrawer = false,
                LodBias = 1f, TextureMipLimit = 0, Aniso = 1, SkinWeights = 4, MaxLod = 0,
            },
            new Tier
            {
                Name = "High", RenderScale = 1f, Upscaler = UpscalingFilterSelection.Auto, Msaa = 2, ShadowDistance = 60f, Cascades = 4,
                MainShadowRes = 2048, AdditionalShadowRes = 4096, SoftShadows = true, Ssao = true, ResidentDrawer = false,
                LodBias = 1.5f, TextureMipLimit = 0, Aniso = 2, SkinWeights = 4, MaxLod = 0,
            },
        };

        private static void SetupRenderingTiers()
        {
            BuildUtil.EnsureFolder(RenderingFolder);
            const string srcPipeline = "Assets/Settings/PC_RPAsset.asset";
            const string srcRenderer = "Assets/Settings/PC_Renderer.asset";
            var pipelines = new UniversalRenderPipelineAsset[Tiers.Length];

            for (int i = 0; i < Tiers.Length; i++)
            {
                Tier t = Tiers[i];
                string rendererPath = $"{RenderingFolder}/URP_{t.Name}_Renderer.asset";
                string pipelinePath = $"{RenderingFolder}/URP_{t.Name}.asset";
                if (AssetDatabase.LoadAssetAtPath<Object>(rendererPath) == null) AssetDatabase.CopyAsset(srcRenderer, rendererPath);
                if (AssetDatabase.LoadAssetAtPath<Object>(pipelinePath) == null) AssetDatabase.CopyAsset(srcPipeline, pipelinePath);
                var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
                var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);

                // Renderer: Forward+, depth priming off, SSAO only on High.
                var rso = new SerializedObject(renderer);
                rso.FindProperty("m_RenderingMode").intValue = 2;        // Forward+
                rso.FindProperty("m_IntermediateTextureMode").intValue = 0; // Auto
                rso.ApplyModifiedPropertiesWithoutUndo();
                foreach (ScriptableRendererFeature f in renderer.rendererFeatures)
                {
                    if (f == null || !f.GetType().Name.Contains("ScreenSpaceAmbientOcclusion")) continue;
                    // Pass D4 (GraphicsResearch 6.2.5): off on Low (lightmaps and the _MAS occlusion carry it); Medium:
                    // depth source, half resolution, 4 samples, Kawase blur; High: depth-normals, full resolution, 8
                    // samples, bilateral blur.
                    bool on = t.Ssao || t.Name == "Medium";
                    f.SetActive(on);
                    var fso = new SerializedObject(f);
                    bool high = t.Name == "High";
                    fso.FindProperty("m_Settings.Source").intValue = high ? 1 : 0;           // 0 depth, 1 depth-normals
                    fso.FindProperty("m_Settings.Downsample").boolValue = !high;
                    fso.FindProperty("m_Settings.Samples").intValue = high ? 1 : 2;          // 0 high (12), 1 medium (8), 2 low (4)
                    fso.FindProperty("m_Settings.BlurQuality").intValue = high ? 0 : 2;      // 0 high (bilateral), 2 low (Kawase)
                    fso.FindProperty("m_Settings.Radius").floatValue = 0.3f;
                    fso.FindProperty("m_Settings.Intensity").floatValue = 0.45f;
                    fso.FindProperty("m_Settings.Falloff").floatValue = 25f;
                    fso.ApplyModifiedPropertiesWithoutUndo();
                }

                EditorUtility.SetDirty(renderer);

                var pso = new SerializedObject(pipeline);
                pso.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
                pso.FindProperty("m_RequireDepthTexture").boolValue = true;     // water depth fade, soft particles
                pso.FindProperty("m_RequireOpaqueTexture").boolValue = false;   // no refraction grab: too costly on iGPUs
                pso.FindProperty("m_SupportsHDR").boolValue = true;
                pso.FindProperty("m_HDRColorBufferPrecision").intValue = 0;     // 32-bit R11G11B10
                pso.FindProperty("m_MSAA").intValue = t.Msaa;
                pso.FindProperty("m_RenderScale").floatValue = t.RenderScale;
                pso.FindProperty("m_UpscalingFilter").intValue = (int)t.Upscaler;
                // The sun never casts realtime shadows (by design only the headlights and one flicker bulb do), so main-light
                // shadow support only added unused shader variants: off on every tier.
                pso.FindProperty("m_MainLightShadowsSupported").boolValue = false;
                pso.FindProperty("m_MainLightShadowmapResolution").intValue = t.MainShadowRes;
                pso.FindProperty("m_AdditionalLightShadowsSupported").boolValue = true;   // headlights + one flicker bulb
                pso.FindProperty("m_AdditionalLightsShadowmapResolution").intValue = t.AdditionalShadowRes;
                pso.FindProperty("m_ShadowDistance").floatValue = t.ShadowDistance;
                pso.FindProperty("m_ShadowCascadeCount").intValue = t.Cascades;
                pso.FindProperty("m_SoftShadowsSupported").boolValue = t.SoftShadows;
                pso.FindProperty("m_SoftShadowQuality").intValue = 1;   // Low
                pso.FindProperty("m_SupportsLightCookies").boolValue = true;
                pso.FindProperty("m_AdditionalLightsCookieResolution").intValue = t.Name == "Low" ? 1024 : 2048;
                pso.FindProperty("m_UseSRPBatcher").boolValue = true;
                pso.FindProperty("m_SupportsDynamicBatching").boolValue = false;
                pso.FindProperty("m_LightProbeSystem").intValue = 1;    // Adaptive Probe Volumes
                pso.FindProperty("m_ProbeVolumeSHBands").intValue = 1;  // L1
                pso.FindProperty("m_GPUResidentDrawerMode").intValue = t.ResidentDrawer ? 1 : 0;
                pso.FindProperty("m_ColorGradingMode").intValue = 0;    // LDR grading (cheaper LUT)
                // Same setting on every tier: a per-tier difference doubles the Lit variants in the build, and blending
                // the hangar's two probes is cheap.
                pso.FindProperty("m_ReflectionProbeBlending").boolValue = true;
                pso.FindProperty("m_ReflectionProbeBoxProjection").boolValue = true;
                // No LODGroup uses cross-fade (the sub's LOD swaps happen inside the fog), so the keyword is not compiled.
                pso.FindProperty("m_EnableLODCrossFade").boolValue = false;
                pso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(pipeline);
                pipelines[i] = pipeline;
            }

            AssetDatabase.SaveAssets();

            // Quality levels: Low, Medium, High (+ the original PC level kept at the end).
            var qso = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            SerializedProperty levels = qso.FindProperty("m_QualitySettings");
            int existing = levels.arraySize;
            int pcIndex = -1;
            for (int i = 0; i < existing; i++)
            {
                if (levels.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue == "PC") pcIndex = i;
            }

            // Rebuild the list as [Low, Medium, High, PC]: duplicate the first entry as a template for each tier.
            if (pcIndex < 0) pcIndex = 0;
            while (levels.arraySize < Tiers.Length + 1) levels.InsertArrayElementAtIndex(levels.arraySize - 1);
            // Move PC to the end.
            levels.MoveArrayElement(pcIndex, levels.arraySize - 1);
            // The original PC level stays in the project but is left out of Windows builds: the game only offers
            // Low/Medium/High, and shipping PC_RPAsset added its own feature set (legacy light probes, high soft
            // shadows) to every Lit variant.
            SerializedProperty excluded = levels.GetArrayElementAtIndex(levels.arraySize - 1).FindPropertyRelative("excludedTargetPlatforms");
            if (excluded != null)
            {
                bool listed = false;
                for (int i = 0; i < excluded.arraySize; i++) listed |= excluded.GetArrayElementAtIndex(i).stringValue == "Standalone";
                if (!listed)
                {
                    excluded.InsertArrayElementAtIndex(excluded.arraySize);
                    excluded.GetArrayElementAtIndex(excluded.arraySize - 1).stringValue = "Standalone";
                }
            }
            for (int i = 0; i < Tiers.Length; i++)
            {
                Tier t = Tiers[i];
                SerializedProperty q = levels.GetArrayElementAtIndex(i);
                q.FindPropertyRelative("name").stringValue = t.Name;
                q.FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipelines[i];
                q.FindPropertyRelative("lodBias").floatValue = t.LodBias;
                q.FindPropertyRelative("maximumLODLevel").intValue = t.MaxLod;
                SetIfExists(q, "globalTextureMipmapLimit", t.TextureMipLimit);
                SetIfExists(q, "anisotropicTextures", t.Aniso);
                SetIfExists(q, "skinWeights", t.SkinWeights);
                SetIfExists(q, "vSyncCount", 0);
                SetIfExists(q, "realtimeReflectionProbes", 0);
                SetIfExists(q, "softParticles", t.Name == "Low" ? 0 : 1);
                SetIfExists(q, "asyncUploadTimeSlice", 2);
                SetIfExists(q, "asyncUploadBufferSize", 16);
            }

            qso.FindProperty("m_CurrentQuality").intValue = 1;
            SerializedProperty perPlatform = qso.FindProperty("m_PerPlatformDefaultQuality");
            if (perPlatform != null)
            {
                // Map: Standalone -> Medium (index 1).
                bool found = false;
                for (int i = 0; i < perPlatform.arraySize; i++)
                {
                    SerializedProperty e = perPlatform.GetArrayElementAtIndex(i);
                    if (e.FindPropertyRelative("first").stringValue == "Standalone")
                    {
                        e.FindPropertyRelative("second").intValue = 1;
                        found = true;
                    }
                }

                if (!found)
                {
                    perPlatform.InsertArrayElementAtIndex(perPlatform.arraySize);
                    SerializedProperty e = perPlatform.GetArrayElementAtIndex(perPlatform.arraySize - 1);
                    e.FindPropertyRelative("first").stringValue = "Standalone";
                    e.FindPropertyRelative("second").intValue = 1;
                }
            }

            qso.ApplyModifiedPropertiesWithoutUndo();
            BuildUtil.Log("quality levels: " + string.Join(", ", QualitySettings.names));
        }

        private static void SetIfExists(SerializedProperty parent, string name, int value)
        {
            SerializedProperty p = parent.FindPropertyRelative(name);
            if (p == null) return;
            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = value != 0;
            else p.intValue = value;
        }

        private static void SetupGraphicsSettings()
        {
            // Default pipeline (used when a quality level has none) -> Medium. The GPU Resident Drawer is off on every
            // tier: in the Pass 1 capture it cost more than it saved on this content (+0.2 ms GPU, +0.1 ms CPU and about
            // 190 B/frame of allocations on Medium). So the BRG (DOTS instancing) variants are stripped again.
            var medium = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(RenderingFolder + "/URP_Medium.asset");
            GraphicsSettings.defaultRenderPipeline = medium;
            var gso = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            SerializedProperty brg = gso.FindProperty("m_BrgStripping");
            if (brg != null)
            {
                brg.intValue = 0;   // Strip unless Entities Graphics is installed
                gso.ApplyModifiedPropertiesWithoutUndo();
            }

            BuildUtil.Log("graphics: default pipeline = URP_Medium, BRG stripping = " + (brg != null ? brg.intValue.ToString() : "n/a"));
        }
    }
}

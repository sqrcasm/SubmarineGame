using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Post-processing volume profiles for the depth bands and interiors, plus the FX materials the scene needs
    /// (marine snow, water surfaces until the Shader Graph versions replace them).
    /// </summary>
    public static class LookBuilder
    {
        public const string VolumeFolder = "Assets/Settings/Volumes";
        public const string FxFolder = "Assets/Art/Materials/FX";

        public static VolumeProfile Base, Interior, Surface, Shallow, Deep, Abyss;

        public static void Build()
        {
            BuildUtil.EnsureFolder(VolumeFolder);
            BuildUtil.EnsureFolder(FxFolder);

            Base = Profile("VP_Base", p =>
            {
                var tm = p.Add<Tonemapping>(true);
                tm.mode.value = TonemappingMode.ACES;
            });

            // Pass D4 grade (StyleGuide.md 7): ACES, saturation -12 to -18, shadows lifted a touch toward blue-green,
            // warm highlights, contrast +10 to +14, vignette 0.2-0.3, grain 0.1-0.2, chromatic aberration only in the
            // helmet view (the water bands; the interior volume wins aboard and in the hangar). Underwater exposure rises
            // with depth because the UnderwaterVolume pass now does the darkening the old fog and lift used to fake.
            Interior = Profile("VP_Interior", p =>
            {
                Color(p, 0.85f, 10f, -12f, new Color(1f, 0.985f, 0.965f));
                Bloom(p, 1.3f, 0.35f, 0.62f, new Color(1f, 0.9f, 0.78f));
                Vignette(p, 0.22f, new Color(0.02f, 0.02f, 0.02f));
                Balance(p, -4f, 0f);
                Lgg(p, new Vector4(0.98f, 1f, 1.02f, 0.006f), new Vector4(1f, 1f, 1f, 0.02f), new Vector4(1f, 0.985f, 0.96f, 0f));
                Grain(p, 0.1f);
            });

            Surface = Profile("VP_Surface", p =>
            {
                Color(p, 0.45f, 8f, -8f, new Color(0.9f, 1f, 1f));
                Bloom(p, 0.9f, 0.5f, 0.75f, new Color(0.75f, 1f, 0.95f));
                Vignette(p, 0.2f, new Color(0f, 0.04f, 0.05f));
                Balance(p, -10f, -4f);
                Lgg(p, new Vector4(0.96f, 1f, 1.02f, 0.004f), new Vector4(0.97f, 1f, 1f, 0f), new Vector4(1f, 0.99f, 0.97f, 0f));
                Grain(p, 0.08f);
                Chroma(p, 0.03f);
            });

            Shallow = Profile("VP_Shallow", p =>
            {
                Color(p, 0.75f, 10f, -10f, new Color(0.9f, 1f, 0.98f));
                Bloom(p, 0.85f, 0.65f, 0.75f, new Color(0.75f, 1f, 0.92f));
                Vignette(p, 0.25f, new Color(0f, 0.03f, 0.04f));
                Balance(p, -8f, -6f);
                Lgg(p, new Vector4(0.96f, 1f, 1.03f, 0.006f), new Vector4(0.96f, 1f, 1.01f, 0f), new Vector4(1f, 0.98f, 0.95f, 0f));
                Grain(p, 0.12f);
                Chroma(p, 0.04f);
            });

            Deep = Profile("VP_Deep", p =>
            {
                Color(p, 1.0f, 12f, -14f, new Color(0.9f, 1f, 1f));
                Bloom(p, 0.8f, 0.85f, 0.8f, new Color(0.7f, 0.95f, 1f));
                Vignette(p, 0.28f, new Color(0f, 0.015f, 0.02f));
                Balance(p, -8f, -6f);
                Lgg(p, new Vector4(0.95f, 1f, 1.04f, 0.008f), new Vector4(0.95f, 0.99f, 1.03f, 0f), new Vector4(1f, 0.97f, 0.93f, 0f));
                Grain(p, 0.16f);
                Chroma(p, 0.05f);
            });

            Abyss = Profile("VP_Abyss", p =>
            {
                Color(p, 1.15f, 14f, -18f, new Color(0.88f, 0.98f, 1f));
                Bloom(p, 0.75f, 1.05f, 0.85f, new Color(0.65f, 0.92f, 1f));
                Vignette(p, 0.32f, new Color(0f, 0.005f, 0.01f));
                Balance(p, -10f, -4f);
                Lgg(p, new Vector4(0.94f, 0.99f, 1.05f, 0.008f), new Vector4(0.94f, 0.98f, 1.04f, 0f), new Vector4(1f, 0.96f, 0.92f, 0f));
                Grain(p, 0.2f);
                Chroma(p, 0.06f);
            });

            BuildFxMaterials();
            AssetDatabase.SaveAssets();
            BuildUtil.Log("look: volume profiles + fx materials");
        }

        private static VolumeProfile Profile(string name, System.Action<VolumeProfile> setup)
        {
            string path = $"{VolumeFolder}/{name}.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }
            else
            {
                foreach (VolumeComponent c in profile.components.ToArray())
                {
                    profile.components.Remove(c);
                    Object.DestroyImmediate(c, true);
                }
            }

            setup(profile);
            foreach (VolumeComponent c in profile.components)
            {
                c.name = c.GetType().Name;
                c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                if (!AssetDatabase.IsSubAsset(c)) AssetDatabase.AddObjectToAsset(c, profile);
            }

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static void Color(VolumeProfile p, float exposure, float contrast, float saturation, Color filter)
        {
            var c = p.Add<ColorAdjustments>(true);
            c.postExposure.value = exposure;
            c.contrast.value = contrast;
            c.saturation.value = saturation;
            c.colorFilter.value = filter;
            c.hueShift.value = 0f;
        }

        private static void Bloom(VolumeProfile p, float threshold, float intensity, float scatter, Color tint)
        {
            var b = p.Add<Bloom>(true);
            b.threshold.value = threshold;
            b.intensity.value = intensity;
            b.scatter.value = scatter;
            b.tint.value = tint;
            b.highQualityFiltering.value = false;
            // Low clamp: emissive bulbs (about 6x) still glow, but a hot specular highlight on polished brass no longer
            // blooms into a sun. Clamp 30 turned the cockpit lamp's highlight on the console into a glare that hid
            // the view out of the window, and made the pool water sparkle.
            b.clamp.value = 8f;
        }

        private static void Vignette(VolumeProfile p, float intensity, Color color)
        {
            var v = p.Add<Vignette>(true);
            v.intensity.value = intensity;
            v.color.value = color;
            v.smoothness.value = 0.45f;
            v.rounded.value = false;
        }

        private static void Balance(VolumeProfile p, float temperature, float tint)
        {
            var w = p.Add<WhiteBalance>(true);
            w.temperature.value = temperature;
            w.tint.value = tint;
        }

        private static void Lgg(VolumeProfile p, Vector4 lift, Vector4 gamma, Vector4 gain)
        {
            var l = p.Add<LiftGammaGain>(true);
            l.lift.value = lift;
            l.gamma.value = gamma;
            l.gain.value = gain;
        }

        private static void Grain(VolumeProfile p, float intensity)
        {
            var g = p.Add<FilmGrain>(true);
            g.type.value = FilmGrainLookup.Thin1;
            g.intensity.value = intensity;
            g.response.value = 0.8f;
        }

        private static void Chroma(VolumeProfile p, float intensity)
        {
            var c = p.Add<ChromaticAberration>(true);
            c.intensity.value = intensity;
        }

        // ------------------------------------------------------------------ FX materials

        public static Material MarineSnow { get; private set; }

        private static void BuildFxMaterials()
        {
            // Marine snow is lit (pass D1): the flakes show where a lamp or flood reaches them and stay dark elsewhere,
            // so the beams fill with drifting matter and the open water doesn't (GraphicsResearch 3.3 step 7).
            Shader particles = Shader.Find("Universal Render Pipeline/Particles/Lit");
            MarineSnow = Mat($"{FxFolder}/M_FX_MarineSnow.mat", particles, m =>
            {
                m.SetTexture("_BaseMap", BuildUtil.Load<Texture>("Assets/Art/Textures/FX/T_FX_SoftDot.png"));
                m.SetColor("_BaseColor", new Color(0.42f, 0.46f, 0.45f, 0.5f));
                m.SetFloat("_Smoothness", 0f);
                m.SetFloat("_Metallic", 0f);
                SetTransparent(m, additive: false);
                // Straight alpha (M2 pass 2). URP's "preserve specular" blend multiplies only the diffuse by alpha in the
                // shader, so a flake's specular and fog lit its whole quad: a square around each flake near a lamp.
                m.SetFloat("_BlendModePreserveSpecular", 0f);
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                m.SetFloat("_SoftParticlesEnabled", 0f);
            });
        }

        public static Material Mat(string path, Shader shader, System.Action<Material> setup)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != shader)
            {
                m.shader = shader;
            }

            setup(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        public static void SetTransparent(Material m, bool additive)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive) m.EnableKeyword("_BLENDMODE_ADD");
            else m.DisableKeyword("_BLENDMODE_ADD");
        }
    }
}

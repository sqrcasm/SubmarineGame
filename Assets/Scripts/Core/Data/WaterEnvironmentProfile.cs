using System;
using UnityEngine;

namespace SubGame.Core
{
    /// <summary>
    /// How the water looks and feels as a function of depth (meters below the ocean surface). Each map can ship its own
    /// profile (murky harbor vs. clear abyss) without code changes. Evaluated every frame by the scene's environment driver.
    /// </summary>
    [CreateAssetMenu(menuName = "SubGame/Water Environment Profile", fileName = "WaterProfile_")]
    public class WaterEnvironmentProfile : ScriptableObject
    {
        [Serializable]
        public struct DepthBand
        {
            public string name;
            [Tooltip("Depth (m) where this band's volume reaches full weight.")]
            public float centerDepth;
        }

        [Header("Volume bands (crossfaded by depth)")]
        [Tooltip("Ordered shallow to deep. Volume weights crossfade linearly between consecutive band centers.")]
        public DepthBand[] bands =
        {
            new DepthBand { name = "Surface", centerDepth = 0f },
            new DepthBand { name = "Shallow", centerDepth = 18f },
            new DepthBand { name = "Deep", centerDepth = 70f },
            new DepthBand { name = "Abyss", centerDepth = 180f }
        };

        [Header("Underwater fog (exponential squared)")]
        public Gradient fogColorByDepth = DefaultFogGradient();
        [Tooltip("Gradient time 0..1 maps to 0..gradientDepthRange meters.")]
        public float gradientDepthRange = 200f;
        public AnimationCurve fogDensityByDepth = new AnimationCurve(
            new Keyframe(0f, 0.022f), new Keyframe(20f, 0.03f), new Keyframe(80f, 0.042f), new Keyframe(200f, 0.055f));

        [Header("Ambient & sun")]
        public Gradient ambientByDepth = DefaultAmbientGradient();
        public AnimationCurve sunIntensityByDepth = new AnimationCurve(
            new Keyframe(0f, 1.1f), new Keyframe(25f, 0.35f), new Keyframe(60f, 0.04f), new Keyframe(90f, 0f));

        [Header("Fake light effects")]
        public AnimationCurve godRayIntensityByDepth = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(15f, 0.8f), new Keyframe(40f, 0.15f), new Keyframe(60f, 0f));
        public AnimationCurve causticsIntensityByDepth = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(12f, 0.7f), new Keyframe(30f, 0.15f), new Keyframe(45f, 0f));
        public AnimationCurve marineSnowByDepth = new AnimationCurve(
            new Keyframe(0f, 0.15f), new Keyframe(30f, 0.6f), new Keyframe(120f, 1f));

        [Header("Air (station interiors, above the surface)")]
        public Color airFogColor = new Color(0.09f, 0.085f, 0.08f);
        public float airFogDensity = 0.012f;
        public Color airAmbient = new Color(0.16f, 0.14f, 0.12f);

        public Color EvaluateFogColor(float depth) => fogColorByDepth.Evaluate(Mathf.Clamp01(depth / Mathf.Max(1f, gradientDepthRange)));
        public Color EvaluateAmbient(float depth) => ambientByDepth.Evaluate(Mathf.Clamp01(depth / Mathf.Max(1f, gradientDepthRange)));

        /// <summary>
        /// Writes one weight per band into <paramref name="weights"/> (no allocation). Weights sum to 1 and are a linear
        /// crossfade between the two bands bracketing <paramref name="depth"/>.
        /// </summary>
        public void EvaluateBandWeights(float depth, float[] weights)
        {
            int n = Mathf.Min(bands.Length, weights.Length);
            for (int i = 0; i < weights.Length; i++) weights[i] = 0f;
            if (n == 0) return;
            if (depth <= bands[0].centerDepth)
            {
                weights[0] = 1f;
                return;
            }

            for (int i = 0; i < n - 1; i++)
            {
                float a = bands[i].centerDepth;
                float b = bands[i + 1].centerDepth;
                if (depth <= b)
                {
                    float t = Mathf.InverseLerp(a, b, depth);
                    t = t * t * (3f - 2f * t); // smoothstep: no visible kink as the sub crosses a band center
                    weights[i] = 1f - t;
                    weights[i + 1] = t;
                    return;
                }
            }

            weights[n - 1] = 1f;
        }

        private static Gradient DefaultFogGradient()
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.10f, 0.32f, 0.36f), 0f),
                    new GradientColorKey(new Color(0.04f, 0.17f, 0.21f), 0.12f),
                    new GradientColorKey(new Color(0.015f, 0.07f, 0.095f), 0.4f),
                    new GradientColorKey(new Color(0.004f, 0.014f, 0.022f), 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

        private static Gradient DefaultAmbientGradient()
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.22f, 0.36f, 0.38f), 0f),
                    new GradientColorKey(new Color(0.07f, 0.15f, 0.17f), 0.15f),
                    new GradientColorKey(new Color(0.025f, 0.05f, 0.065f), 0.45f),
                    new GradientColorKey(new Color(0.012f, 0.018f, 0.026f), 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }
    }
}

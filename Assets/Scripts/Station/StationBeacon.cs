using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The station's homing strobes (pass D4, approach readability). The roof beacons used to be steady red lamps, and
    /// red is the first colour the water takes: past 10 m they were gone. These are white xenon-style strobes, a double
    /// flash every 2.5 s, bright enough to carry through the murk to a crew coming home. Each flash drives the lens
    /// emission through a property block and pulses a short-range point light on the roof plating.
    /// </summary>
    public sealed class StationBeacon : MonoBehaviour
    {
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly Color Strobe = new Color(0.8f, 0.92f, 1f);
        public const float Period = 2.5f;

        [SerializeField] private Renderer[] lenses = new Renderer[0];
        [SerializeField] private Light[] lights = new Light[0];
        [SerializeField] private float lensIntensity = 90f;
        [SerializeField] private float lightIntensity = 30f;

        private MaterialPropertyBlock block;
        private float shown = -1f;

        public void Configure(Renderer[] newLenses, Light[] newLights)
        {
            lenses = newLenses;
            lights = newLights;
        }

        /// <summary>Flash level 0..1 at time t: two flashes 0.35 s apart each period, a fast rise and a short tail.</summary>
        public static float Flash(float t)
        {
            float p = Mathf.Repeat(t, Period);
            return Mathf.Max(Pulse(p), Pulse(p - 0.35f));
        }

        private static float Pulse(float x)
        {
            if (x < 0f) return 0f;
            return x < 0.025f ? x / 0.025f : Mathf.Exp(-(x - 0.025f) / 0.06f);
        }

        private void Update()
        {
            float level = Flash(Time.time);
            if (level < 0.01f) level = 0f;
            if (Mathf.Abs(level - shown) < 0.01f) return;
            shown = level;
            block ??= new MaterialPropertyBlock();
            // A dim pilot glow between flashes, so the lens never reads as dead glass.
            Color emission = Strobe * Mathf.Max(0.06f, level * lensIntensity);
            foreach (Renderer lens in lenses)
            {
                if (lens == null) continue;
                lens.GetPropertyBlock(block);
                block.SetColor(EmissionId, emission);
                lens.SetPropertyBlock(block);
            }

            foreach (Light l in lights)
            {
                if (l == null) continue;
                l.intensity = level * lightIntensity;
                bool on = level > 0f;
                if (l.enabled != on) l.enabled = on;
            }
        }
    }
}

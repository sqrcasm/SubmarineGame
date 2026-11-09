using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The old salvage line to a ruin (navigation aids, 2026-10 playtest). Lamps on masts every 40 m along the seabed
    /// from Hadal Rest's departure lane to the ruin, left by the crews before ours. Like a cave diver's guideline, they
    /// lead there and back: a flash runs down the line toward the station every few seconds, so two lamps in view are
    /// enough to tell which way is home. Some lamps have died and some flicker. On the trench route the line gives out
    /// well short of the end, and the last stretch is the transponder's alone. Only the selected map's line burns. They
    /// are emission only (no lights), so they carry through the murk and light nothing around them.
    /// </summary>
    public sealed class RouteLights : MonoBehaviour
    {
        public const byte Working = 0;
        public const byte Flickering = 1;
        public const byte Dead = 2;

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private MapDefinition map;
        [SerializeField] private GameObject visuals;
        [Tooltip("Lamp lens renderers, ordered from the station outward.")]
        [SerializeField] private Renderer[] lenses = new Renderer[0];
        [Tooltip("Per lamp: 0 working, 1 flickering, 2 dead.")]
        [SerializeField] private byte[] states = new byte[0];
        [SerializeField] private float spacing = 40f;
        [Tooltip("Old chemical green, yellower than the cyan bioluminescence.")]
        [SerializeField] private Color color = new Color(0.62f, 1f, 0.32f);
        [Tooltip("Emission at the flash peak (HDR multiplier on the colour).")]
        [SerializeField] private float intensity = 48f;
        [Tooltip("Glow between flashes, as a fraction of the peak.")]
        [SerializeField] private float idle = 0.22f;
        [Tooltip("How fast the flash runs down the line toward the station, metres per second.")]
        [SerializeField] private float pulseSpeed = 40f;
        [Tooltip("Seconds between flashes at any one lamp.")]
        [SerializeField] private float pulsePeriod = 6f;
        [SerializeField] private float pulseDecay = 0.35f;

        private MaterialPropertyBlock block;
        private float[] shown;

        public MapDefinition Map => map;
        public int LampCount => lenses != null ? lenses.Length : 0;

        /// <summary>A lamp's current glow, 0..1 of the peak (review tooling).</summary>
        public float Level(int i) => shown != null && i >= 0 && i < shown.Length ? Mathf.Max(0f, shown[i]) : 0f;

        public byte State(int i) => states != null && i >= 0 && i < states.Length ? states[i] : Working;

        public Vector3 LampPosition(int i) => lenses[i] != null ? lenses[i].transform.position : transform.position;

        public void Configure(MapDefinition newMap, GameObject newVisuals, Renderer[] newLenses, byte[] newStates, float newSpacing)
        {
            map = newMap;
            visuals = newVisuals;
            lenses = newLenses;
            states = newStates;
            spacing = newSpacing;
        }

        private void Update()
        {
            GameSession session = GameSession.Instance;
            bool on = session != null && map != null && session.SelectedMap == map;
            if (visuals != null && visuals.activeSelf != on) visuals.SetActive(on);
            if (!on || lenses == null) return;

            block ??= new MaterialPropertyBlock();
            if (shown == null || shown.Length != lenses.Length)
            {
                shown = new float[lenses.Length];
                for (int i = 0; i < shown.Length; i++) shown[i] = -1f;
            }

            float t = Time.time;
            for (int i = 0; i < lenses.Length; i++)
            {
                byte state = State(i);
                float level = 0f;
                if (state != Dead)
                {
                    // Flashes leave the far end every pulsePeriod seconds and run home: lamp i (s metres out) was last
                    // passed tau seconds ago.
                    float s = (i + 1) * spacing;
                    float tau = Mathf.Repeat(t + s / pulseSpeed, pulsePeriod);
                    level = idle + (1f - idle) * Mathf.Exp(-tau / pulseDecay);
                    if (state == Flickering) level *= Flicker(t, i);
                }

                if (Mathf.Abs(level - shown[i]) < 0.01f) continue;
                shown[i] = level;
                Renderer lens = lenses[i];
                if (lens == null) continue;
                lens.GetPropertyBlock(block);
                block.SetColor(EmissionId, color * (intensity * level));
                lens.SetPropertyBlock(block);
            }
        }

        /// <summary>A failing lamp: mostly on, dropping out in short irregular stutters.</summary>
        private static float Flicker(float t, int i)
        {
            float n = Mathf.PerlinNoise(t * 3.1f, i * 7.3f);
            float stutter = Mathf.PerlinNoise(t * 17f, i * 3.7f + 50f);
            return n < 0.32f ? (stutter > 0.5f ? 0.35f : 0f) : 1f;
        }
    }
}

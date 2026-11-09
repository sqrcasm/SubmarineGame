using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Submarine lighting state: headlights and searchlight (the only shadow casters besides one flickering bulb),
    /// lens emissive swap, interior bulbs, and emergency mode (red rotating pulse, bulbs browned out) when the hull is
    /// failing or the tank is dry. Headlight range/intensity come from the upgraded stats.
    /// </summary>
    public class SubLights : MonoBehaviour
    {
        [Header("Exterior")]
        [SerializeField] private Light[] headlights = new Light[0];
        [SerializeField] private float headlightIntensity = 220f;
        [SerializeField] private Light searchlight;
        [SerializeField] private float searchlightIntensity = 260f;
        [SerializeField] private Renderer[] lensRenderers = new Renderer[0];
        [SerializeField] private Material lensOn;
        [SerializeField] private Material lensOff;
        [SerializeField] private float switchTime = 0.35f;

        [Header("Interior")]
        [SerializeField] private Light[] interiorLights = new Light[0];
        [SerializeField] private Light[] emergencyLights = new Light[0];
        [SerializeField] private Light flickerLight;
        [SerializeField] private float emergencyIntensity = 9f;

        private SubmarineVessel vessel;
        private float[] interiorBase;
        private float flickerBase;
        private float level;
        private bool lensState;
        private bool lensInitialized;
        private float flickerTimer;
        private float flickerDip;
        private float brownout = 1f;

        private void Awake()
        {
            vessel = GetComponentInParent<SubmarineVessel>();
            interiorBase = new float[interiorLights.Length];
            for (int i = 0; i < interiorLights.Length; i++) interiorBase[i] = interiorLights[i] != null ? interiorLights[i].intensity : 0f;
            if (flickerLight != null) flickerBase = flickerLight.intensity;
        }

        private void Update()
        {
            if (vessel == null || !vessel.IsSpawned) return;
            float dt = Time.deltaTime;
            bool power = vessel.HasPower;
            bool on = vessel.LightsOn && power;

            // Headlights: quick warm-up with a slight overshoot-free ease; range and intensity follow upgrades.
            level = Mathf.MoveTowards(level, on ? 1f : 0f, dt / switchTime);
            float eased = level * level;
            float rangeScale = Mathf.Max(0.1f, vessel.Stats.lightRange);
            float intensityScale = Mathf.Max(0.1f, vessel.Stats.lightIntensity);
            for (int i = 0; i < headlights.Length; i++)
            {
                Light l = headlights[i];
                if (l == null) continue;
                l.enabled = eased > 0.001f;
                l.intensity = headlightIntensity * intensityScale * eased;
                l.range = rangeScale;
            }

            if (searchlight != null)
            {
                searchlight.enabled = eased > 0.001f;
                searchlight.intensity = searchlightIntensity * intensityScale * eased;
                searchlight.range = rangeScale * 1.25f;
            }

            // The engine-room bulb only casts shadows when someone aboard can see them. From the hangar or open
            // water its point shadow map cost 180-340 shadow casters every frame for a light hidden inside the hull.
            if (flickerLight != null)
            {
                LightShadows wanted = vessel.IsLocalAboard() ? LightShadows.Hard : LightShadows.None;
                if (flickerLight.shadows != wanted) flickerLight.shadows = wanted;
            }

            bool lens = level > 0.5f;
            if (!lensInitialized || lens != lensState)
            {
                lensInitialized = true;
                lensState = lens;
                SwapLens(lens ? lensOff : lensOn, lens ? lensOn : lensOff);
            }

            // Interior: brown out in emergency, dark without power except the red emergency lamps.
            bool emergency = vessel.Emergency;
            float targetBrownout = !power ? 0.08f : emergency ? 0.35f : 1f;
            brownout = Mathf.MoveTowards(brownout, targetBrownout, dt * 0.8f);
            for (int i = 0; i < interiorLights.Length; i++)
            {
                if (interiorLights[i] != null) interiorLights[i].intensity = interiorBase[i] * brownout;
            }

            float t = Time.time;
            for (int i = 0; i < emergencyLights.Length; i++)
            {
                Light l = emergencyLights[i];
                if (l == null) continue;
                l.enabled = emergency;
                if (emergency) l.intensity = emergencyIntensity * (0.25f + 0.75f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * 4.2f + i * 1.7f), 3f));
            }

            Flicker(dt);
        }

        /// <summary>Replaces one lens material with the other in every slot (lenses share renderers with the hull).</summary>
        private void SwapLens(Material from, Material to)
        {
            if (from == null || to == null) return;
            for (int i = 0; i < lensRenderers.Length; i++)
            {
                Renderer r = lensRenderers[i];
                if (r == null) continue;
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == from)
                    {
                        mats[m] = to;
                        changed = true;
                    }
                }

                if (changed) r.sharedMaterials = mats;
            }
        }

        public void Configure(Light[] heads, Light search, Renderer[] lenses, Material on, Material off, Light[] interior, Light[] emergency, Light flicker)
        {
            headlights = heads;
            searchlight = search;
            lensRenderers = lenses;
            lensOn = on;
            lensOff = off;
            interiorLights = interior;
            emergencyLights = emergency;
            flickerLight = flicker;
        }

        private void Flicker(float dt)
        {
            if (flickerLight == null) return;
            flickerTimer -= dt;
            if (flickerTimer <= 0f)
            {
                // Mostly steady, with occasional bursts of stutter (worse when the sub is in trouble).
                bool trouble = vessel.Emergency;
                flickerTimer = Random.Range(0.04f, 0.12f);
                bool burst = Random.value < (trouble ? 0.35f : 0.06f);
                flickerDip = burst ? Random.Range(0.05f, 0.6f) : 1f;
                if (burst && Random.value < 0.25f) AudioDirector.PlayOneShot(SfxId.Spark, flickerLight.transform.position, 0.35f, flickerLight.transform);
                if (!burst) flickerTimer = Random.Range(0.6f, trouble ? 1.5f : 6f);
            }

            flickerLight.intensity = flickerBase * brownout * flickerDip;
        }
    }
}

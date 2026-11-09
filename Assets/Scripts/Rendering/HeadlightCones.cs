using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Fake volumetric beams for the submarine's lamps: additive SG_LightShaft cones that follow each light's on/off
    /// level, grow with the water's extinction (murkier water scatters more) and vanish in air.
    /// </summary>
    public class HeadlightCones : MonoBehaviour
    {
        private static readonly int ParamsId = Shader.PropertyToID("_Params");

        [SerializeField] private Light[] lights = new Light[0];
        [SerializeField] private Renderer[] cones = new Renderer[0];
        [SerializeField] private float baseIntensity = 0.16f;
        [SerializeField] private float referenceIntensity = 220f;

        private Material instance;
        private Vector4 baseParams;

        public void Configure(Light[] newLights, Renderer[] newCones)
        {
            lights = newLights;
            cones = newCones;
        }

        /// <summary>Other lamps (the station's floodlights): the beam is at its base strength when a light reaches
        /// fullIntensity.</summary>
        public void Configure(Light[] newLights, Renderer[] newCones, float fullIntensity, float strength)
        {
            Configure(newLights, newCones);
            referenceIntensity = fullIntensity;
            baseIntensity = strength;
        }

        private void Start()
        {
            if (cones.Length == 0 || cones[0] == null) return;
            instance = new Material(cones[0].sharedMaterial);
            baseParams = instance.GetVector(ParamsId);
            foreach (Renderer r in cones)
            {
                if (r != null) r.sharedMaterial = instance;
            }
        }

        private void OnDestroy()
        {
            if (instance != null) Destroy(instance);
        }

        private void LateUpdate()
        {
            if (instance == null) return;
            WaterWorld water = WaterWorld.Instance;
            bool wet = water != null && water.IsUnderwater(transform.position + transform.forward * 3f);
            float level = 0f;
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].enabled) level = Mathf.Max(level, lights[i].intensity / referenceIntensity);
            }

            // Murkier water scatters more of the beam toward the eye (the volume pass's extinction, 0.065 /m at 40 m).
            float scatter = Mathf.Clamp(UnderwaterEnvironment.GreenExtinction / 0.065f, 0.5f, 2f);
            float intensity = wet ? baseIntensity * level * scatter : 0f;
            bool show = intensity > 0.002f;
            for (int i = 0; i < cones.Length; i++)
            {
                if (cones[i] != null && cones[i].enabled != show) cones[i].enabled = show;
            }

            if (show) instance.SetVector(ParamsId, new Vector4(intensity, baseParams.y, baseParams.z, baseParams.w));
        }
    }
}

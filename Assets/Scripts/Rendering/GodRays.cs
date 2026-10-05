using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Fake god rays: a handful of huge additive shafts slanting down from the surface. Their strength follows the
    /// water profile's god-ray curve at the camera's depth, so they glow in the shallows and fade out in the deep.
    /// </summary>
    public class GodRays : MonoBehaviour
    {
        private static readonly int ParamsId = Shader.PropertyToID("_Params");

        [SerializeField] private Renderer[] rays = new Renderer[0];
        [SerializeField] private float maxIntensity = 0.32f;
        [SerializeField] private float swaySpeed = 0.07f;

        private Material instance;
        private Vector4 baseParams;
        private Quaternion[] baseRotations;

        public void Configure(Renderer[] newRays) => rays = newRays;

        private void Start()
        {
            if (rays.Length == 0 || rays[0] == null) return;
            instance = new Material(rays[0].sharedMaterial);
            baseParams = instance.GetVector(ParamsId);
            baseRotations = new Quaternion[rays.Length];
            for (int i = 0; i < rays.Length; i++)
            {
                if (rays[i] == null) continue;
                rays[i].sharedMaterial = instance;
                baseRotations[i] = rays[i].transform.rotation;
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
            float depth = UnderwaterEnvironment.CameraDepth;
            float curve = water != null && water.Profile != null ? water.Profile.godRayIntensityByDepth.Evaluate(depth) : 0f;
            // Only meaningful when looking at open water.
            float intensity = maxIntensity * curve * (1f - UnderwaterEnvironment.InteriorWeight * 0.85f);
            bool show = intensity > 0.003f;
            float t = Time.time * swaySpeed;
            for (int i = 0; i < rays.Length; i++)
            {
                Renderer r = rays[i];
                if (r == null) continue;
                if (r.enabled != show) r.enabled = show;
                if (show) r.transform.rotation = baseRotations[i] * Quaternion.Euler(Mathf.Sin(t + i * 1.7f) * 2.5f, 0f, Mathf.Cos(t * 0.8f + i) * 2f);
            }

            if (show) instance.SetVector(ParamsId, new Vector4(intensity, baseParams.y, baseParams.z, baseParams.w));
        }
    }
}

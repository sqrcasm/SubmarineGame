using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Keeps a world-space particle system of drifting "marine snow" centred on the camera while it is underwater
    /// (or looking out of the sub). Density follows depth from the water profile and the graphics tier.
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    public class MarineSnow : MonoBehaviour
    {
        [SerializeField] private float baseRate = 140f;

        private ParticleSystem particles;
        private ParticleSystem.EmissionModule emission;
        private int tier = -1;
        private float tierScale = 1f;

        private void Awake()
        {
            particles = GetComponent<ParticleSystem>();
            emission = particles.emission;
        }

        private void LateUpdate()
        {
            // Follow whichever camera the environment is evaluated for, so a capture or spectator camera gets its own snow.
            Camera cam = UnderwaterEnvironment.ViewCamera != null ? UnderwaterEnvironment.ViewCamera
                : DiverController.Local != null ? DiverController.Local.PlayerCamera : Camera.main;
            WaterWorld water = WaterWorld.Instance;
            if (cam == null || water == null || water.Profile == null) return;

            int q = QualitySettings.GetQualityLevel();
            if (q != tier)
            {
                tier = q;
                string n = QualitySettings.names[q];
                tierScale = n == "Low" ? 0.45f : n == "High" ? 1.4f : 1f;
            }

            Vector3 p = cam.transform.position;
            transform.position = p;
            // Only in open water: the particles live around the camera, so emitting aboard would put snow inside the cabin.
            bool wet = UnderwaterEnvironment.CameraUnderwater;
            float rate = wet ? baseRate * tierScale * water.Profile.marineSnowByDepth.Evaluate(Mathf.Max(0f, water.DepthAt(p))) : 0f;
            emission.rateOverTime = rate;
            if (rate > 0f && !particles.isPlaying) particles.Play();
        }
    }
}

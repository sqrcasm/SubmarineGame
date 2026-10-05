using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Procedural first-person camera motion layered on the camera pivot: heavy-boot head bob, landing dip (spring),
    /// slow underwater sway, sprint FOV, and trauma-based shake (impacts, creaks, monsters). Purely local, no allocations.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraRig : MonoBehaviour
    {
        public static CameraRig Local { get; set; }

        /// <summary>Continuous low rumble (0..1) from whatever the player is standing in (a running sub, machinery).</summary>
        public static float AmbientRumble { get; set; }

        [Header("Head bob")]
        [SerializeField] private float stepLength = 0.72f;
        [SerializeField] private float bobHeight = 0.028f;
        [SerializeField] private float bobSway = 0.016f;
        [SerializeField] private float bobRoll = 0.5f;

        [Header("Landing")]
        [SerializeField] private float landStiffness = 140f;
        [SerializeField] private float landDamping = 14f;

        [Header("Shake")]
        [SerializeField] private float traumaDecay = 1.1f;
        [SerializeField] private Vector3 maxShakeAngles = new Vector3(2.5f, 2f, 3.5f);
        [SerializeField] private float maxShakeOffset = 0.035f;
        [SerializeField] private float shakeFrequency = 22f;

        [Header("Field of view")]
        [SerializeField] private float baseFov = 72f;
        [SerializeField] private float sprintFovBoost = 4f;

        private Camera cam;
        private float trauma;
        private float bobPhase;
        private float bobWeight;
        private float landOffset;
        private float landVelocity;
        private float swimWeight;
        private float seed;

        public float BaseFov
        {
            get => baseFov;
            set => baseFov = value;
        }

        private void Awake()
        {
            cam = GetComponent<Camera>();
            seed = Random.value * 100f;
        }

        private void OnDisable()
        {
            if (Local == this) Local = null;
        }

        public static void Shake(float amount)
        {
            if (Local != null) Local.AddTrauma(amount);
        }

        public void AddTrauma(float amount) => trauma = Mathf.Clamp01(trauma + amount);

        public void Land(float strength) => landVelocity -= 0.6f + 1.4f * strength;

        public void Tick(float planarSpeed, bool walking, bool swimming, bool sprinting, float dt)
        {
            if (dt <= 0f) return;

            // Bob: one vertical dip per step, one lateral sway per stride.
            float targetWeight = walking ? Mathf.Clamp01(planarSpeed / 1.4f) : 0f;
            bobWeight = Mathf.MoveTowards(bobWeight, targetWeight, dt * 4f);
            if (walking) bobPhase += planarSpeed / stepLength * Mathf.PI * dt;
            float vertical = -Mathf.Abs(Mathf.Sin(bobPhase)) * bobHeight * bobWeight;
            float lateral = Mathf.Sin(bobPhase * 0.5f) * bobSway * bobWeight;
            float roll = Mathf.Sin(bobPhase * 0.5f) * bobRoll * bobWeight;

            // Landing dip: critically damped spring back to zero.
            float accel = -landStiffness * landOffset - landDamping * landVelocity;
            landVelocity += accel * dt;
            landOffset += landVelocity * dt;
            landOffset = Mathf.Clamp(landOffset, -0.25f, 0.05f);

            // Underwater: slow drifting sway.
            swimWeight = Mathf.MoveTowards(swimWeight, swimming ? 1f : 0f, dt * 1.5f);
            float t = Time.time;
            Vector3 swimOffset = new Vector3(Mathf.Sin(t * 0.7f) * 0.03f, Mathf.Sin(t * 0.9f + 1.3f) * 0.04f, 0f) * swimWeight;
            float swimRoll = Mathf.Sin(t * 0.55f) * 2.5f * swimWeight;

            // Trauma shake (squared for a nice falloff) plus ambient rumble.
            trauma = Mathf.Max(0f, trauma - traumaDecay * dt);
            float shake = trauma * trauma + AmbientRumble * 0.04f;
            float n = t * shakeFrequency;
            Vector3 shakeAngles = new Vector3(
                maxShakeAngles.x * shake * Noise(seed, n),
                maxShakeAngles.y * shake * Noise(seed + 17f, n),
                maxShakeAngles.z * shake * Noise(seed + 41f, n));
            Vector3 shakeOffset = new Vector3(Noise(seed + 7f, n), Noise(seed + 29f, n), 0f) * (maxShakeOffset * shake);

            transform.localPosition = new Vector3(lateral, vertical + landOffset, 0f) + swimOffset + shakeOffset;
            transform.localRotation = Quaternion.Euler(shakeAngles.x, shakeAngles.y, roll + swimRoll + shakeAngles.z);

            if (cam != null)
            {
                float fov = baseFov + (sprinting ? sprintFovBoost : 0f) - swimWeight * 2f;
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-6f * dt));
            }
        }

        private static float Noise(float s, float t) => Mathf.PerlinNoise(s, t) * 2f - 1f;
    }
}

using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Procedural first-person camera motion layered on the camera pivot: heavy-boot head bob, landing dip (spring),
    /// slow underwater sway, sprint FOV, and trauma-based shake (impacts, creaks, monsters). Purely local, no allocations.
    /// The bob follows the boots (playtest pass B2, AN-008): its phase comes from the animation's heel strikes, lowest at
    /// contact and highest at mid-stance, with a short boot-impact dip; it falls back to a speed-driven phase when no
    /// gait is available. Comfort scales (0..1) for bob and shake come from PlayerPrefs.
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
        [SerializeField] private float landDamping = 23.7f;          // 2 * sqrt(k): critically damped, no overshoot

        [Header("Shake")]
        [SerializeField] private float traumaDecay = 1.1f;
        [SerializeField] private Vector3 maxShakeAngles = new Vector3(2.5f, 2f, 3.5f);
        [SerializeField] private float maxShakeOffset = 0.01f;       // rotation does the work; 1 cm keeps clear of walls
        [SerializeField] private float shakeFrequency = 22f;

        [Header("Field of view")]
        [SerializeField] private float baseFov = 72f;
        [SerializeField] private float sprintFovBoost = 4f;

        /// <summary>Comfort settings (0..1): head bob and camera shake. Persisted by the settings page.</summary>
        public static float BobScale = 1f;
        public static float ShakeScale = 1f;

        private Camera cam;
        private float gaitPhase;
        private bool gaitValid;
        private int gaitFoot;
        private float impactT = 1f;
        private float impactStrength;
        private float trauma;
        private float bobPhase;
        private float bobWeight;
        private float landOffset;
        private float landVelocity;
        private float swimWeight;
        private float seed;
        private Vector3 blendFromPos;
        private Quaternion blendFromRot = Quaternion.identity;
        private float blendT = 1f;
        private float blendDuration = 0.45f;

        public float BaseFov
        {
            get => baseFov;
            set => baseFov = value;
        }

        // Terminal focus (playtest pass C): the camera eases onto a world pose (square to a CRT) and back.
        private Vector3 focusPos;
        private Quaternion focusRot = Quaternion.identity;
        private float focusWeight;
        private float focusTarget;
        private float focusSpeed = 2.5f;

        public bool IsFocused => focusTarget > 0.5f;

        /// <summary>Ease the camera onto a world pose over the given time (smoothstep), holding it there until
        /// <see cref="Unfocus"/>; bob and shake fade out while focused.</summary>
        public void Focus(Vector3 worldPosition, Quaternion worldRotation, float seconds)
        {
            focusPos = worldPosition;
            focusRot = worldRotation;
            focusTarget = 1f;
            focusSpeed = 1f / Mathf.Max(0.05f, seconds);
        }

        public void Unfocus(float seconds)
        {
            focusTarget = 0f;
            focusSpeed = 1f / Mathf.Max(0.05f, seconds);
        }

        private void Awake()
        {
            cam = GetComponent<Camera>();
            seed = Random.value * 100f;
            BobScale = GameSettings.HeadBob;
            ShakeScale = GameSettings.CameraShake;
        }

        /// <summary>Gait phase from the boots: 0 at a heel strike, 1 at the next; foot -1 left / +1 right.</summary>
        public void SetGait(float phase, bool valid, int foot)
        {
            gaitPhase = phase;
            gaitValid = valid;
            gaitFoot = foot;
        }

        /// <summary>A boot coming down: a 60 ms raised-cosine dip on top of the bob.</summary>
        public void Footfall(float strength)
        {
            impactT = 0f;
            impactStrength = 0.6f + 0.4f * Mathf.Clamp01(strength);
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

        /// <summary>
        /// Eases the camera from a world pose it just left to wherever it should now be, so a teleport-style pose change
        /// (sitting down at or leaving the helm) reads as a short move instead of a cut. Call after the new pose is set.
        /// The start pose is stored in the parent's space, so it rides along with a moving sub.
        /// </summary>
        public void BeginBlend(Vector3 fromWorldPosition, Quaternion fromWorldRotation, float seconds = 0.45f)
        {
            Transform parent = transform.parent;
            if (parent == null) return;
            blendFromPos = parent.InverseTransformPoint(fromWorldPosition);
            blendFromRot = Quaternion.Inverse(parent.rotation) * fromWorldRotation;
            blendDuration = Mathf.Max(0.05f, seconds);
            blendT = 0f;
        }

        public void Tick(float planarSpeed, bool walking, bool swimming, bool sprinting, float dt)
        {
            if (dt <= 0f) return;

            // Bob: lowest at each heel strike, highest at mid-stance; the head sways over the stance foot.
            float targetWeight = walking ? Mathf.Clamp01(planarSpeed / 1.1f) * BobScale : 0f;
            bobWeight = Mathf.MoveTowards(bobWeight, targetWeight, dt * 4f);
            float vertical, lateral, roll;
            if (gaitValid)
            {
                float p = Mathf.Clamp01(gaitPhase);
                vertical = -bobHeight * bobWeight * (1f + Mathf.Cos(2f * Mathf.PI * p)) * 0.5f;
                float side = gaitFoot * Mathf.Sin(Mathf.PI * p);
                lateral = bobSway * bobWeight * side;
                roll = -bobRoll * bobWeight * side;
                bobPhase = Mathf.PI * p;
            }
            else
            {
                if (walking) bobPhase += planarSpeed / stepLength * Mathf.PI * dt;
                vertical = -bobHeight * bobWeight * (1f + Mathf.Cos(2f * bobPhase)) * 0.5f;
                lateral = Mathf.Sin(bobPhase * 0.5f) * bobSway * bobWeight;
                roll = Mathf.Sin(bobPhase * 0.5f) * bobRoll * bobWeight;
            }

            if (impactT < 1f)
            {
                impactT = Mathf.Min(1f, impactT + dt / 0.06f);
                vertical -= 0.3f * bobHeight * impactStrength * BobScale * 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * impactT));
            }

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
            float shake = (trauma * trauma + AmbientRumble * 0.04f) * ShakeScale;
            float n = t * shakeFrequency;
            Vector3 shakeAngles = new Vector3(
                maxShakeAngles.x * shake * Noise(seed, n),
                maxShakeAngles.y * shake * Noise(seed + 17f, n),
                maxShakeAngles.z * shake * Noise(seed + 41f, n));
            Vector3 shakeOffset = new Vector3(Noise(seed + 7f, n), Noise(seed + 29f, n), 0f) * (maxShakeOffset * shake);

            Vector3 localPos = new Vector3(lateral, vertical + landOffset, 0f) + swimOffset + shakeOffset;
            Quaternion localRot = Quaternion.Euler(shakeAngles.x, shakeAngles.y, roll + swimRoll + shakeAngles.z);
            if (blendT < 1f)
            {
                blendT = Mathf.Min(1f, blendT + dt / blendDuration);
                float e = blendT * blendT * (3f - 2f * blendT);
                localPos = Vector3.Lerp(blendFromPos, localPos, e);
                localRot = Quaternion.Slerp(blendFromRot, localRot, e);
            }

            focusWeight = Mathf.MoveTowards(focusWeight, focusTarget, Time.unscaledDeltaTime * focusSpeed);
            if (focusWeight > 0f && transform.parent != null)
            {
                Transform parent = transform.parent;
                float e = focusWeight * focusWeight * (3f - 2f * focusWeight);
                localPos = Vector3.Lerp(localPos, parent.InverseTransformPoint(focusPos), e);
                localRot = Quaternion.Slerp(localRot, Quaternion.Inverse(parent.rotation) * focusRot, e);
            }

            transform.localPosition = localPos;
            transform.localRotation = localRot;

            if (cam != null)
            {
                baseFov = GameSettings.VerticalFov;
                float fov = baseFov + (sprinting ? sprintFovBoost : 0f) - swimWeight * 2f;
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, 1f - Mathf.Exp(-6f * dt));
            }
        }

        private static float Noise(float s, float t) => Mathf.PerlinNoise(s, t) * 2f - 1f;
    }
}

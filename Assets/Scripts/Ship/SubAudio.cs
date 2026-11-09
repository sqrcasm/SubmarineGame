using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The submarine's living soundscape: engine drone and propeller wash loops driven by throttle and speed, a
    /// constant electrical hum, and the scattered hull creaks, groans and drips that get more frequent with depth and
    /// hard manoeuvres. Feeds the camera's ambient rumble for players aboard.
    /// </summary>
    public class SubAudio : MonoBehaviour
    {
        [SerializeField] private AudioSource engineLoop;
        [SerializeField] private AudioSource propLoop;
        [SerializeField] private AudioSource humLoop;
        [SerializeField] private AudioSource flowLoop;
        [SerializeField] private Transform dripAnchor;
        [SerializeField] private Vector3 creakArea = new Vector3(3.6f, 2.4f, 16f);
        [SerializeField] private Vector2 creakInterval = new Vector2(7f, 18f);
        [SerializeField] private Vector2 dripInterval = new Vector2(2.5f, 8f);
        [SerializeField] private float depthForMaxCreaks = 150f;

        private SubmarineVessel vessel;
        private float creakTimer;
        private float dripTimer;
        private float engineLevel;
        private float lastYaw;
        private bool wroteRumble;

        private void Awake()
        {
            vessel = GetComponentInParent<SubmarineVessel>();
            creakTimer = Random.Range(creakInterval.x, creakInterval.y);
            dripTimer = Random.Range(dripInterval.x, dripInterval.y);
            lastYaw = transform.eulerAngles.y;
        }

        private void OnDisable()
        {
            CameraRig.AmbientRumble = 0f;
        }

        private void Update()
        {
            if (vessel == null || !vessel.IsSpawned) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            bool power = vessel.HasPower;
            float throttle = Mathf.Abs(vessel.ThrottleVisual);
            float vertical = Mathf.Abs(vessel.VerticalVisual);
            float speed01 = Mathf.Clamp01(Mathf.Abs(vessel.ForwardSpeed) / Mathf.Max(1f, vessel.Stats.maxSpeed));
            float running = power && !vessel.IsDocked ? 1f : power ? 0.35f : 0f;
            engineLevel = Mathf.MoveTowards(engineLevel, running, dt * 0.6f);

            SetLoop(engineLoop, engineLevel * Mathf.Lerp(0.18f, 0.55f, Mathf.Max(throttle, vertical * 0.6f)), Mathf.Lerp(0.78f, 1.22f, throttle) * Mathf.Lerp(0.6f, 1f, engineLevel));
            SetLoop(propLoop, speed01 * 0.5f + throttle * 0.15f * engineLevel, Mathf.Lerp(0.7f, 1.15f, speed01));
            SetLoop(humLoop, power ? 0.22f : 0f, 1f);
            SetLoop(flowLoop, speed01 * speed01 * 0.6f, Mathf.Lerp(0.8f, 1.1f, speed01));

            // Stress events: depth pressure plus turning effort.
            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)) / dt;
            lastYaw = yaw;
            float depth01 = Mathf.Clamp01(vessel.Depth / depthForMaxCreaks);
            float stress = 1f + depth01 * 2f + Mathf.Clamp01(yawRate / 15f) * 1.5f;
            creakTimer -= dt * stress;
            if (creakTimer <= 0f)
            {
                creakTimer = Random.Range(creakInterval.x, creakInterval.y);
                Vector3 local = new Vector3(Random.Range(-0.5f, 0.5f) * creakArea.x, Random.Range(0.2f, 1f) * creakArea.y * 0.5f, Random.Range(-0.5f, 0.5f) * creakArea.z);
                SfxId id = Random.value < 0.25f + depth01 * 0.3f ? SfxId.MetalGroan : SfxId.MetalCreak;
                AudioDirector.PlayOneShot(id, transform.TransformPoint(local), Random.Range(0.35f, 0.8f), transform);
                if (vessel.IsLocalAboard()) CameraRig.Shake(id == SfxId.MetalGroan ? 0.12f : 0.04f);
            }

            dripTimer -= dt;
            if (dripTimer <= 0f && dripAnchor != null)
            {
                dripTimer = Random.Range(dripInterval.x, dripInterval.y) / (1f + depth01);
                AudioDirector.PlayOneShot(SfxId.Drip, dripAnchor.position, Random.Range(0.4f, 0.8f), dripAnchor);
            }

            if (vessel.IsLocalAboard())
            {
                CameraRig.AmbientRumble = engineLevel * (0.25f + 0.5f * throttle) + speed01 * 0.4f;
                wroteRumble = true;
            }
            else if (wroteRumble)
            {
                CameraRig.AmbientRumble = 0f;
                wroteRumble = false;
            }
        }

        private static void SetLoop(AudioSource source, float volume, float pitch)
        {
            if (source == null || source.clip == null) return;
            source.volume = volume;
            source.pitch = pitch;
            if (volume > 0.001f && !source.isPlaying && source.isActiveAndEnabled) source.Play();
            else if (volume <= 0.001f && source.isPlaying) source.Stop();
        }
    }
}

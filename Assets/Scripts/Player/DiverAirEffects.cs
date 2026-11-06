using SubGame.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SubGame
{
    /// <summary>
    /// What the air running out does to the local diver's eyes and ears (milestone 3, GameplayLoop §6.1). Two global
    /// volumes of its own, over the depth looks: the tunnel (a closing vignette and draining colour) follows
    /// <see cref="DiverBreath.Narrowing"/>, with a slow throb while the cabin is stale; the blackout takes the picture to
    /// black once the diver collapses, and gives it back over two seconds when they come to. When the diver's own air cuts
    /// off (on the banks one moment, the bottle or a stale cabin the next) the helmet's hiss stops, and opening the bottle
    /// cracks its valve. The owner's diver only; nothing here is networked.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DiverAirEffects : MonoBehaviour
    {
        private DiverController diver;
        private Volume tunnel, blackout;
        private float shownNarrowing, shownBlack;
        private BreathMode lastMode = BreathMode.Free;
        private float valveAt = -1f;

        /// <summary>The tunnel's and the blackout's weights right now (the playtest bot reads them).</summary>
        public float Narrowing => shownNarrowing;
        public float Black => shownBlack;

        private void Awake() => diver = GetComponent<DiverController>();

        private void OnEnable()
        {
            tunnel = MakeVolume("AirTunnel", 50f, p =>
            {
                Vignette v = p.Add<Vignette>(true);
                v.color.Override(Color.black);
                v.intensity.Override(0.95f);
                v.smoothness.Override(0.6f);
                v.rounded.Override(true);
                ColorAdjustments c = p.Add<ColorAdjustments>(true);
                c.saturation.Override(-65f);
                c.contrast.Override(12f);
                c.postExposure.Override(-0.6f);
            });
            blackout = MakeVolume("AirBlackout", 51f, p =>
            {
                ColorAdjustments c = p.Add<ColorAdjustments>(true);
                c.postExposure.Override(-14f);
                c.saturation.Override(-100f);
            });
        }

        private void OnDisable()
        {
            Kill(ref tunnel);
            Kill(ref blackout);
        }

        private static Volume MakeVolume(string name, float priority, System.Action<VolumeProfile> setup)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.priority = priority;
            v.weight = 0f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.hideFlags = HideFlags.DontSave;
            setup(profile);
            v.profile = profile;
            return v;
        }

        private static void Kill(ref Volume v)
        {
            if (v == null) return;
            if (v.profile != null) Destroy(v.profile);
            Destroy(v.gameObject);
            v = null;
        }

        private void Update()
        {
            if (diver == null || tunnel == null || blackout == null) return;
            float dt = Time.deltaTime;
            GameConfig config = GameSession.ActiveConfig;
            DiverBreath breath = diver.Breath;

            // The tunnel: a slow throb while the cabin is stale (the headache), closing as the distress builds.
            float target = breath.Narrowing(config);
            if (breath.mode == BreathMode.Stale && !breath.BlackedOut) target = Mathf.Clamp01(target + 0.05f * Mathf.Sin(Time.time * 2f * Mathf.PI * 0.9f));
            shownNarrowing = Mathf.MoveTowards(shownNarrowing, target, dt / (target > shownNarrowing ? 1.5f : 3f));
            tunnel.weight = shownNarrowing;

            bool down = diver.IsDead || breath.BlackedOut;
            shownBlack = Mathf.MoveTowards(shownBlack, down ? 1f : 0f, dt / (down ? 1.2f : 2f));
            blackout.weight = shownBlack;

            // The diver's own air cut off: the helmet's hiss stops; then the bottle's valve, a beat later.
            if (breath.mode != lastMode)
            {
                if (lastMode == BreathMode.Free && (breath.mode == BreathMode.Bottle || breath.mode == BreathMode.Stale))
                    AudioDirector.PlayOneShot(SfxId.AirCutOff, diver.CameraTransform.position);
                if (breath.mode == BreathMode.Bottle) valveAt = Time.time + 0.8f;
                lastMode = breath.mode;
            }

            if (valveAt > 0f && Time.time >= valveAt)
            {
                valveAt = -1f;
                if (breath.mode == BreathMode.Bottle) AudioDirector.PlayOneShot(SfxId.BottleValve, diver.CameraTransform.position);
            }
        }
    }
}

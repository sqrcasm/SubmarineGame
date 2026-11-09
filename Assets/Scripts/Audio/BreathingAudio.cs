using SubGame.Core;
using UnityEngine;
using UnityEngine.Audio;

namespace SubGame
{
    /// <summary>
    /// The local diver's breathing inside the helmet (playtest AU-004, pass E1). Three seamless loops on the banks' air
    /// (make_audio.py: calm 14/min, exertion 26/min, fear 32/min, each with the free-flow supply hissing under it) crossfade
    /// by how hard the diver has been moving and how frightened they are (a dread cue or a passing silhouette, the hull
    /// failing). Milestone 3 adds two with no free flow: the bail-out bottle (20/min, the demand valve cracking open on
    /// each breath) and laboured breathing (30/min, ragged) for a stale cabin, the bottle's last quarter, drowning and
    /// whatever distress is left. Only the owner hears their own helmet: 2D, under everything else, and louder as the air
    /// fails. The breath phase and depth are published for the animation's breathing layer (DiverBreathing).
    /// </summary>
    public sealed class BreathingAudio : MonoBehaviour
    {
        private const int Calm = 0, Exert = 1, Fear = 2, Bottle = 3, Labored = 4, Count = 5;
        // Cycle lengths match the loops' breath rates; the loops are rendered with exact cycles.
        private static readonly float[] Cycle = { 60f / 14f, 60f / 26f, 60f / 32f, 60f / 20f, 60f / 30f };

        [SerializeField] private AudioClip calm;
        [SerializeField] private AudioClip exert;
        [SerializeField] private AudioClip fear;
        [Tooltip("Milestone 3: breathing from the bail-out bottle (no free flow).")]
        [SerializeField] private AudioClip bottle;
        [Tooltip("Milestone 3: laboured breathing in a stale cabin, or drowning.")]
        [SerializeField] private AudioClip labored;
        [SerializeField] private AudioMixerGroup output;
        // Measured short-term loudness (loudness.json: -15.2 / -15.8 / -18.4 dB) brought to -29 / -26 / -24 dB.
        [SerializeField] private float calmVolume = 0.2f;
        [SerializeField] private float exertVolume = 0.31f;
        [SerializeField] private float fearVolume = 0.52f;
        // Milestone 3: the bottle sits a little over calm (-27 dB); laboured breathing is the loudest thing in the helmet,
        // -22 dB rising to -18 dB at its worst ("the breathing gets loud", GameplayLoop §6.1).
        [SerializeField] private float bottleVolume = 0.28f;
        [SerializeField] private float laboredVolume = 0.62f;

        private AudioSource[] sources;
        private readonly float[] weight = new float[Count];
        private float exertion;
        private float fright;
        private float labour;

        /// <summary>The breath the local diver is taking: 0 at the start of an inhale, 1 at the end of the cycle.</summary>
        public static float Phase { get; private set; }
        /// <summary>Breaths per minute right now (blended).</summary>
        public static float Rate { get; private set; } = 14f;
        /// <summary>How deep the breaths are (0.6 calm .. 1 hard), for the animation layer.</summary>
        public static float Depth { get; private set; } = 0.6f;
        public static bool Active { get; private set; }
        /// <summary>Which loop leads now (playtest diagnostics): calm, exert, fear, bottle or labored.</summary>
        public static string Lead { get; private set; } = "calm";

        public void Configure(AudioClip calmLoop, AudioClip exertLoop, AudioClip fearLoop, AudioMixerGroup group)
        {
            calm = calmLoop;
            exert = exertLoop;
            fear = fearLoop;
            output = group;
        }

        /// <summary>The milestone 3 loops (AudioAssets.WireBreathing).</summary>
        public void ConfigureAir(AudioClip bottleLoop, AudioClip laboredLoop)
        {
            bottle = bottleLoop;
            labored = laboredLoop;
        }

        private void OnEnable()
        {
            if (sources == null)
            {
                sources = new AudioSource[Count];
                AudioClip[] clips = { calm, exert, fear, bottle, labored };
                for (int i = 0; i < Count; i++)
                {
                    var src = gameObject.AddComponent<AudioSource>();
                    src.clip = clips[i];
                    src.loop = true;
                    src.playOnAwake = false;
                    src.spatialBlend = 0f;
                    src.bypassReverbZones = true;       // the helmet is its own little room
                    src.outputAudioMixerGroup = output;
                    src.volume = 0f;
                    src.priority = 40;
                    sources[i] = src;
                }
            }

            for (int i = 0; i < Count; i++) weight[i] = i == Calm ? 1f : 0f;
            for (int i = 0; i < Count; i++)
            {
                if (sources[i].clip == null) continue;
                sources[i].time = 0f;
                sources[i].Play();
            }

            Active = true;
        }

        private void OnDisable()
        {
            if (sources != null)
            {
                foreach (AudioSource s in sources)
                {
                    if (s != null) s.Stop();
                }
            }

            Active = false;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            DiverController me = DiverController.Local;
            if (me == null || me.gameObject != gameObject)
            {
                SetVolumes(0f);
                return;
            }

            // Exertion climbs over ~6 s of trotting or swimming hard and takes ~25 s to settle again.
            bool working = me.IsSprinting && !me.IsSeated;
            exertion = Mathf.MoveTowards(exertion, working ? 1f : 0f, dt / (working ? 6f : 25f));
            // Fright: a dread cue or a silhouette spikes it, a failing hull keeps it up; it fades over ~20 s.
            float sinceCue = Time.time - ThreatDirector.LastCueTime;
            float cue = sinceCue < 4f ? 1f : 0f;
            SubmarineVessel sub = SubmarineVessel.Main;
            float hull = sub != null && me.CurrentInterior != null && sub.Hull01 < 0.35f ? 0.7f : 0f;
            float target = Mathf.Max(cue, hull);
            fright = target > fright ? Mathf.MoveTowards(fright, target, dt / 1.5f) : Mathf.MoveTowards(fright, target, dt / 20f);

            // The air (milestone 3): on the banks the free-flow loops play; on the bottle, in a stale cabin or drowning, the
            // ones with no air moving in the helmet.
            DiverBreath breath = me.Breath;
            GameConfig config = GameSession.ActiveConfig;
            float wantLabour = breath.Labour(config);
            labour = Mathf.MoveTowards(labour, wantLabour, dt / (wantLabour > labour ? 1.2f : 4f));
            bool onBanks = breath.mode == BreathMode.Free;
            float wLabored = onBanks ? Mathf.SmoothStep(0f, 1f, labour) * 0.85f : breath.mode == BreathMode.Bottle ? Mathf.SmoothStep(0f, 1f, labour) : 1f;
            float wBottle = breath.mode == BreathMode.Bottle ? 1f - wLabored : 0f;
            float wFree = Mathf.Max(0f, 1f - wLabored - wBottle);
            float wFear = wFree * Mathf.SmoothStep(0f, 1f, fright);
            float wExert = (wFree - wFear) * Mathf.SmoothStep(0f, 1f, exertion);
            float wCalm = Mathf.Max(0f, wFree - wFear - wExert);
            Blend(Calm, wCalm, dt);
            Blend(Exert, wExert, dt);
            Blend(Fear, wFear, dt);
            Blend(Bottle, wBottle, dt);
            Blend(Labored, wLabored, dt);

            float master = GameSettings.EffectsVolume * (me.IsDead ? 0f : 1f);
            sources[Calm].volume = Mathf.Sqrt(weight[Calm]) * calmVolume * master;    // equal-power crossfade
            sources[Exert].volume = Mathf.Sqrt(weight[Exert]) * exertVolume * master;
            sources[Fear].volume = Mathf.Sqrt(weight[Fear]) * fearVolume * master;
            sources[Bottle].volume = Mathf.Sqrt(weight[Bottle]) * bottleVolume * master;
            sources[Labored].volume = Mathf.Sqrt(weight[Labored]) * laboredVolume * (0.65f + 0.35f * labour) * master;

            int lead = Calm;
            for (int i = 1; i < Count; i++)
                if (weight[i] > weight[lead]) lead = i;
            AudioSource s = sources[lead];
            if (s.clip != null)
            {
                Phase = Mathf.Repeat(s.time, Cycle[lead]) / Cycle[lead];
                Rate = 60f / Cycle[lead];
            }

            Lead = lead == Calm ? "calm" : lead == Exert ? "exert" : lead == Fear ? "fear" : lead == Bottle ? "bottle" : "labored";
            Depth = 0.6f + 0.4f * Mathf.Max(Mathf.Max(weight[Exert], weight[Fear]), weight[Labored]);
        }

        /// <summary>Weights follow their targets over about half a second (the switch to the bottle is quick, not a cut).</summary>
        private void Blend(int i, float target, float dt) => weight[i] = Mathf.MoveTowards(weight[i], target, dt / 0.5f);

        private void SetVolumes(float v)
        {
            if (sources == null) return;
            foreach (AudioSource s in sources) s.volume = v;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Phase = 0f;
            Rate = 14f;
            Depth = 0.6f;
            Active = false;
            Lead = "calm";
        }
    }
}

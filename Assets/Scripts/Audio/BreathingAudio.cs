using UnityEngine;
using UnityEngine.Audio;

namespace SubGame
{
    /// <summary>
    /// The local diver's breathing inside the helmet (playtest AU-004, pass E1). Three seamless loops (make_audio.py:
    /// calm 14/min, exertion 26/min, fear 32/min) crossfade by how hard the diver has been moving and how frightened they
    /// are (a dread cue or a passing silhouette, the hull failing). Only the owner hears their own helmet: 2D, quiet, under
    /// everything else. The breath phase and depth are published for the animation's breathing layer (DiverBreathing).
    /// </summary>
    public sealed class BreathingAudio : MonoBehaviour
    {
        // Cycle lengths match the loops' breath rates; the calm and exertion loops are rendered with exact cycles.
        private static readonly float[] Cycle = { 60f / 14f, 60f / 26f, 60f / 32f };

        [SerializeField] private AudioClip calm;
        [SerializeField] private AudioClip exert;
        [SerializeField] private AudioClip fear;
        [SerializeField] private AudioMixerGroup output;
        // Measured short-term loudness (loudness.json: -15.2 / -15.8 / -18.4 dB) brought to -29 / -26 / -24 dB.
        [SerializeField] private float calmVolume = 0.2f;
        [SerializeField] private float exertVolume = 0.31f;
        [SerializeField] private float fearVolume = 0.52f;

        private AudioSource[] sources;
        private readonly float[] weight = new float[3];
        private float exertion;
        private float fright;

        /// <summary>The breath the local diver is taking: 0 at the start of an inhale, 1 at the end of the cycle.</summary>
        public static float Phase { get; private set; }
        /// <summary>Breaths per minute right now (blended).</summary>
        public static float Rate { get; private set; } = 14f;
        /// <summary>How deep the breaths are (0.6 calm .. 1 hard), for the animation layer.</summary>
        public static float Depth { get; private set; } = 0.6f;
        public static bool Active { get; private set; }

        public void Configure(AudioClip calmLoop, AudioClip exertLoop, AudioClip fearLoop, AudioMixerGroup group)
        {
            calm = calmLoop;
            exert = exertLoop;
            fear = fearLoop;
            output = group;
        }

        private void OnEnable()
        {
            if (sources == null)
            {
                sources = new AudioSource[3];
                AudioClip[] clips = { calm, exert, fear };
                for (int i = 0; i < 3; i++)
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

            weight[0] = 1f;
            for (int i = 0; i < 3; i++)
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

            float wFear = Mathf.SmoothStep(0f, 1f, fright);
            float wExert = (1f - wFear) * Mathf.SmoothStep(0f, 1f, exertion);
            float wCalm = 1f - wFear - wExert;
            weight[0] = wCalm;
            weight[1] = wExert;
            weight[2] = wFear;

            float master = GameSettings.EffectsVolume * (me.IsDead ? 0f : 1f);
            sources[0].volume = Mathf.Sqrt(wCalm) * calmVolume * master;    // equal-power crossfade
            sources[1].volume = Mathf.Sqrt(wExert) * exertVolume * master;
            sources[2].volume = Mathf.Sqrt(wFear) * fearVolume * master;

            int lead = wFear > wExert && wFear > wCalm ? 2 : wExert > wCalm ? 1 : 0;
            AudioSource s = sources[lead];
            if (s.clip != null)
            {
                Phase = Mathf.Repeat(s.time, Cycle[lead]) / Cycle[lead];
                Rate = 60f / Cycle[lead];
            }

            Depth = 0.6f + 0.4f * Mathf.Max(wExert, wFear);
        }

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
        }
    }
}

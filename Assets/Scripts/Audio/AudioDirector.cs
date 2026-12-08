using System;
using UnityEngine;
using UnityEngine.Audio;

namespace SubGame
{
    /// <summary>
    /// Pooled one-shot playback (no per-play allocation) and the mixer snapshot state machine:
    /// Interior (aboard / station halls), Exterior (open air), Underwater (diver in the water, everything muffled).
    /// Playtest AU-002: each space also has its own reverb, from a reverb zone that rides on the listener: a long
    /// metallic hall in the station, a short boxy steel room aboard, a dark low-passed wash in the water. UI and the
    /// ambience beds (which carry their own space) bypass it.
    /// </summary>
    [DefaultExecutionOrder(-150)]
    public class AudioDirector : MonoBehaviour
    {
        public enum Space
        {
            Interior,
            Exterior,
            Underwater,
        }

        public static AudioDirector Instance { get; private set; }

        [SerializeField] private SfxLibrary library;
        [SerializeField] private AudioMixer mixer;
        [SerializeField] private AudioMixerSnapshot interiorSnapshot;
        [SerializeField] private AudioMixerSnapshot exteriorSnapshot;
        [SerializeField] private AudioMixerSnapshot underwaterSnapshot;
        [SerializeField] private AudioMixerGroup uiGroup;
        [SerializeField] private int voices = 28;
        [SerializeField] private float snapshotBlend = 0.5f;

        private SfxLibrary.Entry[] table;
        private float[] lastPlayed;
        private AudioSource[] pool;
        private Transform[] follow;
        private Vector3[] followOffset;
        private int cursor;
        private Space current = Space.Exterior;
        private bool hasSpace;
        private enum Room { None, StationHall, SubInterior, Water }
        private AudioReverbZone reverb;
        private Room room = Room.None;

        public Space ListenerSpace => current;
        public AudioMixer Mixer => mixer;

        private void Awake()
        {
            Instance = this;
            int size = 0;
            foreach (int v in Enum.GetValues(typeof(SfxId))) size = Mathf.Max(size, v + 1);
            table = new SfxLibrary.Entry[size];
            lastPlayed = new float[size];
            if (library != null)
            {
                foreach (SfxLibrary.Entry e in library.Entries)
                {
                    if (e != null && (int)e.id > 0 && (int)e.id < size) table[(int)e.id] = e;
                }
            }

            pool = new AudioSource[voices];
            follow = new Transform[voices];
            followOffset = new Vector3[voices];
            for (int i = 0; i < voices; i++)
            {
                var go = new GameObject("Voice_" + i);
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.dopplerLevel = 0f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                pool[i] = src;
            }

            var zone = new GameObject("ListenerReverb");
            zone.transform.SetParent(transform, false);
            reverb = zone.AddComponent<AudioReverbZone>();
            reverb.minDistance = 500f;   // it follows the listener, so the listener is always well inside it
            reverb.maxDistance = 520f;
            reverb.reverbPreset = AudioReverbPreset.Off;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static void PlayOneShot(SfxId id, Vector3 position, float volume = 1f, Transform followTarget = null)
        {
            if (Instance != null) Instance.Play(id, position, volume, followTarget, false);
        }

        /// <param name="throughPause">Plays even while solo play has the listener paused (the manual's pages turn over
        /// a paused world).</param>
        public static void PlayUI(SfxId id, float volume = 1f, bool throughPause = false)
        {
            if (Instance != null) Instance.Play(id, Vector3.zero, volume, null, true, throughPause);
        }

        /// <summary>Whether a sound is in the library with clips to play (the playtests check a new one is wired).</summary>
        public static bool CanPlay(SfxId id)
        {
            if (Instance == null || Instance.table == null) return false;
            int index = (int)id;
            if (index <= 0 || index >= Instance.table.Length) return false;
            SfxLibrary.Entry e = Instance.table[index];
            return e != null && e.clips != null && e.clips.Length > 0 && e.clips[0] != null;
        }

        private void Play(SfxId id, Vector3 position, float volume, Transform followTarget, bool ui, bool throughPause = false)
        {
            int index = (int)id;
            if (index <= 0 || index >= table.Length) return;
            SfxLibrary.Entry e = table[index];
            if (e == null || e.clips == null || e.clips.Length == 0) return;
            float now = Time.unscaledTime;
            if (now - lastPlayed[index] < e.cooldown) return;
            lastPlayed[index] = now;

            AudioSource src = NextVoice();
            int voice = cursor;
            AudioClip clip = e.clips.Length == 1 ? e.clips[0] : e.clips[UnityEngine.Random.Range(0, e.clips.Length)];
            src.transform.position = position;
            src.clip = clip;
            src.volume = e.volume * volume * (ui ? GameSettings.InterfaceVolume : GameSettings.EffectsVolume);
            src.pitch = UnityEngine.Random.Range(e.pitch.x, e.pitch.y);
            src.spatialBlend = ui ? 0f : e.spatialBlend;
            src.minDistance = e.minDistance;
            src.maxDistance = e.maxDistance;
            src.outputAudioMixerGroup = ui && uiGroup != null ? uiGroup : e.group;
            src.bypassReverbZones = ui;
            src.ignoreListenerPause = throughPause;
            follow[voice] = followTarget;
            followOffset[voice] = followTarget != null ? followTarget.InverseTransformPoint(position) : Vector3.zero;
            src.Play();
        }

        private AudioSource NextVoice()
        {
            // Prefer an idle voice; otherwise steal the oldest (round robin).
            for (int i = 0; i < pool.Length; i++)
            {
                cursor = (cursor + 1) % pool.Length;
                if (!pool[cursor].isPlaying) return pool[cursor];
            }

            cursor = (cursor + 1) % pool.Length;
            pool[cursor].Stop();
            return pool[cursor];
        }

        private void LateUpdate()
        {
            for (int i = 0; i < pool.Length; i++)
            {
                Transform f = follow[i];
                if (f == null) continue;
                if (!pool[i].isPlaying)
                {
                    follow[i] = null;
                    continue;
                }

                pool[i].transform.position = f.TransformPoint(followOffset[i]);
            }

            Space space = EvaluateSpace();
            if (!hasSpace || space != current)
            {
                hasSpace = true;
                current = space;
                AudioMixerSnapshot snap = space == Space.Interior ? interiorSnapshot : space == Space.Underwater ? underwaterSnapshot : exteriorSnapshot;
                if (snap != null) snap.TransitionTo(snapshotBlend);
            }

            UpdateReverb(space);
        }

        private void UpdateReverb(Space space)
        {
            DiverController local = DiverController.Local;
            if (reverb == null || local == null) return;
            reverb.transform.position = local.CameraTransform.position;
            Room want = space == Space.Underwater ? Room.Water
                : local.CurrentInterior != null ? Room.SubInterior
                : space == Space.Interior ? Room.StationHall
                : Room.None;
            if (want == room) return;
            room = want;
            switch (room)
            {
                case Room.StationHall:
                    // A 20 x 36 x 8 m steel hall: about 3.4 s, bright early reflections, the highs dying first.
                    SetUser(-1000, -300, 3.4f, 0.6f, -900, 0.025f, -500, 0.035f, 85f, 100f);
                    break;
                case Room.SubInterior:
                    // A steel tube a few metres long: short and boxy, with a ring to it.
                    SetUser(-1100, -200, 0.85f, 0.75f, -300, 0.004f, -200, 0.008f, 70f, 90f);
                    break;
                case Room.Water:
                    reverb.reverbPreset = AudioReverbPreset.Underwater;
                    break;
                default:
                    reverb.reverbPreset = AudioReverbPreset.Off;
                    break;
            }
        }

        private void SetUser(int roomLevel, int roomHF, float decay, float decayHFRatio, int reflections, float reflectionsDelay, int reverbLevel,
            float reverbDelay, float diffusion, float density)
        {
            reverb.reverbPreset = AudioReverbPreset.User;
            reverb.room = roomLevel;
            reverb.roomHF = roomHF;
            reverb.decayTime = decay;
            reverb.decayHFRatio = decayHFRatio;
            reverb.reflections = reflections;
            reverb.reflectionsDelay = reflectionsDelay;
            reverb.reverb = reverbLevel;
            reverb.reverbDelay = reverbDelay;
            reverb.diffusion = diffusion;
            reverb.density = density;
        }

        private static Space EvaluateSpace()
        {
            DiverController local = DiverController.Local;
            if (local == null) return Space.Interior;
            Vector3 ear = local.CameraTransform.position;
            if (local.CurrentInterior != null)
            {
                // With the head under the flooded airlock's water, the boat sounds like the sea (milestone 2).
                SubAirlock airlock = local.CurrentInterior.Airlock;
                return airlock != null && airlock.SubmergesWorld(ear, out _) ? Space.Underwater : Space.Interior;
            }

            WaterWorld water = WaterWorld.Instance;
            if (water == null) return Space.Exterior;
            if (water.IsUnderwater(ear)) return Space.Underwater;
            return water.TryGetPocket(ear, out AirPocketVolume pocket) && pocket.IsInterior ? Space.Interior : Space.Exterior;
        }
    }
}

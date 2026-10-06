using System;
using UnityEngine;
using UnityEngine.Audio;

namespace SubGame
{
    /// <summary>
    /// Pooled one-shot playback (no per-play allocation) and the mixer snapshot state machine:
    /// Interior (aboard / station halls), Exterior (open air), Underwater (diver in the water, everything muffled).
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
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static void PlayOneShot(SfxId id, Vector3 position, float volume = 1f, Transform followTarget = null)
        {
            if (Instance != null) Instance.Play(id, position, volume, followTarget, false);
        }

        public static void PlayUI(SfxId id, float volume = 1f)
        {
            if (Instance != null) Instance.Play(id, Vector3.zero, volume, null, true);
        }

        private void Play(SfxId id, Vector3 position, float volume, Transform followTarget, bool ui)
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
        }

        private static Space EvaluateSpace()
        {
            DiverController local = DiverController.Local;
            if (local == null) return Space.Interior;
            if (local.CurrentInterior != null) return Space.Interior;
            Vector3 ear = local.CameraTransform.position;
            WaterWorld water = WaterWorld.Instance;
            if (water == null) return Space.Exterior;
            if (water.IsUnderwater(ear)) return Space.Underwater;
            return water.TryGetPocket(ear, out AirPocketVolume pocket) && pocket.IsInterior ? Space.Interior : Space.Exterior;
        }
    }
}

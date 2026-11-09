using UnityEngine;
using UnityEngine.Audio;

namespace SubGame
{
    /// <summary>
    /// Two looping 2D beds crossfaded by where the listener is: the station's room tone (machinery, drips) inside the
    /// hangar, and the deep sea (pressure rumble) in open water or aboard the sub, rising with depth.
    /// </summary>
    public class AmbienceDirector : MonoBehaviour
    {
        [SerializeField] private AudioClip stationBed;
        [SerializeField] private AudioClip deepBed;
        [SerializeField] private AudioMixerGroup output;
        [SerializeField] private float stationVolume = 0.55f;
        [SerializeField] private float deepVolume = 0.6f;
        [SerializeField] private float fadeSpeed = 0.5f;

        private AudioSource station;
        private AudioSource deep;

        public void Configure(AudioClip newStation, AudioClip newDeep, AudioMixerGroup group)
        {
            stationBed = newStation;
            deepBed = newDeep;
            output = group;
        }

        private void Awake()
        {
            station = Create("StationBed", stationBed);
            deep = Create("DeepBed", deepBed);
        }

        private AudioSource Create(string name, AudioClip clip)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.bypassReverbZones = true;   // the beds carry their own space
            src.volume = 0f;
            src.outputAudioMixerGroup = output;
            src.priority = 32;
            return src;
        }

        private void Update()
        {
            float interior = UnderwaterEnvironment.InteriorWeight;
            bool aboard = DiverController.Local != null && DiverController.Local.CurrentInterior != null;
            float depth01 = Mathf.Clamp01(UnderwaterEnvironment.CameraDepth / 120f);
            float stationTarget = aboard ? 0f : interior * stationVolume;
            float deepTarget = (aboard ? 0.7f : 1f - interior) * deepVolume * (0.5f + 0.5f * depth01);
            Fade(station, stationTarget);
            Fade(deep, deepTarget);
        }

        private void Fade(AudioSource src, float target)
        {
            if (src == null || src.clip == null) return;
            src.volume = Mathf.MoveTowards(src.volume, target * GameSettings.AmbienceVolume, fadeSpeed * Time.deltaTime);
            if (src.volume > 0.001f && !src.isPlaying && src.isActiveAndEnabled) src.Play();
            else if (src.volume <= 0.001f && src.isPlaying) src.Pause();
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace SubGame
{
    /// <summary>Data table of one-shot sounds: clip variations, level, pitch spread, 3D falloff and mixer routing.</summary>
    [CreateAssetMenu(menuName = "SubGame/Audio/Sfx Library", fileName = "SfxLibrary")]
    public class SfxLibrary : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public SfxId id;
            public AudioClip[] clips = Array.Empty<AudioClip>();
            [Range(0f, 1.5f)] public float volume = 1f;
            public Vector2 pitch = new Vector2(0.94f, 1.06f);
            [Range(0f, 1f)] public float spatialBlend = 1f;
            public float minDistance = 1.5f;
            public float maxDistance = 30f;
            [Tooltip("Minimum seconds between two plays of this sound (prevents stacking).")]
            public float cooldown = 0.03f;
            public AudioMixerGroup group;
        }

        [SerializeField] private List<Entry> entries = new List<Entry>();

        public IReadOnlyList<Entry> Entries => entries;

#if UNITY_EDITOR
        public void EditorSet(List<Entry> newEntries) => entries = newEntries;
#endif
    }
}

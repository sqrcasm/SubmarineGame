using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Builds the SfxLibrary from the synthesized clips in Assets/Audio/Sfx (file names "&lt;SfxId&gt;_NN.wav") and wires
    /// the AudioDirector to the mixer and its snapshots (Assets/Audio/SubGameMixer.mixer) when they exist.
    /// </summary>
    public static class AudioAssets
    {
        public const string SfxFolder = "Assets/Audio/Sfx";
        public const string LoopFolder = "Assets/Audio/Loops";
        public const string LibraryPath = "Assets/Audio/SfxLibrary.asset";
        public const string MixerPath = "Assets/Audio/SubGameMixer.mixer";

        private struct Spec
        {
            public float Volume, MinDistance, MaxDistance, Spatial, Cooldown;
            public Vector2 Pitch;
            public string Group;
        }

        private static Spec S(float volume, float min, float max, string group = "Sfx", float spatial = 1f, float pitchSpread = 0.06f, float cooldown = 0.03f) =>
            new Spec { Volume = volume, MinDistance = min, MaxDistance = max, Group = group, Spatial = spatial, Pitch = new Vector2(1f - pitchSpread, 1f + pitchSpread), Cooldown = cooldown };

        private static readonly Dictionary<SfxId, Spec> Specs = new Dictionary<SfxId, Spec>
        {
            { SfxId.FootstepMetal, S(0.55f, 1f, 14f, "Sfx", 1f, 0.1f, 0.05f) },
            { SfxId.FootstepGrate, S(0.55f, 1f, 14f, "Sfx", 1f, 0.1f, 0.05f) },
            { SfxId.LandHeavy, S(0.8f, 1.5f, 18f) },
            { SfxId.Jump, S(0.5f, 1f, 10f) },
            { SfxId.Splash, S(0.9f, 2f, 30f) },
            { SfxId.SwimStroke, S(0.4f, 1f, 10f) },
            { SfxId.SeatCreak, S(0.6f, 1f, 8f) },
            { SfxId.PickUp, S(0.7f, 1f, 10f) },
            { SfxId.Drop, S(0.7f, 1f, 12f) },
            { SfxId.UiHover, S(0.25f, 1f, 1f, "UI", 0f, 0.02f, 0.04f) },
            { SfxId.UiClick, S(0.5f, 1f, 1f, "UI", 0f, 0.03f) },
            { SfxId.UiBack, S(0.5f, 1f, 1f, "UI", 0f, 0.03f) },
            { SfxId.UiBuy, S(0.7f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.UiSell, S(0.7f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.UiDeny, S(0.55f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.UiOpen, S(0.45f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.UiClose, S(0.45f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.FuelPump, S(0.8f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.Register, S(0.7f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.Repair, S(0.8f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.UpgradeInstall, S(0.8f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.LeverClunk, S(0.8f, 1f, 12f) },
            { SfxId.SwitchClick, S(0.6f, 0.8f, 8f) },
            { SfxId.DoorSlideOpen, S(0.8f, 1.5f, 16f) },
            { SfxId.DoorSlideClose, S(0.8f, 1.5f, 16f) },
            { SfxId.HatchOpen, S(0.9f, 2f, 24f) },
            { SfxId.HatchClose, S(0.9f, 2f, 24f) },
            { SfxId.ClampsRelease, S(1f, 4f, 50f) },
            { SfxId.ClampsEngage, S(1f, 4f, 50f) },
            { SfxId.HullImpactLight, S(0.8f, 4f, 60f, "Sfx", 1f, 0.12f, 0.1f) },
            { SfxId.HullImpactHeavy, S(1f, 5f, 80f, "Sfx", 1f, 0.1f, 0.15f) },
            { SfxId.MetalCreak, S(0.7f, 2f, 30f, "Sfx", 1f, 0.15f, 0.5f) },
            { SfxId.MetalGroan, S(0.85f, 3f, 40f, "Sfx", 1f, 0.12f, 1f) },
            { SfxId.SonarPing, S(0.6f, 3f, 120f, "Sfx", 0.6f, 0.01f, 0.5f) },
            { SfxId.Bubbles, S(0.6f, 1f, 15f) },
            { SfxId.Alarm, S(0.7f, 2f, 20f) },
            { SfxId.Drip, S(0.5f, 0.6f, 9f, "Sfx", 1f, 0.2f, 0.2f) },
            { SfxId.EngineStart, S(0.9f, 3f, 40f) },
            { SfxId.EngineStop, S(0.9f, 3f, 40f) },
            { SfxId.Spark, S(0.5f, 1f, 10f, "Sfx", 1f, 0.2f, 0.08f) },
            { SfxId.DistantMoan, S(0.9f, 30f, 400f, "Ambience", 0.4f, 0.15f, 3f) },
            { SfxId.DistantKnock, S(0.7f, 20f, 200f, "Ambience", 0.6f, 0.1f, 2f) },
            { SfxId.WhaleCall, S(0.8f, 40f, 500f, "Ambience", 0.3f, 0.1f, 5f) },
        };

        public static SfxLibrary BuildLibrary(AudioMixer mixer)
        {
            if (!AssetDatabase.IsValidFolder(SfxFolder)) return null;
            var library = BuildUtil.LoadOrCreate<SfxLibrary>(LibraryPath);
            var byId = new Dictionary<SfxId, List<AudioClip>>();
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { SfxFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(path);
                int us = file.LastIndexOf('_');
                string idName = us > 0 ? file.Substring(0, us) : file;
                if (!System.Enum.TryParse(idName, out SfxId id)) continue;
                if (!byId.TryGetValue(id, out List<AudioClip> list)) byId[id] = list = new List<AudioClip>();
                list.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(path));
            }

            var entries = new List<SfxLibrary.Entry>();
            foreach (KeyValuePair<SfxId, List<AudioClip>> kv in byId.OrderBy(k => (int)k.Key))
            {
                Spec spec = Specs.TryGetValue(kv.Key, out Spec s) ? s : S(0.8f, 1f, 20f);
                entries.Add(new SfxLibrary.Entry
                {
                    id = kv.Key,
                    clips = kv.Value.OrderBy(c => c.name).ToArray(),
                    volume = spec.Volume,
                    pitch = spec.Pitch,
                    spatialBlend = spec.Spatial,
                    minDistance = spec.MinDistance,
                    maxDistance = spec.MaxDistance,
                    cooldown = spec.Cooldown,
                    group = Group(mixer, spec.Group),
                });
            }

            library.EditorSet(entries);
            EditorUtility.SetDirty(library);
            BuildUtil.Log($"sfx library: {entries.Count} sounds, {entries.Sum(e => e.clips.Length)} clips");
            return library;
        }

        public static AudioMixerGroup Group(AudioMixer mixer, string name)
        {
            if (mixer == null) return null;
            AudioMixerGroup[] groups = mixer.FindMatchingGroups(name);
            return groups.FirstOrDefault(g => g.name == name) ?? groups.FirstOrDefault();
        }

        public static void Wire(AudioDirector director)
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            SfxLibrary library = BuildLibrary(mixer);
            BuildUtil.Set(director, "library", library);
            if (mixer == null) return;
            BuildUtil.Set(director, "mixer", mixer);
            BuildUtil.Set(director, "interiorSnapshot", mixer.FindSnapshot("Interior"));
            BuildUtil.Set(director, "exteriorSnapshot", mixer.FindSnapshot("Exterior"));
            BuildUtil.Set(director, "underwaterSnapshot", mixer.FindSnapshot("Underwater"));
            BuildUtil.Set(director, "uiGroup", Group(mixer, "UI"));
        }

        /// <summary>Assigns the synthesized loops and mixer groups to the sub prefab's loop sources.</summary>
        public static void WireSubmarineLoops(GameObject subPrefabRoot)
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            foreach (AudioSource src in subPrefabRoot.GetComponentsInChildren<AudioSource>(true))
            {
                string clipName = src.name switch
                {
                    "EngineLoop" => "Loop_Engine",
                    "HumLoop" => "Loop_Hum",
                    "PropLoop" => "Loop_Prop",
                    "FlowLoop" => "Loop_Flow",
                    _ => null,
                };
                if (clipName == null) continue;
                src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{LoopFolder}/{clipName}.wav");
                src.outputAudioMixerGroup = Group(mixer, src.name == "PropLoop" || src.name == "FlowLoop" ? "Exterior" : "Sfx");
            }
        }
    }
}

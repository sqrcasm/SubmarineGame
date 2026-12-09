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
            public float TargetDb, MinDistance, MaxDistance, Spatial, Cooldown;
            public Vector2 Pitch;
            public string Group;
        }

        /// <summary>
        /// targetDb is the loudest 400 ms of the sound as heard at its min distance, in dBFS. The volume is solved from
        /// the clips' measured loudness (Art/AudioSource/loudness.json, written by measure_loudness.py), so a
        /// re-synthesized clip keeps its place in the mix.
        /// </summary>
        private static Spec S(float targetDb, float min, float max, string group = "Sfx", float spatial = 1f, float pitchSpread = 0.06f, float cooldown = 0.03f) =>
            new Spec { TargetDb = targetDb, MinDistance = min, MaxDistance = max, Group = group, Spatial = spatial, Pitch = new Vector2(1f - pitchSpread, 1f + pitchSpread), Cooldown = cooldown };

        // The mix by family (Pass 2). Measured short-term loudness put the deny buzzer above the hatch, the sonar ping
        // (every 3.2 s) near the alarm, and the "distant" moans at -11 dB and mostly non-spatial. Targets:
        //   UI ticks -24..-27, UI results -20, station service jingles -19, body foley -22..-18, ship mechanics -18..-13,
        //   impacts -14/-11, alarm -15, repeating cues (sonar, creaks, drips) -20..-25, distant threat cues -20..-22.
        private static readonly Dictionary<SfxId, Spec> Specs = new Dictionary<SfxId, Spec>
        {
            { SfxId.FootstepMetal, S(-22f, 1f, 14f, "Sfx", 1f, 0.1f, 0.05f) },
            { SfxId.FootstepGrate, S(-22f, 1f, 14f, "Sfx", 1f, 0.1f, 0.05f) },
            { SfxId.LandHeavy, S(-18f, 1.5f, 18f) },
            { SfxId.Jump, S(-24f, 1f, 10f) },
            { SfxId.Splash, S(-17f, 2f, 30f) },
            { SfxId.SwimStroke, S(-22f, 1f, 10f) },
            { SfxId.SeatCreak, S(-20f, 1f, 8f) },
            { SfxId.PickUp, S(-22f, 1f, 10f) },
            { SfxId.Drop, S(-20f, 1f, 12f) },
            { SfxId.UiHover, S(-27f, 1f, 1f, "UI", 0f, 0.02f, 0.04f) },
            { SfxId.UiClick, S(-24f, 1f, 1f, "UI", 0f, 0.03f) },
            { SfxId.UiBack, S(-23f, 1f, 1f, "UI", 0f, 0.03f) },
            { SfxId.UiBuy, S(-20f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.UiSell, S(-20f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.UiDeny, S(-21f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.UiOpen, S(-24f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.UiClose, S(-24f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.PageTurn, S(-25f, 1f, 1f, "UI", 0f, 0.06f, 0.08f) },
            { SfxId.BookOpen, S(-23f, 1f, 1f, "UI", 0f, 0.03f) },
            { SfxId.BookClose, S(-22f, 1f, 1f, "UI", 0f, 0.03f) },
            { SfxId.FuelPump, S(-19f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.Register, S(-20f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.Repair, S(-19f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.UpgradeInstall, S(-19f, 1f, 1f, "UI", 0f, 0.02f) },
            { SfxId.LeverClunk, S(-18f, 1f, 12f) },
            { SfxId.SwitchClick, S(-22f, 0.8f, 8f) },
            { SfxId.DoorSlideOpen, S(-17f, 1.5f, 16f) },
            { SfxId.DoorSlideClose, S(-17f, 1.5f, 16f) },
            { SfxId.HatchOpen, S(-16f, 2f, 24f) },
            { SfxId.HatchClose, S(-16f, 2f, 24f) },
            { SfxId.ClampsRelease, S(-13f, 4f, 50f) },
            { SfxId.ClampsEngage, S(-13f, 4f, 50f) },
            { SfxId.HullImpactLight, S(-14f, 4f, 60f, "Sfx", 1f, 0.12f, 0.1f) },
            { SfxId.HullImpactHeavy, S(-11f, 5f, 80f, "Sfx", 1f, 0.1f, 0.15f) },
            { SfxId.MetalCreak, S(-20f, 2f, 30f, "Sfx", 1f, 0.15f, 0.5f) },
            { SfxId.MetalGroan, S(-18f, 3f, 40f, "Sfx", 1f, 0.12f, 1f) },
            { SfxId.SonarPing, S(-20f, 3f, 120f, "Sfx", 0.6f, 0.01f, 0.5f) },
            { SfxId.Bubbles, S(-22f, 1f, 15f) },
            { SfxId.Alarm, S(-15f, 2f, 20f) },
            { SfxId.Drip, S(-25f, 0.6f, 9f, "Sfx", 1f, 0.2f, 0.2f) },
            { SfxId.EngineStart, S(-15f, 3f, 40f) },
            { SfxId.EngineStop, S(-15f, 3f, 40f) },
            { SfxId.Spark, S(-24f, 1f, 10f, "Sfx", 1f, 0.2f, 0.08f) },
            // Navigation (SubNavigation): the hydrophone plays the ruin's transponder and the station's bell 30 m out
            // along their true bearing, so the min distance is that 30 m and the level is set by the range instead.
            // The proximity tick sits on the dash, under the repeating cues.
            { SfxId.TransponderPing, S(-21f, 30f, 400f, "Sfx", 0.85f, 0.01f, 0.4f) },
            { SfxId.HomingBell, S(-21f, 30f, 400f, "Sfx", 0.85f, 0.01f, 0.4f) },
            { SfxId.EchoTick, S(-25f, 0.8f, 8f, "Sfx", 0.7f, 0.02f, 0.05f) },
            // Threat cues are positioned (mostly 3D) so their direction and distance read. At spatial 0.3-0.6 they
            // played at nearly full level wherever they came from.
            { SfxId.DistantMoan, S(-20f, 30f, 400f, "Ambience", 0.8f, 0.15f, 3f) },
            { SfxId.DistantKnock, S(-21f, 20f, 200f, "Ambience", 0.85f, 0.1f, 2f) },
            { SfxId.WhaleCall, S(-22f, 40f, 500f, "Ambience", 0.7f, 0.1f, 5f) },
            // The dive (milestone 2): the anchor and the collar are ship mechanics heard through the hull, the valve and
            // the airlock's knock are foley in a steel room, and the boots on the bottom sit under the deck's footsteps.
            { SfxId.AnchorChain, S(-15f, 4f, 50f, "Sfx", 1f, 0.04f, 1f) },
            { SfxId.CollarLatch, S(-14f, 4f, 50f, "Sfx", 1f, 0.04f, 1f) },
            { SfxId.ValveTurn, S(-19f, 1f, 10f, "Sfx", 1f, 0.06f, 0.3f) },
            { SfxId.AirlockEqualize, S(-17f, 1.5f, 16f, "Sfx", 1f, 0.04f, 0.5f) },
            { SfxId.FootstepSilt, S(-23f, 1f, 12f, "Sfx", 1f, 0.1f, 0.05f) },
            { SfxId.FootstepStone, S(-22f, 1f, 14f, "Sfx", 1f, 0.1f, 0.05f) },
            // The air banks (milestone 3). The recall horn is the loudest ship sound and carries round the ruin, through the
            // water as well as the hull. The air cut off and the bottle's valve are in the diver's own helmet: 2D.
            { SfxId.RecallHorn, S(-11f, 10f, 320f, "Sfx", 1f, 0.01f, 1.5f) },
            { SfxId.AirCutOff, S(-18f, 1f, 1f, "Sfx", 0f, 0.03f, 1f) },
            { SfxId.BottleValve, S(-19f, 1f, 1f, "Sfx", 0f, 0.04f, 0.5f) },
            // The Congregation (milestone 4). The take is in the diver's own helmet (2D) and loud: it ends the dive. A struck
            // flare is foley in the water, heard across a room.
            { SfxId.StoneTake, S(-12f, 1f, 1f, "Sfx", 0f, 0.03f, 1f) },
            { SfxId.FlareStrike, S(-17f, 1.5f, 18f, "Sfx", 1f, 0.05f, 0.3f) },
            // The fallen bell tolls once when the Congregation wakes (pass 1, P1-1): heard round the ruin and at the quay,
            // through the hull, like the other distant cues.
            { SfxId.BellToll, S(-14f, 14f, 220f, "Ambience", 0.85f, 0.02f, 5f) },
        };

        private const string LoudnessPath = "Art/AudioSource/loudness.json";

        /// <summary>Measured short-term loudness per clip name (JsonUtility cannot read a dictionary, so the file is scanned).</summary>
        private static Dictionary<string, float> LoadLoudness()
        {
            var result = new Dictionary<string, float>();
            if (!File.Exists(LoudnessPath)) return result;
            string json = File.ReadAllText(LoudnessPath);
            var entry = new System.Text.RegularExpressions.Regex("\"([^\"]+)\":\\s*\\{[^}]*\"short_term_db\":\\s*(-?[0-9.]+)");
            foreach (System.Text.RegularExpressions.Match m in entry.Matches(json))
                result[m.Groups[1].Value] = float.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            return result;
        }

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

            Dictionary<string, float> loudness = LoadLoudness();
            var mixLog = new System.Text.StringBuilder();
            var entries = new List<SfxLibrary.Entry>();
            foreach (KeyValuePair<SfxId, List<AudioClip>> kv in byId.OrderBy(k => (int)k.Key))
            {
                Spec spec = Specs.TryGetValue(kv.Key, out Spec s) ? s : S(-20f, 1f, 20f);
                // Average the variants' measured loudness, then solve the volume that lands the sound on its target.
                float[] measured = kv.Value.Where(c => loudness.ContainsKey(c.name)).Select(c => loudness[c.name]).ToArray();
                float volume = 0.6f;
                if (measured.Length > 0)
                {
                    float db = measured.Average();
                    volume = Mathf.Clamp(Mathf.Pow(10f, (spec.TargetDb - db) / 20f), 0.05f, 1f);
                    mixLog.Append($"{kv.Key} {db:0.0}->{spec.TargetDb:0} dB v{volume:0.00}; ");
                }

                entries.Add(new SfxLibrary.Entry
                {
                    id = kv.Key,
                    clips = kv.Value.OrderBy(c => c.name).ToArray(),
                    volume = volume,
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
            BuildUtil.Log($"sfx library: {entries.Count} sounds, {entries.Sum(e => e.clips.Length)} clips, loudness for {loudness.Count} clips");
            BuildUtil.Log("mix: " + mixLog);
            return library;
        }

        /// <summary>Rebuilds the SfxLibrary asset in place after clips were added or re-synthesized (the scene's
        /// AudioDirector already points at it, so no scene rebuild).</summary>
        [MenuItem("SubGame/Build/Rebuild Sfx Library")]
        public static string RebuildLibrary()
        {
            SfxLibrary library = BuildLibrary(AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath));
            AssetDatabase.SaveAssets();
            return library != null ? $"sfx library: {library.Entries.Count} sounds" : "no sfx folder";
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

        /// <summary>The helmet breathing loops (make_audio.py). No mixer group: the helmet's air is never muffled by the
        /// underwater snapshot.</summary>
        public static void WireBreathing(BreathingAudio breathing)
        {
            AudioClip Load(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{LoopFolder}/{name}.wav");
            breathing.Configure(Load("Loop_BreathCalm"), Load("Loop_BreathExert"), Load("Loop_BreathFear"), null);
            breathing.ConfigureAir(Load("Loop_BreathBottle"), Load("Loop_BreathLabored"));
        }

        /// <summary>The ruin's loops (milestone 4): a stone figure's grinding and a flare's burn, on their prefabs' sources.</summary>
        public static void WireRuinLoops(GameObject prefabRoot)
        {
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            foreach (AudioSource src in prefabRoot.GetComponentsInChildren<AudioSource>(true))
            {
                string clipName = src.name switch
                {
                    "GrindLoop" => "Loop_StoneGrind",
                    "BurnLoop" => "Loop_FlareBurn",
                    _ => null,
                };
                if (clipName == null) continue;
                src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{LoopFolder}/{clipName}.wav");
                src.outputAudioMixerGroup = Group(mixer, "Sfx");
            }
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
                    "AirlockFloodLoop" => "Loop_AirlockFlood",
                    "AirlockPumpLoop" => "Loop_AirlockPump",
                    _ => null,
                };
                if (clipName == null) continue;
                src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{LoopFolder}/{clipName}.wav");
                src.outputAudioMixerGroup = Group(mixer, src.name == "PropLoop" || src.name == "FlowLoop" ? "Exterior" : "Sfx");
            }
        }
    }
}

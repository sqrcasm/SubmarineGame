using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Imports the HD diver (Assets/Art/Characters/DiverHD/SK_DiverHD.fbx, built by build_diver_hd.py on the CC0
    /// Quaternius UAL skeleton) as a Unity Humanoid with an explicit bone map. Configures every take from
    /// SK_DiverHD_clips.json: loops, in-place root handling (turn clips keep their yaw as root motion), FootL/FootR
    /// stance curves for runtime foot locking, and footstep events. Builds the baked PBR and glass materials.
    /// The original SCAPH diver lives on in Assets/Legacy/Characters/Diver.
    /// </summary>
    public static class DiverImportSetup
    {
        public const string Folder = "Assets/Art/Characters/DiverHD";
        public const string ModelPath = Folder + "/SK_DiverHD.fbx";
        public const string ClipsJson = Folder + "/SK_DiverHD_clips.json";
        public const string MaterialPath = Folder + "/M_DiverHD.mat";
        public const string GlassMaterialPath = Folder + "/M_DiverHD_Glass.mat";

        private static readonly Dictionary<string, string> BoneMap = new Dictionary<string, string>
        {
            { "pelvis", "Hips" }, { "spine_01", "Spine" }, { "spine_02", "Chest" }, { "spine_03", "UpperChest" },
            { "neck_01", "Neck" }, { "Head", "Head" },
            { "clavicle_l", "LeftShoulder" }, { "upperarm_l", "LeftUpperArm" }, { "lowerarm_l", "LeftLowerArm" }, { "hand_l", "LeftHand" },
            { "clavicle_r", "RightShoulder" }, { "upperarm_r", "RightUpperArm" }, { "lowerarm_r", "RightLowerArm" }, { "hand_r", "RightHand" },
            { "thigh_l", "LeftUpperLeg" }, { "calf_l", "LeftLowerLeg" }, { "foot_l", "LeftFoot" }, { "ball_l", "LeftToes" },
            { "thigh_r", "RightUpperLeg" }, { "calf_r", "RightLowerLeg" }, { "foot_r", "RightFoot" }, { "ball_r", "RightToes" },
            { "thumb_01_l", "Left Thumb Proximal" }, { "thumb_02_l", "Left Thumb Intermediate" }, { "thumb_03_l", "Left Thumb Distal" },
            { "index_01_l", "Left Index Proximal" }, { "index_02_l", "Left Index Intermediate" }, { "index_03_l", "Left Index Distal" },
            { "middle_01_l", "Left Middle Proximal" }, { "middle_02_l", "Left Middle Intermediate" }, { "middle_03_l", "Left Middle Distal" },
            { "ring_01_l", "Left Ring Proximal" }, { "ring_02_l", "Left Ring Intermediate" }, { "ring_03_l", "Left Ring Distal" },
            { "pinky_01_l", "Left Little Proximal" }, { "pinky_02_l", "Left Little Intermediate" }, { "pinky_03_l", "Left Little Distal" },
            { "thumb_01_r", "Right Thumb Proximal" }, { "thumb_02_r", "Right Thumb Intermediate" }, { "thumb_03_r", "Right Thumb Distal" },
            { "index_01_r", "Right Index Proximal" }, { "index_02_r", "Right Index Intermediate" }, { "index_03_r", "Right Index Distal" },
            { "middle_01_r", "Right Middle Proximal" }, { "middle_02_r", "Right Middle Intermediate" }, { "middle_03_r", "Right Middle Distal" },
            { "ring_01_r", "Right Ring Proximal" }, { "ring_02_r", "Right Ring Intermediate" }, { "ring_03_r", "Right Ring Distal" },
            { "pinky_01_r", "Right Little Proximal" }, { "pinky_02_r", "Right Little Intermediate" }, { "pinky_03_r", "Right Little Distal" },
        };

        [Serializable]
        public class ClipMeta
        {
            public string name;
            public float duration;
            public bool loop;
            public float firstFrame;
            public float lastFrame;
            public float speedX;
            public float speedZ;
            public float turn;
            public bool swim;
            public string layer;
            public float[] stanceL;
            public float[] stanceR;
            public float[] stepsL;
            public float[] stepsR;

            public Vector2 Speed => new Vector2(speedX, speedZ);
            public bool Locomotion => !swim && layer != "upper" && Speed.magnitude > 0.01f;
        }

        [Serializable]
        private class ClipList
        {
            public ClipMeta[] clips;
        }

        [MenuItem("SubGame/Characters/Import HD Diver")]
        public static string Setup()
        {
            ConfigureTextures();
            AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceUpdate);
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (importer == null) return "model missing";

            // Pass 1: humanoid avatar with an explicit map; the skeleton comes from the file (rest pose is a T-pose).
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importBlendShapes = false;
            importer.skinWeights = ModelImporterSkinWeights.Standard;
            importer.optimizeGameObjects = false;
            importer.importCameras = false;
            importer.importLights = false;
            // Keyframe reduction moved planted feet and broke the cyclic seams (B2 loop 2): keep every key.
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.resampleCurves = false;
            importer.SaveAndReimport();

            HumanDescription desc = importer.humanDescription;
            desc.human = BoneMap.Select(kv => new HumanBone { boneName = kv.Key, humanName = kv.Value, limit = new HumanLimit { useDefaultValues = true } }).ToArray();
            desc.upperArmTwist = 0.5f;
            desc.lowerArmTwist = 0.5f;
            desc.upperLegTwist = 0.5f;
            desc.lowerLegTwist = 0.5f;
            desc.armStretch = 0.02f;
            desc.legStretch = 0.02f;
            desc.feetSpacing = 0f;
            desc.hasTranslationDoF = false;
            importer.humanDescription = desc;

            // Pass 2: clip settings, stance curves and footstep events from the generator's metadata.
            Dictionary<string, ClipMeta> meta = LoadMeta().ToDictionary(c => c.name);
            var clips = new List<ModelImporterClipAnimation>();
            ModelImporterClipAnimation[] takes = importer.defaultClipAnimations;
            Debug.Log($"[AGENT] diver meta: {meta.Count} entries; takes: {string.Join(", ", takes.Select(t => t.takeName))}");
            foreach (ModelImporterClipAnimation take in takes)
            {
                string name = take.takeName.Contains("|") ? take.takeName.Substring(take.takeName.LastIndexOf('|') + 1) : take.takeName;
                if (!meta.TryGetValue(name, out ClipMeta m)) continue;
                take.name = name;
                if (m.lastFrame > m.firstFrame)
                {
                    take.firstFrame = m.firstFrame;
                    take.lastFrame = m.lastFrame;
                }

                take.loopTime = m.loop;
                // The generator writes exact cycles (last frame = first, padded neighbours); Unity's Loop Pose would
                // re-warp them and put a velocity step at the seam (B2 loop 4).
                take.loopPose = false;
                // In place: the controller moves the capsule. Turn clips keep their yaw as root motion, which DiverIK
                // applies to the body (the capsule follows the camera).
                bool turn = Mathf.Abs(m.turn) > 0.1f;
                take.lockRootRotation = !turn;
                take.keepOriginalOrientation = true;
                take.lockRootHeightY = true;
                take.keepOriginalPositionY = true;
                take.lockRootPositionXZ = true;
                take.keepOriginalPositionXZ = true;
                take.heightFromFeet = false;
                take.mirror = false;
                take.curves = new[]
                {
                    new ClipAnimationInfoCurve { name = "FootL", curve = StanceCurve(m.stanceL, m.loop) },
                    new ClipAnimationInfoCurve { name = "FootR", curve = StanceCurve(m.stanceR, m.loop) },
                };
                clips.Add(take);
            }

            importer.clipAnimations = clips.ToArray();
            importer.SaveAndReimport();

            BuildMaterials();
            return Report();
        }

        public static ClipMeta[] LoadMeta()
        {
            if (!File.Exists(ClipsJson)) return Array.Empty<ClipMeta>();
            return JsonUtility.FromJson<ClipList>(File.ReadAllText(ClipsJson)).clips ?? Array.Empty<ClipMeta>();
        }

        /// <summary>1 while the foot is planted, eased over 4% of the cycle at each edge. Windows are [start, end] pairs
        /// in normalised time; for loops an end beyond 1 wraps to the start of the clip.</summary>
        public static AnimationCurve StanceCurve(float[] windows, bool loop)
        {
            const float ease = 0.04f;
            var samples = new float[101];
            if (windows != null)
            {
                for (int w = 0; w + 1 < windows.Length; w += 2)
                {
                    float a = windows[w], b = windows[w + 1];
                    for (int i = 0; i <= 100; i++)
                    {
                        float t = i / 100f;
                        foreach (float shift in loop ? new[] { -1f, 0f, 1f } : new[] { 0f })
                        {
                            float x = t + shift;
                            float v = Mathf.Min(Mathf.InverseLerp(a, a + ease, x), 1f - Mathf.InverseLerp(b - ease, b, x));
                            if (x >= a && x <= b) samples[i] = Mathf.Max(samples[i], Mathf.SmoothStep(0f, 1f, v));
                        }
                    }
                }
            }

            var curve = new AnimationCurve();
            for (int i = 0; i <= 100; i += 2) curve.AddKey(new Keyframe(i / 100f, samples[i]));
            for (int k = 0; k < curve.length; k++) curve.SmoothTangents(k, 0f);
            return curve;
        }

        private static void ConfigureTextures()
        {
            foreach ((string file, bool srgb, bool normal) in new[] { ("T_DiverHD_BC.png", true, false), ("T_DiverHD_N.png", false, true), ("T_DiverHD_MAS.png", false, false) })
            {
                string path = $"{Folder}/{file}";
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = srgb;
                ti.mipmapEnabled = true;
                ti.streamingMipmaps = true;
                ti.maxTextureSize = 4096;
                // The mask's alpha is the smoothness: dropping it made every surface mirror-smooth (playtest B2 loop 1).
                bool mask = file.EndsWith("_MAS.png");
                ti.alphaSource = mask ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.alphaIsTransparency = false;
                ti.anisoLevel = 4;
                TextureImporterPlatformSettings pc = ti.GetPlatformTextureSettings("Standalone");
                pc.overridden = true;
                pc.maxTextureSize = 4096;
                pc.format = normal ? TextureImporterFormat.BC5 : srgb ? TextureImporterFormat.DXT1 : TextureImporterFormat.BC7;
                ti.SetPlatformTextureSettings(pc);
                ti.SaveAndReimport();
            }
        }

        private static void BuildMaterials()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(lit) { name = "M_DiverHD" };
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }

            mat.shader = lit;
            mat.SetFloat("_WorkflowMode", 1f);
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/T_DiverHD_BC.png"));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/T_DiverHD_N.png"));
            mat.SetFloat("_BumpScale", 1f);
            var mas = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/T_DiverHD_MAS.png");
            mat.SetTexture("_MetallicGlossMap", mas);
            mat.SetTexture("_OcclusionMap", mas);
            mat.SetFloat("_OcclusionStrength", 1f);
            mat.SetFloat("_Smoothness", 1f);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            mat.EnableKeyword("_NORMALMAP");
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.EnableKeyword("_OCCLUSIONMAP");
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);

            // Glass: thick, slightly green port glass over a dark helmet interior; reflects the environment.
            var glass = AssetDatabase.LoadAssetAtPath<Material>(GlassMaterialPath);
            if (glass == null)
            {
                glass = new Material(lit) { name = "M_DiverHD_Glass" };
                AssetDatabase.CreateAsset(glass, GlassMaterialPath);
            }

            glass.shader = lit;
            glass.SetColor("_BaseColor", new Color(0.05f, 0.09f, 0.085f, 0.35f));
            glass.SetFloat("_Metallic", 0f);
            glass.SetFloat("_Smoothness", 0.96f);
            glass.SetFloat("_Surface", 1f);
            glass.SetFloat("_Blend", 0f);
            glass.SetFloat("_ZWrite", 0f);
            glass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            glass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            glass.renderQueue = (int)RenderQueue.Transparent;
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            EditorUtility.SetDirty(glass);
            AssetDatabase.SaveAssets();
        }

        private static string Report()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
            var clipNames = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).Select(c => $"{c.name}({c.length:F2}s{(c.isLooping ? ",loop" : "")})");
            Transform toe = go.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "ball_l");
            Transform foot = go.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "foot_l");
            Transform lhand = go.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "hand_l");
            var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>();
            string facing = toe && foot ? (toe.position.z > foot.position.z ? "+Z (correct)" : "-Z (WRONG)") : "?";
            string left = lhand ? (lhand.position.x < 0 ? "left hand at -X (correct)" : "left hand at +X (WRONG)") : "?";
            string meshes = string.Join(", ", smrs.Select(s => $"{s.name}:{s.sharedMesh.triangles.Length / 3}t/{s.sharedMesh.subMeshCount}sub"));
            string s = $"[AGENT] diver HD: avatar={(avatar ? avatar.name : "none")} human={(avatar && avatar.isHuman)} valid={(avatar && avatar.isValid)} facing={facing} {left} " +
                       $"lod={go.GetComponent<LODGroup>() != null} meshes=[{meshes}]\nclips: {string.Join(", ", clipNames)}";
            Debug.Log(s);
            return s;
        }
    }
}

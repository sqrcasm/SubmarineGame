using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Imports the Blender-rigged diver (Assets/Art/Characters/Diver/SK_Diver.fbx) as a Unity Humanoid with an explicit
    /// bone map, configures every take from SK_Diver_clips.json (loops, in-place root handling) and builds its material.
    /// Two passes: the first import produces the skeleton description and takes, the second applies clip settings.
    /// </summary>
    public static class DiverImportSetup
    {
        public const string ModelPath = "Assets/Art/Characters/Diver/SK_Diver.fbx";
        private const string ClipsJson = "Assets/Art/Characters/Diver/SK_Diver_clips.json";
        public const string MaterialPath = "Assets/Art/Characters/Diver/M_Diver.mat";

        private static readonly Dictionary<string, string> BoneMap = new Dictionary<string, string>
        {
            { "Hips", "Hips" }, { "Spine", "Spine" }, { "Spine1", "Chest" }, { "Spine2", "UpperChest" },
            { "Neck", "Neck" }, { "Head", "Head" },
            { "LeftShoulder", "LeftShoulder" }, { "LeftArm", "LeftUpperArm" }, { "LeftForeArm", "LeftLowerArm" }, { "LeftHand", "LeftHand" },
            { "RightShoulder", "RightShoulder" }, { "RightArm", "RightUpperArm" }, { "RightForeArm", "RightLowerArm" }, { "RightHand", "RightHand" },
            { "LeftUpLeg", "LeftUpperLeg" }, { "LeftLeg", "LeftLowerLeg" }, { "LeftFoot", "LeftFoot" }, { "LeftToeBase", "LeftToes" },
            { "RightUpLeg", "RightUpperLeg" }, { "RightLeg", "RightLowerLeg" }, { "RightFoot", "RightFoot" }, { "RightToeBase", "RightToes" },
        };

        [Serializable]
        private class ClipMeta
        {
            public float duration;
            public bool loop;
            public float speed;
        }

        public static string Setup()
        {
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
            importer.SaveAndReimport();

            HumanDescription desc = importer.humanDescription;
            desc.human = BoneMap.Select(kv => new HumanBone { boneName = kv.Key, humanName = kv.Value, limit = new HumanLimit { useDefaultValues = true } }).ToArray();
            desc.upperArmTwist = 0.5f;
            desc.lowerArmTwist = 0.5f;
            desc.upperLegTwist = 0.5f;
            desc.lowerLegTwist = 0.5f;
            desc.armStretch = 0.05f;
            desc.legStretch = 0.05f;
            desc.feetSpacing = 0f;
            desc.hasTranslationDoF = false;
            importer.humanDescription = desc;

            // Pass 2: clip settings from the generator's metadata.
            var meta = LoadMeta();
            ModelImporterClipAnimation[] takes = importer.defaultClipAnimations;
            var clips = new List<ModelImporterClipAnimation>();
            foreach (ModelImporterClipAnimation take in takes)
            {
                string name = take.takeName.Contains("|") ? take.takeName.Substring(take.takeName.LastIndexOf('|') + 1) : take.takeName;
                if (name == "Scene" || name.StartsWith("Diver_Armature")) continue;
                meta.TryGetValue(name, out ClipMeta m);
                bool loop = m != null && m.loop;
                take.name = name;
                take.loopTime = loop;
                take.loopPose = loop;
                take.lockRootRotation = true;
                take.keepOriginalOrientation = true;
                take.lockRootHeightY = true;
                take.keepOriginalPositionY = true;
                take.lockRootPositionXZ = true;
                take.keepOriginalPositionXZ = true;
                take.heightFromFeet = false;
                take.mirror = false;
                clips.Add(take);
            }

            importer.clipAnimations = clips.ToArray();
            importer.SaveAndReimport();

            BuildMaterial();
            return Report();
        }

        private static Dictionary<string, ClipMeta> LoadMeta()
        {
            var result = new Dictionary<string, ClipMeta>();
            if (!File.Exists(ClipsJson)) return result;
            // tiny parser for {"Name": {"duration": x, "loop": b, "speed": y}, ...} using JsonUtility per entry
            string json = File.ReadAllText(ClipsJson);
            int i = 0;
            while ((i = json.IndexOf('"', i)) >= 0)
            {
                int j = json.IndexOf('"', i + 1);
                string key = json.Substring(i + 1, j - i - 1);
                int open = json.IndexOf('{', j);
                int close = json.IndexOf('}', open);
                if (open < 0 || close < 0) break;
                result[key] = JsonUtility.FromJson<ClipMeta>(json.Substring(open, close - open + 1));
                i = close + 1;
            }

            return result;
        }

        public static Dictionary<string, float> StrideSpeeds()
        {
            return LoadMeta().Where(kv => kv.Value.speed > 0f).ToDictionary(kv => kv.Key, kv => kv.Value.speed);
        }

        private static void BuildMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "M_Diver" };
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Characters/Diver/T_Diver_BC.jpg");
            var ti = (TextureImporter)AssetImporter.GetAtPath("Assets/Art/Characters/Diver/T_Diver_BC.jpg");
            if (ti != null && ti.maxTextureSize != 2048)
            {
                ti.maxTextureSize = 2048;
                ti.sRGBTexture = true;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }

            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.32f);
            mat.SetFloat("_Metallic", 0.15f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
        }

        private static string Report()
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
            var clipNames = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).Select(c => $"{c.name}({c.length:F2}s{(c.isLooping ? ",loop" : "")})");
            Transform toe = go.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "LeftToeBase");
            Transform foot = go.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "LeftFoot");
            Transform lhand = go.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "LeftHand");
            var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
            string facing = toe && foot ? (toe.position.z > foot.position.z ? "+Z (correct)" : "-Z (WRONG)") : "?";
            string left = lhand ? (lhand.position.x < 0 ? "left hand at -X (correct)" : "left hand at +X (WRONG)") : "?";
            string s = $"avatar={(avatar ? avatar.name : "none")} human={(avatar && avatar.isHuman)} valid={(avatar && avatar.isValid)} facing={facing} {left} " +
                       $"bounds={(smr ? smr.bounds.size.ToString("F2") : "?")} rootRot={go.transform.GetChild(0).localEulerAngles}\nclips: {string.Join(", ", clipNames)}";
            ArtDiagnostics.Log(s);
            return s;
        }
    }
}

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SubGame.Core;
using UnityEditor;
using UnityEngine;

namespace SubGame.Tests
{
    /// <summary>
    /// DiverStance reads the legs' stance from the base layer (milestone 2: the carry and grip layers overrode the
    /// FootL/FootR parameters and pinned both feet). Its windows must stay the generator's, and its curve the one baked
    /// into the clips, or foot locking and footsteps drift from the animation.
    /// </summary>
    public class DiverStanceTests
    {
        private const string Folder = "Assets/Art/Characters/DiverHD";

        [Serializable]
        private class ClipMeta
        {
            public string name;
            public bool loop;
            public float[] stanceL;
            public float[] stanceR;
        }

        [Serializable]
        private class ClipList
        {
            public ClipMeta[] clips;
        }

        private static ClipMeta[] Meta() => JsonUtility.FromJson<ClipList>(File.ReadAllText(Folder + "/SK_DiverHD_clips.json")).clips;

        [Test]
        public void Windows_MatchTheGeneratorsClipData()
        {
            ClipMeta[] meta = Meta();
            Assert.Greater(meta.Length, 20);
            foreach (ClipMeta m in meta)
            {
                Assert.IsTrue(DiverStance.Windows.TryGetValue(m.name, out (bool Loop, float[] L, float[] R) w), $"{m.name} has no stance windows in DiverStance");
                Assert.AreEqual(m.loop, w.Loop, $"{m.name} loop");
                CollectionAssert.AreEqual(m.stanceL ?? new float[0], w.L, $"{m.name} left stance");
                CollectionAssert.AreEqual(m.stanceR ?? new float[0], w.R, $"{m.name} right stance");
            }

            Assert.AreEqual(meta.Length, DiverStance.Windows.Count, "DiverStance lists a clip the generator no longer makes");
        }

        [Test]
        public void Curve_IsTheOneBakedIntoTheImportedClips()
        {
            AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(Folder + "/SK_DiverHD.fbx").OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).ToArray();
            int compared = 0;
            foreach (string name in new[] { "Walk_F", "Walk_BL", "Trot_F", "Turn_L90", "Idle", "Death" })
            {
                AnimationClip clip = clips.FirstOrDefault(c => c.name == name);
                Assert.IsNotNull(clip, name + " clip");
                (bool loop, float[] l, float[] r) = DiverStance.Windows[name];
                foreach ((string param, float[] windows) in new[] { ("FootL", l), ("FootR", r) })
                {
                    AnimationCurve baked = AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), param));
                    Assert.IsNotNull(baked, $"{name} has no {param} curve");
                    AnimationCurve runtime = DiverStance.Curve(windows, loop);
                    // The baked curve runs over the clip's seconds, the runtime one over normalised time.
                    float length = baked.keys[baked.length - 1].time;
                    for (int i = 0; i <= 200; i++)
                    {
                        float t = i / 200f;
                        Assert.AreEqual(baked.Evaluate(t * length), runtime.Evaluate(t), 0.02f, $"{name} {param} at {t:0.000}");
                    }

                    compared++;
                }
            }

            Assert.AreEqual(12, compared);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace SubGame.Core
{
    /// <summary>
    /// The legs' stance (1 = the foot planted) read from the animator's base layer alone. The clips' FootL/FootR curves
    /// drive animator parameters, and the override layers above the legs (the carry pose, the hands' grip, the interact
    /// clips) blend their own curves over the legs': holding anything pinned both feet for the whole walk and silenced
    /// the footsteps (milestone 2, the carry slide gate). This evaluates the base layer's current state, and the next
    /// one during a transition, at their normalised time through the curves DiverImportSetup bakes into the clips.
    /// </summary>
    public static class DiverStance
    {
        private static readonly float[] None = new float[0];

        /// <summary>Stance windows per clip as the animation generator wrote them (SK_DiverHD_clips.json): [start, end]
        /// pairs in normalised time; for loops an end beyond 1 wraps to the start. A test keeps the two in step.</summary>
        public static readonly Dictionary<string, (bool Loop, float[] L, float[] R)> Windows = new Dictionary<string, (bool, float[], float[])>
        {
            { "Idle", (true, new[] { 0f, 1f }, new[] { 0f, 1f }) },
            { "Walk_F", (true, new[] { 0.9722f, 1.5556f }, new[] { 0.4722f, 1.0556f }) },
            { "Walk_B", (true, new[] { 0.4643f, 1.0476f }, new[] { 0.9643f, 1.5476f }) },
            { "Walk_FL", (true, new[] { 0.9722f, 1.5556f }, new[] { 0.4722f, 1.0556f }) },
            { "Walk_FR", (true, new[] { 0.9722f, 1.5556f }, new[] { 0.4722f, 1.0556f }) },
            { "Walk_BL", (true, new[] { 0.4643f, 1.0476f }, new[] { 0.9643f, 1.5476f }) },
            { "Walk_BR", (true, new[] { 0.4643f, 1.0476f }, new[] { 0.9643f, 1.5476f }) },
            { "Walk_L", (true, new[] { 0.9074f, 1.6296f }, new[] { 0.4074f, 1.1296f }) },
            { "Walk_R", (true, new[] { 0.9074f, 1.6296f }, new[] { 0.4074f, 1.1296f }) },
            { "Trot_F", (true, new[] { 0.0222f, 0.5333f }, new[] { 0.5111f, 1.0444f }) },
            { "Turn_L90", (false, new[] { 0f, 0.1148f, 0.4262f, 1f }, new[] { 0f, 0.4426f, 0.8197f, 1f }) },
            { "Turn_R90", (false, new[] { 0f, 0.4426f, 0.8197f, 1f }, new[] { 0f, 0.1148f, 0.4262f, 1f }) },
            { "Jump_Start", (false, None, new[] { 0f, 0.3571f }) },
            { "Fall", (true, None, new[] { 0f, 1f }) },
            { "Land", (false, new[] { 0f, 1f }, new[] { 0f, 1f }) },
            { "Interact", (false, new[] { 0f, 1f }, new[] { 0f, 1f }) },
            { "Interact_Heavy", (false, new[] { 0f, 1f }, new[] { 0f, 1f }) },
            { "PickUp", (false, new[] { 0f, 1f }, new[] { 0f, 1f }) },
            { "Carry", (true, new[] { 0.9667f, 1.5917f }, new[] { 0.4667f, 1.0917f }) },
            { "Flinch", (false, new[] { 0f, 1f }, new[] { 0f, 1f }) },
            { "Knockback", (false, new[] { 0.7843f, 1f }, new[] { 0.8431f, 1f }) },
            { "Death", (false, new[] { 0f, 0.4f, 0.669f, 1f }, new[] { 0f, 0.331f }) },
            { "Downed", (true, new[] { 0f, 1f }, None) },
            { "Revive", (false, new[] { 0f, 0.1828f, 0.3011f, 1f }, new[] { 0f, 0.6989f, 0.7849f, 1f }) },
            { "Sit_Enter", (false, new[] { 0f, 1f }, new[] { 0f, 0.1266f, 0.3038f, 1f }) },
            { "Sit_Idle", (true, new[] { 0f, 1f }, new[] { 0f, 1f }) },
            { "Sit_Exit", (false, new[] { 0f, 1f }, new[] { 0f, 0.7143f, 0.873f, 1f }) },
            { "Swim_Idle", (true, new[] { 0.25f, 0.98f }, new[] { 0.29f, 0.685f }) },
            { "Swim_F", (true, None, None) },
            { "Climb", (false, None, None) },
            { "Grip", (true, new[] { 0f, 1f }, new[] { 0f, 1f }) },
            { "Idle_Look", (false, new[] { 0f, 1f }, new[] { 0f, 1f }) },
            { "Idle_Gauge", (false, new[] { 0f, 1f }, new[] { 0f, 1f }) },
        };

        /// <summary>A clip's two stance curves. <see cref="Free"/> stands for a clip the table doesn't know.</summary>
        private sealed class Stance
        {
            public AnimationCurve L, R;
        }

        private static readonly Stance Free = new Stance();
        private static Dictionary<string, Stance> byName;
        private static readonly Dictionary<AnimationClip, Stance> ByClip = new Dictionary<AnimationClip, Stance>();
        private static readonly List<AnimatorClipInfo> Infos = new List<AnimatorClipInfo>(16);

        /// <summary>1 while the foot is planted, eased over 4% of the cycle at each edge, keyed every 2% with smooth
        /// tangents. DiverImportSetup bakes this same curve into each clip as FootL/FootR.</summary>
        public static AnimationCurve Curve(float[] windows, bool loop)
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

        /// <summary>Each foot's stance on the base layer this frame (no allocation).</summary>
        public static void Read(Animator animator, out float left, out float right)
        {
            animator.GetCurrentAnimatorClipInfo(0, Infos);
            State(animator.GetCurrentAnimatorStateInfo(0), out left, out right);
            if (!animator.IsInTransition(0)) return;
            animator.GetNextAnimatorClipInfo(0, Infos);
            State(animator.GetNextAnimatorStateInfo(0), out float nextL, out float nextR);
            float w = Mathf.Clamp01(animator.GetAnimatorTransitionInfo(0).normalizedTime);
            left = Mathf.Lerp(left, nextL, w);
            right = Mathf.Lerp(right, nextR, w);
        }

        /// <summary>The clips in <see cref="Infos"/> at the state's time, each by its share of the state's blend (the
        /// children of a blend tree run in step). A clip without stance windows has both feet free.</summary>
        private static void State(AnimatorStateInfo state, out float left, out float right)
        {
            if (byName == null)
            {
                byName = new Dictionary<string, Stance>();
                foreach (KeyValuePair<string, (bool Loop, float[] L, float[] R)> kv in Windows)
                    byName[kv.Key] = new Stance { L = Curve(kv.Value.L, kv.Value.Loop), R = Curve(kv.Value.R, kv.Value.Loop) };
            }

            float t = state.loop ? Mathf.Repeat(state.normalizedTime, 1f) : Mathf.Clamp01(state.normalizedTime);
            float l = 0f, r = 0f, sum = 0f;
            for (int i = 0; i < Infos.Count; i++)
            {
                AnimatorClipInfo info = Infos[i];
                if (info.clip == null || info.weight <= 0f) continue;
                sum += info.weight;
                if (!ByClip.TryGetValue(info.clip, out Stance c))
                {
                    // Object.name makes a new string on every read (30 B a frame per caller in the perf capture), so each
                    // clip is found by its name once.
                    c = byName.TryGetValue(info.clip.name, out Stance named) ? named : Free;
                    ByClip[info.clip] = c;
                }

                if (c == Free) continue;
                l += info.weight * c.L.Evaluate(t);
                r += info.weight * c.R.Evaluate(t);
            }

            left = sum > 0f ? l / sum : 0f;
            right = sum > 0f ? r / sum : 0f;
        }
    }
}

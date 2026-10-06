using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace SubGame.EditorTools.Validation
{
    /// <summary>
    /// Quantitative animation gates (added by the 2026-10 playtest pass, kept as a validation tool).
    /// Samples every clip of the player character at 120 Hz on the real Humanoid avatar (AnimationMode) and measures:
    /// planted-foot slide (in-place clips are corrected by their authored ground velocity), stance ratio and cadence,
    /// loop pose/velocity seams, jitter (high-frequency residual) and jerk of key bones, plus the in-game playback rate
    /// and cadence the controller speeds produce. Writes Docs/Playtest/Logs/animation_gates.md.
    /// Contact model (B2 loop 2, the same rule as build_diver_hd.py): the sole has three points (heel under the ankle,
    /// ball, toe tip, each carried by its own bone and measured from its bind-pose height); the lowest is the contact
    /// point, in contact when within 2 cm of the floor, moving vertically under 0.25 m/s and over the ground under
    /// 0.6 m/s. Loop 1's ball-only rule counted heel strikes and toe roll-off as slides.
    /// Run: menu SubGame/Validation/Animation Gates, or exec SubGame.EditorTools.Validation.AnimationValidator.Run
    /// </summary>
    public static class AnimationValidator
    {
        public const string ReportPath = "Docs/Playtest/Logs/animation_gates.md";
        public static string DebugClip = "";
        private static readonly List<string> DebugLines = new List<string>();

        /// <summary>Debug (B2 loops): per-sample contact data of one clip's left foot, written to Temp/.</summary>
        public static string DebugContacts(string clipName)
        {
            DebugClip = clipName;
            DebugLines.Clear();
            Run();
            DebugClip = "";
            File.WriteAllLines("Temp/contacts_" + clipName + ".txt", DebugLines);
            return DebugLines.Count.ToString();
        }
        public static string ModelPath = DiverImportSetup.ModelPath;
        public static string ClipsJsonPath = DiverImportSetup.ClipsJson;
        private const float Hz = 120f;

        // Gates (see Docs/Playtest/AnimationResearch.md for the sources of these numbers).
        public const float SlideMeanGate = 0.03f;   // m/s mean planted-foot drift
        public const float SlideMaxGate = 0.08f;    // m/s worst frame
        public const float LoopPoseGate = 1.0f;     // deg, max bone rotation difference first vs last frame
        public const float LoopVelGate = 30f;       // deg/s, max bone angular-velocity difference across the seam
        public const float JitterGate = 0.02f;      // share of joint-rotation power above 10 Hz (research section 6: pass <= 2%)
        public const float HipsJerkGate = 400f;     // m/s^3 RMS jerk of the hips, loops and gentle one-shots
        public const float ImpactJerkGate = 900f;   // one-shot impacts (jump, land, knockback, climb): a landing must jolt

        private static readonly HumanBodyBones[] KeyBones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
            HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm,
        };

        public class ClipResult
        {
            public string Name;
            public float Length, AuthoredSpeed, SlideMean, SlideMax, StanceL, StanceR, Cadence, LoopPose, LoopVel, Jitter, HipsJerk;
            public bool Loop, Locomotion;
            public List<string> Fails = new List<string>();
        }

        /// <summary>Debug (B2 loops): the left foot and toes positions of one clip at 30 Hz, Humanoid-sampled.</summary>
        public static string DumpFeet(string clipName)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>().FirstOrDefault(c => c.name == clipName);
            if (prefab == null || clip == null) return "missing";
            var go = (GameObject)UnityEngine.Object.Instantiate(prefab);
            go.hideFlags = HideFlags.DontSave;
            var sb = new StringBuilder();
            try
            {
                Animator a = go.GetComponent<Animator>();
                Transform foot = a.GetBoneTransform(HumanBodyBones.LeftFoot), toes = a.GetBoneTransform(HumanBodyBones.LeftToes);
                Quaternion relBind = Quaternion.Inverse(foot.rotation) * toes.rotation;
                sb.AppendLine($"BIND toesRelFoot {relBind.eulerAngles} toesLocal {toes.localRotation.eulerAngles}");
                bool started = !AnimationMode.InAnimationMode();
                if (started) AnimationMode.StartAnimationMode();
                int frames = Mathf.RoundToInt(clip.length * 30f);
                for (int i = 0; i <= frames; i++)
                {
                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(go, clip, i / 30f);
                    AnimationMode.EndSampling();
                    Quaternion rel = Quaternion.Inverse(foot.rotation) * toes.rotation;
                    sb.AppendLine($"F{i:00} foot {foot.position.x:0.000} {foot.position.y:0.000} {foot.position.z:0.000} toes {toes.position.x:0.000} {toes.position.y:0.000} {toes.position.z:0.000} toeBend {Quaternion.Angle(relBind, rel):0.0} footPitch {Vector3.SignedAngle(Vector3.ProjectOnPlane(toes.position - foot.position, Vector3.right), Vector3.forward, Vector3.right):0.0}");
                }

                if (started) AnimationMode.StopAnimationMode();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }

            File.WriteAllText("Temp/feet_" + clipName + ".txt", sb.ToString());
            return "ok";
        }

        /// <summary>Debug: the left/right leg muscles and the local angular speed of each leg bone at 60 Hz over a clip
        /// (Temp/muscles_[clip].txt); a muscle sitting at its limit shows as a run of identical values.</summary>
        public static string DumpMuscles(string clipName)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>().FirstOrDefault(c => c.name == clipName);
            if (prefab == null || clip == null) return "missing";
            var go = (GameObject)UnityEngine.Object.Instantiate(prefab);
            go.hideFlags = HideFlags.DontSave;
            var sb = new StringBuilder();
            try
            {
                Animator a = go.GetComponent<Animator>();
                var handler = new HumanPoseHandler(a.avatar, go.transform);
                var pose = new HumanPose();
                string[] names = HumanTrait.MuscleName;
                int[] pick = Enumerable.Range(0, names.Length).Where(i => names[i].Contains("Leg") || names[i].Contains("Foot") || names[i].Contains("Toes")).ToArray();
                sb.AppendLine("t | " + string.Join(" | ", pick.Select(i => names[i])) + " | wL(thigh,calf,foot) wR(thigh,calf,foot)");
                HumanBodyBones[] legs = { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot };
                Transform[] tr = legs.Select(a.GetBoneTransform).ToArray();
                Quaternion[] prev = null;
                bool started = !AnimationMode.InAnimationMode();
                if (started) AnimationMode.StartAnimationMode();
                int frames = Mathf.RoundToInt(clip.length * 60f);
                for (int i = 0; i <= frames; i++)
                {
                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(go, clip, i / 60f);
                    AnimationMode.EndSampling();
                    handler.GetHumanPose(ref pose);
                    Quaternion[] now = tr.Select(t => t.localRotation).ToArray();
                    string w = prev == null ? "" : string.Join(" ", Enumerable.Range(0, now.Length).Select(k => (Quaternion.Angle(prev[k], now[k]) * 60f).ToString("0")));
                    prev = now;
                    sb.AppendLine($"{i:00} | " + string.Join(" | ", pick.Select(k => pose.muscles[k].ToString("0.000"))) + " | " + w);
                }

                if (started) AnimationMode.StopAnimationMode();
                handler.Dispose();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }

            File.WriteAllText("Temp/muscles_" + clipName + ".txt", sb.ToString());
            return "ok";
        }

        [MenuItem("SubGame/Validation/Animation Gates")]
        public static void RunMenu() => Debug.Log(Run());

        public static string Run()
        {
            List<ClipResult> results = Measure(ModelPath, ClipsJsonPath, out string error);
            if (results == null) return error;
            return Write(results);
        }

        public static List<ClipResult> Measure(string modelPath, string clipsJson, out string error)
        {
            error = null;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (prefab == null)
            {
                error = "model not found: " + modelPath;
                return null;
            }

            Dictionary<string, DiverImportSetup.ClipMeta> meta = DiverImportSetup.LoadMeta().ToDictionary(c => c.name);
            List<AnimationClip> clips = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview", StringComparison.Ordinal)).ToList();
            var go = (GameObject)UnityEngine.Object.Instantiate(prefab);
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var results = new List<ClipResult>();
            try
            {
                Animator animator = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
                if (animator.avatar == null) animator.avatar = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Avatar>().FirstOrDefault();
                animator.applyRootMotion = false;
                // Sole reference from a flat-footed standing frame (Idle at t = 0), not the prefab's default pose,
                // whose feet are pitched about 20 degrees differently (B2 loop 5).
                AnimationClip idle = clips.FirstOrDefault(c => c.name == "Idle");
                bool startedMode = !AnimationMode.InAnimationMode();
                if (idle != null)
                {
                    if (startedMode) AnimationMode.StartAnimationMode();
                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(go, idle, 0f);
                    AnimationMode.EndSampling();
                }

                Sole sole = BindSole(animator);
                if (idle != null && startedMode) AnimationMode.StopAnimationMode();
                foreach (AnimationClip clip in clips)
                {
                    meta.TryGetValue(clip.name, out DiverImportSetup.ClipMeta m);
                    Vector2 v = m != null ? m.Speed : Vector2.zero;
                    bool locomotion = m != null && m.Locomotion;
                    ClipResult res = MeasureClip(animator, clip, new Vector3(v.x, 0f, v.y), clip.isLooping || (m != null && m.loop), locomotion, sole);
                    if (m != null && locomotion && m.stepsL != null && m.stepsR != null && clip.length > 0f)
                        res.Cadence = (m.stepsL.Length + m.stepsR.Length) / clip.length;
                    results.Add(res);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }

            return results;
        }

        /// <summary>Bind-pose geometry of the soles: heel and toe-tip offsets in their bones' spaces, rest heights.</summary>
        public struct Sole
        {
            public Vector3 HeelL, HeelR, TipL, TipR;
            public float BallHL, BallHR, TipHL, TipHR;
        }

        private static Sole BindSole(Animator a)
        {
            var s = new Sole();
            foreach (bool left in new[] { true, false })
            {
                Transform foot = a.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                Transform toes = a.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                if (foot == null || toes == null) continue;
                Vector3 fwd = Vector3.ProjectOnPlane(toes.position - foot.position, Vector3.up).normalized;
                Vector3 heel = new Vector3(foot.position.x, 0f, foot.position.z) - fwd * 0.03f;
                Vector3 tip = toes.position + fwd * 0.079f;
                Vector3 heelLocal = Quaternion.Inverse(foot.rotation) * (heel - foot.position);
                Vector3 tipLocal = Quaternion.Inverse(toes.rotation) * (tip - toes.position);
                if (left)
                {
                    s.HeelL = heelLocal;
                    s.TipL = tipLocal;
                    s.BallHL = toes.position.y;
                    s.TipHL = tip.y;
                }
                else
                {
                    s.HeelR = heelLocal;
                    s.TipR = tipLocal;
                    s.BallHR = toes.position.y;
                    s.TipHR = tip.y;
                }
            }

            return s;
        }

        public static ClipResult MeasureClip(Animator animator, AnimationClip clip, Vector3 travel, bool loop, bool locomotion, Sole sole)
        {
            var r = new ClipResult { Name = clip.name, Length = clip.length, AuthoredSpeed = travel.magnitude, Loop = loop, Locomotion = locomotion };
            int n = Mathf.Max(3, Mathf.RoundToInt(clip.length * Hz) + 1);
            float dt = clip.length / (n - 1);
            var frames = new List<Dictionary<HumanBodyBones, (Vector3 p, Quaternion q)>>(n);
            // AnimationMode sampling drives the Humanoid avatar exactly like the Animation window does.
            bool started = !AnimationMode.InAnimationMode();
            if (started) AnimationMode.StartAnimationMode();
            try
            {
                for (int i = 0; i < n; i++)
                {
                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(animator.gameObject, clip, i * dt);
                    AnimationMode.EndSampling();
                    var frame = new Dictionary<HumanBodyBones, (Vector3, Quaternion)>();
                    foreach (HumanBodyBones b in KeyBones.Concat(new[] { HumanBodyBones.LeftToes, HumanBodyBones.RightToes, HumanBodyBones.Neck, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg }).Distinct())
                    {
                        Transform t = animator.GetBoneTransform(b);
                        if (t != null) frame[b] = (t.position, t.rotation);
                    }

                    frames.Add(frame);
                }
            }
            finally
            {
                if (started) AnimationMode.StopAnimationMode();
            }

            // ---- foot contact and slide (in-place clip: ground velocity = model velocity + authored velocity)
            var slides = new List<float>();
            int contactsL = 0, contactsR = 0, stanceFramesL = 0, stanceFramesR = 0;
            foreach (bool left in new[] { true, false })
            {
                HumanBodyBones foot = left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot;
                HumanBodyBones toe = left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes;
                if (!frames[0].ContainsKey(foot) || !frames[0].ContainsKey(toe)) continue;
                Vector3 heelLocal = left ? sole.HeelL : sole.HeelR, tipLocal = left ? sole.TipL : sole.TipR;
                float ballH = left ? sole.BallHL : sole.BallHR, tipH = left ? sole.TipHL : sole.TipHR;

                // Three sole points with their heights above the floor (0 = touching).
                (Vector3 p, float h) Point(Dictionary<HumanBodyBones, (Vector3 p, Quaternion q)> f, int k)
                {
                    if (k == 0)
                    {
                        Vector3 q = f[foot].p + f[foot].q * heelLocal;
                        return (q, q.y);
                    }

                    if (k == 1) return (f[toe].p, f[toe].p.y - ballH);
                    Vector3 t = f[toe].p + f[toe].q * tipLocal;
                    return (t, t.y - tipH);
                }

                bool prev = false;
                float lastContactEnd = -1f;
                bool firstContact = false, lastContact = false;
                // Slide is measured at the clip's keys (what was authored): between keys Unity interpolates muscle
                // curves and a planted foot can sag a few millimetres; at runtime DiverIK pins it (in-game gate).
                int keyStep = Mathf.Max(1, Mathf.RoundToInt(Hz / Mathf.Max(1f, clip.frameRate)));
                for (int i = 1; i < n - 1; i++)
                {
                    if (i % keyStep != 0) continue;
                    int c = 0;
                    float best = float.MaxValue;
                    for (int k = 0; k < 3; k++)
                    {
                        float hk = Point(frames[i], k).h;
                        if (hk < best)
                        {
                            best = hk;
                            c = k;
                        }
                    }

                    int ia = Mathf.Max(0, i - keyStep), ib = Mathf.Min(n - 1, i + keyStep);
                    Vector3 v = (Point(frames[ib], c).p - Point(frames[ia], c).p) / ((ib - ia) * dt) + travel;
                    float ground = new Vector2(v.x, v.z).magnitude;
                    bool contact = best < 0.02f && Mathf.Abs(v.y) < 0.25f && ground < 0.6f;
                    if (DebugClip == clip.name && left) DebugLines.Add($"{i * dt:0.000} piv={c} h={best:0.0000} vy={v.y:0.000} ground={ground:0.000} contact={contact}");
                    if (contact)
                    {
                        slides.Add(ground);
                        if (left) stanceFramesL++;
                        else stanceFramesR++;
                        // A heel-strike then toe-contact inside one stance must not count as two steps.
                        if (!prev && (lastContactEnd < 0f || i * dt - lastContactEnd > 0.3f))
                        {
                            if (left) contactsL++;
                            else contactsR++;
                        }
                    }
                    else if (prev)
                    {
                        lastContactEnd = i * dt;
                    }

                    if (i == 1) firstContact = contact;
                    if (i == n - 2) lastContact = contact;
                    prev = contact;
                }

                // A stance that wraps around the loop seam was counted at both ends.
                if (loop && firstContact && lastContact)
                {
                    if (left) contactsL = Mathf.Max(1, contactsL - 1);
                    else contactsR = Mathf.Max(1, contactsR - 1);
                }
            }

            if (r.Locomotion && slides.Count > 0)
            {
                r.SlideMean = slides.Average();
                r.SlideMax = Percentile(slides, 0.95f);
                int keyStepS = Mathf.Max(1, Mathf.RoundToInt(Hz / Mathf.Max(1f, clip.frameRate)));
                r.StanceL = stanceFramesL / (float)((n - 2) / keyStepS);
                r.StanceR = stanceFramesR / (float)((n - 2) / keyStepS);
                r.Cadence = (contactsL + contactsR) / clip.length;
            }

            // ---- loop seam: pose and angular velocity across the wrap
            if (loop && n > 4)
            {
                // The seam step is the angular-speed change across the wrap, minus what the clip itself does between
                // neighbouring samples there (a fast but continuous motion is not a seam): a kink is the jump across
                // the seam beyond the largest step among the two samples on either side.
                float maxPose = 0f, maxVel = 0f;
                string worst = "";
                foreach (HumanBodyBones b in KeyBones)
                {
                    if (!frames[0].ContainsKey(b)) continue;
                    Quaternion q0 = Local(frames[0], b), qN = Local(frames[n - 1], b);
                    maxPose = Mathf.Max(maxPose, Quaternion.Angle(q0, qN));
                    float W(int i) => Quaternion.Angle(Local(frames[i], b), Local(frames[i + 1], b)) / dt;
                    float w0 = W(0), w1 = W(1), wN = W(n - 2), wN1 = W(n - 3);
                    float across = Mathf.Abs(w0 - wN);
                    float local = Mathf.Max(Mathf.Abs(w1 - w0), Mathf.Abs(wN - wN1));
                    float kink = Mathf.Max(0f, across - local);
                    if (kink > maxVel)
                    {
                        maxVel = kink;
                        worst = $"{b} w0={w0:0} wN={wN:0} w1={w1:0} wN1={wN1:0}";
                    }
                }

                if (maxVel > LoopVelGate) Debug.Log($"[AGENT] seam {clip.name}: {worst}");

                r.LoopPose = maxPose;
                r.LoopVel = maxVel;
            }

            // ---- jitter: the share of each key bone's rotation power above 10 Hz (research section 6). The signal is
            // the rotation vector (axis * angle) of the bone relative to the hips, from its first sample; detrended,
            // Hann-windowed for one-shots, then a DFT. Locomotion lives below ~3.5 Hz; noise and popping keys show up
            // above 10 Hz. (Loop 1 used a positional residual, which called any fast but smooth motion jitter.)
            float worstShare = 0f;
            foreach (HumanBodyBones b in KeyBones)
            {
                if (!frames[0].ContainsKey(b) || n < 16) continue;
                // Integrated frame-to-frame rotation increments (in the bone's own frame): a continuous signal even when
                // the bone turns more than 180 degrees from its first pose (a swim stroke), where a rotation vector
                // relative to the first sample wraps and fakes high frequencies.
                var comp = new float[3][];
                for (int c = 0; c < 3; c++) comp[c] = new float[n];
                Vector3 acc = Vector3.zero;
                for (int i = 1; i < n; i++)
                {
                    Quaternion d = Quaternion.Inverse(Local(frames[i - 1], b)) * Local(frames[i], b);
                    if (d.w < 0f) d = new Quaternion(-d.x, -d.y, -d.z, -d.w);
                    float sinHalf = Mathf.Sqrt(d.x * d.x + d.y * d.y + d.z * d.z);
                    float angle = 2f * Mathf.Atan2(sinHalf, d.w) * Mathf.Rad2Deg;
                    acc += sinHalf > 1e-7f ? new Vector3(d.x, d.y, d.z) / sinHalf * angle : Vector3.zero;
                    comp[0][i] = acc.x;
                    comp[1][i] = acc.y;
                    comp[2][i] = acc.z;
                }

                double total = 0, high = 0;
                int m = loop ? n - 1 : n;           // a loop's last sample repeats the first
                for (int c = 0; c < 3; c++)
                {
                    float[] x = comp[c];
                    // Detrend (mean for loops; mean and slope for one-shots) and window one-shots.
                    double mean = 0, slope = 0;
                    for (int i = 0; i < m; i++) mean += x[i];
                    mean /= m;
                    // Integrated increments may not close exactly over a loop: remove the trend for loops too.
                    {
                        double sx = 0, sxx = 0;
                        for (int i = 0; i < m; i++)
                        {
                            double t = i - (m - 1) / 2.0;
                            sx += t * (x[i] - mean);
                            sxx += t * t;
                        }

                        slope = sxx > 0 ? sx / sxx : 0;
                    }

                    var y = new double[m];
                    for (int i = 0; i < m; i++)
                    {
                        double t = i - (m - 1) / 2.0;
                        // Hann window always: the integrated rotation of a 3D loop doesn't close exactly, and the
                        // leftover ramp would leak into every frequency bin.
                        double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (m - 1));
                        y[i] = (x[i] - mean - slope * t) * w;
                    }

                    for (int k = 1; k <= m / 2; k++)
                    {
                        double re = 0, im = 0;
                        for (int i = 0; i < m; i++)
                        {
                            double ph = 2 * Math.PI * k * i / m;
                            re += y[i] * Math.Cos(ph);
                            im -= y[i] * Math.Sin(ph);
                        }

                        double power = re * re + im * im;
                        double freq = k * Hz / m;
                        total += power;
                        if (freq > 10.0) high += power;
                    }
                }

                // Bones that barely move (an idle's feet) have no meaningful spectrum.
                if (total > m * 0.05 && high / total > worstShare)
                {
                    worstShare = (float)(high / total);
                    if (worstShare > JitterGate) Debug.Log($"[AGENT] jitter {clip.name}: {b} {worstShare * 100f:0.0}% (total {total:0})");
                }
            }

            r.Jitter = worstShare;
            if (frames[0].ContainsKey(HumanBodyBones.Hips) && n > 6)
            {
                var jerks = new List<float>();
                // Jerk on a 1/30 s stride so 120 Hz quantisation noise does not dominate.
                int s = Mathf.Max(1, Mathf.RoundToInt(Hz / 30f));
                float h = s * dt;
                for (int i = 0; i + 3 * s < n; i++)
                {
                    Vector3 p0 = frames[i][HumanBodyBones.Hips].p, p1 = frames[i + s][HumanBodyBones.Hips].p, p2 = frames[i + 2 * s][HumanBodyBones.Hips].p, p3 = frames[i + 3 * s][HumanBodyBones.Hips].p;
                    jerks.Add(((p3 - 3f * p2 + 3f * p1 - p0) / (h * h * h)).sqrMagnitude);
                }

                r.HipsJerk = jerks.Count > 0 ? Mathf.Sqrt(jerks.Average()) : 0f;
            }

            if (r.Locomotion && (r.SlideMean > SlideMeanGate || r.SlideMax > SlideMaxGate)) r.Fails.Add($"foot slide {r.SlideMean * 100f:0.0}/{r.SlideMax * 100f:0.0} cm/s");
            if (loop && r.LoopPose > LoopPoseGate) r.Fails.Add($"loop pose seam {r.LoopPose:0.0} deg");
            if (loop && r.LoopVel > LoopVelGate) r.Fails.Add($"loop velocity seam {r.LoopVel:0} deg/s");
            if (r.Jitter > JitterGate) r.Fails.Add($"jitter {r.Jitter * 100f:0.0}% above 10 Hz");
            bool impact = clip.name.StartsWith("Jump", StringComparison.Ordinal) || clip.name == "Land" || clip.name == "Knockback" || clip.name == "Climb" || clip.name == "Death";
            float jerkGate = impact ? ImpactJerkGate : HipsJerkGate;
            if (r.HipsJerk > jerkGate) r.Fails.Add($"hips jerk {r.HipsJerk:0} m/s^3");
            return r;
        }

        private static Quaternion Local(Dictionary<HumanBodyBones, (Vector3 p, Quaternion q)> f, HumanBodyBones b)
        {
            // Rotation relative to the hips so whole-body drift does not count as a seam.
            Quaternion hips = f.ContainsKey(HumanBodyBones.Hips) ? f[HumanBodyBones.Hips].q : Quaternion.identity;
            return b == HumanBodyBones.Hips ? f[b].q : Quaternion.Inverse(hips) * f[b].q;
        }

        private static float Percentile(List<float> values, float p)
        {
            List<float> s = values.OrderBy(x => x).ToList();
            return s[Mathf.Clamp(Mathf.RoundToInt(p * (s.Count - 1)), 0, s.Count - 1)];
        }

        /// <summary>In-game playback: what the controller speeds do to each clip (DiverController + DiverAnimator constants).</summary>
        public static string GameSpeedTable(List<ClipResult> results, float walk, float sprint, float strafeFactor, float backFactor)
        {
            var sb = new StringBuilder();
            sb.AppendLine("| Movement | Game speed (m/s) | Clip | Clip speed (m/s) | Playback rate | Cadence in game (steps/s) | Natural cadence for that speed |");
            sb.AppendLine("|---|---|---|---|---|---|---|");
            void Row(string label, float speed, string clipName)
            {
                ClipResult c = results.FirstOrDefault(x => x.Name == clipName);
                if (c == null || c.AuthoredSpeed <= 0f) return;
                float rate = Mathf.Clamp(speed / c.AuthoredSpeed, 0.5f, 1.8f);
                float natural = NaturalCadence(speed, clipName.StartsWith("Run", StringComparison.Ordinal) || clipName.StartsWith("Trot", StringComparison.Ordinal));
                sb.AppendLine($"| {label} | {speed:0.00} | {clipName} | {c.AuthoredSpeed:0.00} | {rate:0.00}x | {c.Cadence * rate:0.00} | {natural:0.00} |");
            }

            Row("Walk forward", walk, "Walk_F");
            Row("Walk backward", walk * backFactor, "Walk_B");
            Row("Side step", walk * strafeFactor, "Walk_L");
            Row("Diagonal forward", walk, "Walk_FL");
            Row("Diagonal back", walk * backFactor, "Walk_BL");
            Row("Sprint (trot)", sprint, "Trot_F");
            return sb.ToString();
        }

        /// <summary>Empirical step frequency vs speed for adults (walk: ~1.8 steps/s at 1.3 m/s; run ~2.6-2.9 steps/s).</summary>
        public static float NaturalCadence(float speed, bool run)
        {
            if (run) return Mathf.Lerp(2.5f, 2.95f, Mathf.InverseLerp(2.5f, 5f, speed));
            // Walking cadence grows roughly with sqrt(speed): ~1.65 at 1.0 m/s, ~1.85 at 1.4, ~2.0 at 1.8.
            return 1.65f * Mathf.Pow(Mathf.Max(0.3f, speed), 0.45f);
        }

        private static string Write(List<ClipResult> results)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Animation gates (generated)");
            sb.AppendLine();
            sb.AppendLine($"`SubGame.EditorTools.Validation.AnimationValidator`, {DateTime.Now:yyyy-MM-dd HH:mm}, model `{ModelPath}`, sampled at {Hz:0} Hz.");
            sb.AppendLine($"Gates: slide mean < {SlideMeanGate * 100f:0} cm/s and p95 < {SlideMaxGate * 100f:0} cm/s (at the clip keys); loop seam < {LoopPoseGate:0.0} deg and a velocity kink < {LoopVelGate:0} deg/s beyond the clip's own neighbouring steps; jitter: joint-rotation power above 10 Hz < {JitterGate * 100f:0}%; hips jerk < {HipsJerkGate:0} m/s^3 RMS ({ImpactJerkGate:0} for impact one-shots).");
            sb.AppendLine();
            sb.AppendLine("| Clip | Len (s) | Loop | Speed (m/s) | Slide mean / p95 (cm/s) | Stance L/R | Cadence (steps/s) | Loop seam (deg, deg/s) | Jitter (>10 Hz) | Hips jerk (m/s^3) | Result |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (ClipResult r in results.OrderBy(r => r.Name))
            {
                sb.AppendLine($"| {r.Name} | {r.Length:0.00} | {(r.Loop ? "y" : "n")} | {(r.Locomotion ? r.AuthoredSpeed.ToString("0.00") : "-")} | " +
                              $"{(r.Locomotion ? $"{r.SlideMean * 100f:0.0} / {r.SlideMax * 100f:0.0}" : "-")} | {(r.Locomotion ? $"{r.StanceL:P0} / {r.StanceR:P0}" : "-")} | {(r.Locomotion ? r.Cadence.ToString("0.00") : "-")} | " +
                              $"{(r.Loop ? $"{r.LoopPose:0.0}, {r.LoopVel:0}" : "-")} | {r.Jitter * 100f:0.0}% | {r.HipsJerk:0} | {(r.Fails.Count == 0 ? "PASS" : "FAIL: " + string.Join("; ", r.Fails))} |");
            }

            sb.AppendLine();
            sb.AppendLine("## In-game playback (controller speeds vs clip speeds)");
            sb.AppendLine();
            sb.AppendLine(GameSpeedTable(results, 1.08f, 2.0f, 0.42f, 0.86f));
            int fails = results.Count(r => r.Fails.Count > 0);
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath) ?? ".");
            File.WriteAllText(ReportPath, sb.ToString());
            return $"animation gates: {results.Count} clips, {fails} failing; report {ReportPath}";
        }
    }
}

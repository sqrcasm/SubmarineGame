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
    /// Samples every clip of the player character at 120 Hz through a PlayableGraph on the real Humanoid avatar and
    /// measures: planted-foot slide (in-place clips are corrected by their authored ground speed), stance ratio and
    /// cadence, loop pose/velocity seams, jitter (high-frequency residual) and jerk of key bones, plus the in-game
    /// playback rate and cadence the controller speeds produce. Writes Docs/Playtest/Logs/animation_gates.md.
    /// Run: menu SubGame/Validation/Animation Gates, or exec SubGame.EditorTools.Validation.AnimationValidator.Run
    /// </summary>
    public static class AnimationValidator
    {
        public const string ReportPath = "Docs/Playtest/Logs/animation_gates.md";
        public static string ModelPath = "Assets/Art/Characters/Diver/SK_Diver.fbx";
        public static string ClipsJsonPath = "Assets/Art/Characters/Diver/SK_Diver_clips.json";
        private const float Hz = 120f;

        // Gates (see Docs/Playtest/AnimationResearch.md for the sources of these numbers).
        public const float SlideMeanGate = 0.03f;   // m/s mean planted-foot drift
        public const float SlideMaxGate = 0.08f;    // m/s worst frame
        public const float LoopPoseGate = 1.0f;     // deg, max bone rotation difference first vs last frame
        public const float LoopVelGate = 30f;       // deg/s, max bone angular-velocity difference across the seam
        public const float JitterGate = 0.0015f;    // m RMS residual vs 5-tap smoothing on key bones
        public const float HipsJerkGate = 400f;     // m/s^3 RMS jerk of the hips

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

            Dictionary<string, (float speed, bool loop)> meta = ReadMeta(clipsJson);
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
                foreach (AnimationClip clip in clips)
                {
                    meta.TryGetValue(clip.name, out (float speed, bool loop) m);
                    results.Add(MeasureClip(animator, clip, m.speed, clip.isLooping || m.loop));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }

            return results;
        }

        private static Dictionary<string, (float, bool)> ReadMeta(string path)
        {
            var d = new Dictionary<string, (float, bool)>();
            if (!File.Exists(path)) return d;
            // Tiny parser for {"Name": {"duration": x, "loop": b, "speed": y}, ...} (JsonUtility can't read dictionaries).
            string json = File.ReadAllText(path);
            int i = 0;
            while ((i = json.IndexOf('"', i)) >= 0)
            {
                int j = json.IndexOf('"', i + 1);
                string key = json.Substring(i + 1, j - i - 1);
                int open = json.IndexOf('{', j);
                int close = json.IndexOf('}', open);
                if (open < 0 || close < 0) break;
                string body = json.Substring(open, close - open);
                float speed = 0f;
                int sp = body.IndexOf("\"speed\"", StringComparison.Ordinal);
                if (sp >= 0)
                {
                    string num = new string(body.Substring(body.IndexOf(':', sp) + 1).TrimStart().TakeWhile(ch => char.IsDigit(ch) || ch == '.' || ch == '-').ToArray());
                    float.TryParse(num, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out speed);
                }

                d[key] = (speed, body.Contains("\"loop\": true"));
                i = close + 1;
            }

            return d;
        }

        private static Vector3 DirectionOf(string clipName)
        {
            if (clipName.EndsWith("_B", StringComparison.Ordinal)) return Vector3.back;
            if (clipName.EndsWith("_L", StringComparison.Ordinal)) return Vector3.left;
            if (clipName.EndsWith("_R", StringComparison.Ordinal)) return Vector3.right;
            return Vector3.forward;
        }

        public static ClipResult MeasureClip(Animator animator, AnimationClip clip, float authoredSpeed, bool loop)
        {
            var r = new ClipResult { Name = clip.name, Length = clip.length, AuthoredSpeed = authoredSpeed, Loop = loop, Locomotion = authoredSpeed > 0.01f };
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

            // ---- foot contact and slide (in-place clip: ground velocity = model velocity + authored speed * direction)
            Vector3 travel = DirectionOf(clip.name) * authoredSpeed;
            var slides = new List<float>();
            int contactsL = 0, contactsR = 0, stanceFramesL = 0, stanceFramesR = 0;
            foreach (bool left in new[] { true, false })
            {
                HumanBodyBones foot = left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot;
                HumanBodyBones toe = left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes;
                if (!frames[0].ContainsKey(foot)) continue;
                float[] h = frames.Select(f => Mathf.Min(f[foot].p.y, f.ContainsKey(toe) ? f[toe].p.y : f[foot].p.y)).ToArray();
                float hMin = h.Min();
                bool prev = false;
                float lastContactEnd = -1f;
                bool firstContact = false, lastContact = false;
                for (int i = 1; i < n - 1; i++)
                {
                    Vector3 pa = f2(frames[i - 1], foot, toe), pb = f2(frames[i + 1], foot, toe);
                    Vector3 v = (pb - pa) / (2f * dt) + travel;
                    bool contact = h[i] < hMin + 0.03f && Mathf.Abs(v.y) < 0.25f;
                    if (contact)
                    {
                        slides.Add(new Vector2(v.x, v.z).magnitude);
                        if (left) stanceFramesL++;
                        else stanceFramesR++;
                        // A heel-strike then toe-contact inside one stance must not count as two steps.
                        if (!prev && (lastContactEnd < 0f || i * dt - lastContactEnd > 0.12f))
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
                r.StanceL = stanceFramesL / (float)(n - 2);
                r.StanceR = stanceFramesR / (float)(n - 2);
                r.Cadence = (contactsL + contactsR) / clip.length;
            }

            // ---- loop seam: pose and angular velocity across the wrap
            if (loop && n > 4)
            {
                float maxPose = 0f, maxVel = 0f;
                foreach (HumanBodyBones b in KeyBones)
                {
                    if (!frames[0].ContainsKey(b)) continue;
                    Quaternion q0 = Local(frames[0], b), qN = Local(frames[n - 1], b);
                    maxPose = Mathf.Max(maxPose, Quaternion.Angle(q0, qN));
                    float w0 = Quaternion.Angle(Local(frames[0], b), Local(frames[1], b)) / dt;
                    float wN = Quaternion.Angle(Local(frames[n - 2], b), Local(frames[n - 1], b)) / dt;
                    maxVel = Mathf.Max(maxVel, Mathf.Abs(w0 - wN));
                }

                r.LoopPose = maxPose;
                r.LoopVel = maxVel;
            }

            // ---- jitter (residual vs 5-tap moving average) and hips jerk
            var residuals = new List<float>();
            foreach (HumanBodyBones b in KeyBones)
            {
                if (!frames[0].ContainsKey(b)) continue;
                for (int i = 2; i < n - 2; i++)
                {
                    Vector3 avg = (frames[i - 2][b].p + frames[i - 1][b].p + frames[i][b].p + frames[i + 1][b].p + frames[i + 2][b].p) / 5f;
                    residuals.Add((frames[i][b].p - avg).sqrMagnitude);
                }
            }

            r.Jitter = residuals.Count > 0 ? Mathf.Sqrt(residuals.Average()) : 0f;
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
            if (r.Jitter > JitterGate) r.Fails.Add($"jitter {r.Jitter * 1000f:0.0} mm");
            if (r.HipsJerk > HipsJerkGate) r.Fails.Add($"hips jerk {r.HipsJerk:0} m/s^3");
            return r;
        }

        private static Vector3 f2(Dictionary<HumanBodyBones, (Vector3 p, Quaternion q)> f, HumanBodyBones foot, HumanBodyBones toe)
        {
            // The lower of heel(ankle) and toe is the contact point that should stay planted.
            if (f.TryGetValue(toe, out (Vector3 p, Quaternion q) t) && t.p.y < f[foot].p.y) return t.p;
            return f[foot].p;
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
                float natural = NaturalCadence(speed, clipName.StartsWith("Run", StringComparison.Ordinal));
                sb.AppendLine($"| {label} | {speed:0.00} | {clipName} | {c.AuthoredSpeed:0.00} | {rate:0.00}x | {c.Cadence * rate:0.00} | {natural:0.00} |");
            }

            Row("Walk forward", walk, "Walk_F");
            Row("Walk backward", walk * backFactor, "Walk_B");
            Row("Strafe", walk * strafeFactor, "Walk_L");
            Row("Sprint", sprint, "Run_F");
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
            sb.AppendLine($"Gates: slide mean < {SlideMeanGate * 100f:0} cm/s and p95 < {SlideMaxGate * 100f:0} cm/s; loop seam < {LoopPoseGate:0.0} deg and < {LoopVelGate:0} deg/s; jitter < {JitterGate * 1000f:0.0} mm RMS; hips jerk < {HipsJerkGate:0} m/s^3 RMS.");
            sb.AppendLine();
            sb.AppendLine("| Clip | Len (s) | Loop | Speed (m/s) | Slide mean / p95 (cm/s) | Stance L/R | Cadence (steps/s) | Loop seam (deg, deg/s) | Jitter (mm) | Hips jerk (m/s^3) | Result |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (ClipResult r in results.OrderBy(r => r.Name))
            {
                sb.AppendLine($"| {r.Name} | {r.Length:0.00} | {(r.Loop ? "y" : "n")} | {(r.Locomotion ? r.AuthoredSpeed.ToString("0.00") : "-")} | " +
                              $"{(r.Locomotion ? $"{r.SlideMean * 100f:0.0} / {r.SlideMax * 100f:0.0}" : "-")} | {(r.Locomotion ? $"{r.StanceL:P0} / {r.StanceR:P0}" : "-")} | {(r.Locomotion ? r.Cadence.ToString("0.00") : "-")} | " +
                              $"{(r.Loop ? $"{r.LoopPose:0.0}, {r.LoopVel:0}" : "-")} | {r.Jitter * 1000f:0.00} | {r.HipsJerk:0} | {(r.Fails.Count == 0 ? "PASS" : "FAIL: " + string.Join("; ", r.Fails))} |");
            }

            sb.AppendLine();
            sb.AppendLine("## In-game playback (controller speeds vs clip speeds)");
            sb.AppendLine();
            sb.AppendLine(GameSpeedTable(results, 1.6f, 3.2f, 0.8f, 0.65f));
            int fails = results.Count(r => r.Fails.Count > 0);
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath) ?? ".");
            File.WriteAllText(ReportPath, sb.ToString());
            return $"animation gates: {results.Count} clips, {fails} failing; report {ReportPath}";
        }
    }
}

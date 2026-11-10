#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using SubGame.Core;
using UnityEngine;

namespace SubGame.Playtest
{
    /// <summary>
    /// The far end of the co-op playtest (milestone 3 follow-up, P1-6). In a development build started with
    /// <c>-client -ip 127.0.0.1 -port N -coopclient -cooplog path</c> it keeps running in the background and writes what this
    /// machine sees to the log: every toast, and its own diver as its owner knows it (down, seated, aboard, its breath) each
    /// time that changes; since milestone 4 also how it draws the Congregation's figures and the flares (WatchCongregation)
    /// and what its drawing test costs (MeasureDrawing). The host's playtest bot (the coop scenario) drives the diver through
    /// DiverController's debug requests and reads this log for what the remote crewmate was shown.
    /// </summary>
    public sealed class CoopClient : MonoBehaviour
    {
        private StreamWriter log;
        private string lastState;
        private float nextState;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!Environment.GetCommandLineArgs().Contains("-coopclient") || FindAnyObjectByType<CoopClient>() != null) return;
            var go = new GameObject("CoopClient");
            DontDestroyOnLoad(go);
            go.AddComponent<CoopClient>();
        }

        private void Awake()
        {
            Application.runInBackground = true;   // the host's editor has the focus; a paused client would time out
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-cooplog");
            string path = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Application.persistentDataPath, "coop_client.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            log = new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
            Toast.Shown += OnToast;
            CongregationFigure.Tolled += OnTolled;
            drawRecorder = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, "Congregation.Draw");
            Write($"client up, Unity {Application.unityVersion}");
        }

        private void OnDestroy()
        {
            Toast.Shown -= OnToast;
            CongregationFigure.Tolled -= OnTolled;
            drawRecorder.Dispose();
            log?.Dispose();
            log = null;
        }

        private void OnToast(string message, float seconds) => Write("TOAST " + message);

        /// <summary>The fallen bell's toll as it plays here (milestone 4, pass 2), and how far this machine's diver is from it.</summary>
        private void OnTolled(Vector3 at)
        {
            DiverController d = DiverController.Local;
            Write($"BELL {(d != null ? Vector3.Distance(d.transform.position, at) : -1f):0.0} m from the diver");
        }

        // Milestone 4: what this machine draws of the Congregation and the flares, checked every frame.
        private readonly System.Collections.Generic.Dictionary<CongregationFigure, Drawn> figures =
            new System.Collections.Generic.Dictionary<CongregationFigure, Drawn>();

        private struct Drawn
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public SubGame.Core.FigurePose Pose;
            public bool Lit;
            public Vector3 FirstLitPosition;     // where it was drawn when this run of lit frames began
            public float FirstLitYaw;
            public SubGame.Core.FigurePose FirstLitPose;
            public bool Reported;
            public string State;
        }
        private readonly System.Collections.Generic.HashSet<Flare> flaresSeen = new System.Collections.Generic.HashSet<Flare>();

        /// <summary>
        /// Every frame, as drawn: whether a light on this machine reaches each figure where it is drawn here, by the
        /// playtests' own light test (CongregationWatch: every crewmate's lamp as this machine draws it, its own diver's, the
        /// flares), written apart from the game's and never reading the figure's own hold. A figure that has moved 2 mm, turned
        /// 0.2 degree or changed pose since its run of lit frames began is logged once as HELDMOVE: stone moving in a light this
        /// crewmate sees (pass 2, R2-5: the old check read the figure's own pinned drawing, which can't move; R2-16: it used the
        /// game's test, and frame-to-frame thresholds missed a slow turn). Also a figure's lit, held, moving and pose as they
        /// change, by its network id, and each flare as it first appears here, with its age on the server's clock (a flare
        /// that arrives lit and young was carried by its spawn).
        /// </summary>
        private void WatchCongregation()
        {
            foreach (CongregationFigure f in CongregationFigure.All)
            {
                if (f == null) continue;
                var now = new Drawn { Position = f.DrawnPosition, Rotation = f.DrawnRotation, Pose = f.ShownPose };
                now.Lit = CongregationWatch.LitAsDrawn(now.Position, now.Rotation * Vector3.forward, now.Pose);
                now.State = $"lit={now.Lit} held={f.HeldHere} moving={f.IsMoving} pose={now.Pose}";
                bool known = figures.TryGetValue(f, out Drawn last);
                if (now.Lit && known && last.Lit)
                {
                    now.FirstLitPosition = last.FirstLitPosition;
                    now.FirstLitYaw = last.FirstLitYaw;
                    now.FirstLitPose = last.FirstLitPose;
                    now.Reported = last.Reported;
                    float moved = Vector3.Distance(now.Position, now.FirstLitPosition);
                    float turned = Mathf.Abs(Mathf.DeltaAngle(now.Rotation.eulerAngles.y, now.FirstLitYaw));
                    bool posed = now.Pose != now.FirstLitPose;
                    if (!now.Reported && (moved > 0.002f || turned > 0.2f || posed))
                    {
                        now.Reported = true;
                        Write($"HELDMOVE {f.NetworkObjectId} {moved * 1000f:0.0} mm, {turned:0.0} deg{(posed ? $", {now.FirstLitPose} -> {now.Pose}" : string.Empty)} since it was first lit");
                    }
                }
                else if (now.Lit)
                {
                    now.FirstLitPosition = now.Position;
                    now.FirstLitYaw = now.Rotation.eulerAngles.y;
                    now.FirstLitPose = now.Pose;
                }

                if (known && now.State != last.State) Write($"FIGURE {f.NetworkObjectId} {now.State}");
                figures[f] = now;
            }

            MeasureDrawing();

            foreach (Flare flare in Flare.All)
            {
                if (flare == null || !flaresSeen.Add(flare)) continue;
                Write($"FLARE age={flare.Age:0.00} holds={flare.Holds} tossed={flare.Tossing}");
            }
        }

        // A peer's drawing test, measured here (pass 2, R2-19: the marker was never read): its time each frame, summed over the
        // figures, from the start of the session.
        private Unity.Profiling.ProfilerRecorder drawRecorder;
        private double drawSum, drawWorst;
        private int drawFrames, drawTested;
        private float nextDrawLine;

        private void MeasureDrawing()
        {
            if (!drawRecorder.Valid || CongregationFigure.All.Count == 0) return;
            double ms = drawRecorder.LastValue / 1e6;
            drawSum += ms;
            drawWorst = Math.Max(drawWorst, ms);
            drawFrames++;
            if (ms > 0) drawTested++;
            if (Time.unscaledTime < nextDrawLine) return;
            nextDrawLine = Time.unscaledTime + 5f;
            Write($"DRAW {drawFrames} frames, {drawTested} with a test: {drawSum / drawFrames:0.000} ms a frame on average, {drawWorst:0.000} at worst");
        }

        /// <summary>The Congregation as this machine shows it: measured at the end of the frame, after every figure has pinned
        /// its drawing (pass 1, R1-8: measured in Update it read the drawing before LateUpdate pinned it).</summary>
        private System.Collections.IEnumerator Start()
        {
            var end = new WaitForEndOfFrame();
            while (true)
            {
                yield return end;
                WatchCongregation();
            }
        }

        private void Update()
        {
            if (Time.unscaledTime < nextState) return;
            nextState = Time.unscaledTime + 0.2f;
            DiverController d = DiverController.Local;
            string state = d == null
                ? "no diver"
                : $"diver {d.OwnerClientId} dead={d.IsDead} seated={d.IsSeated} aboard={d.CurrentInterior != null} weighted={d.IsWeighted} " +
                  $"breath={d.Breath.mode} {Where(d.transform)}";
            if (state == lastState) return;
            lastState = state;
            Write("STATE " + state);
        }

        /// <summary>Where this machine has its own diver: in its parent's frame when parented (the boat), else in the world, to
        /// the decimetre, so the host can compare its own copy.</summary>
        private static string Where(Transform t)
        {
            Vector3 p = t.parent != null ? t.localPosition : t.position;
            return $"{(t.parent != null ? "in " + t.parent.name : "world")} ({p.x:0.0},{p.y:0.0},{p.z:0.0})";
        }

        private void Write(string line)
        {
            log?.WriteLine($"[{Time.realtimeSinceStartup:0.00}] {line}");
        }
    }
}
#endif

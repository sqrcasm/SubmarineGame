#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SubGame.Playtest
{
    /// <summary>
    /// The far end of the co-op playtest (milestone 3 follow-up, P1-6). In a development build started with
    /// <c>-client -ip 127.0.0.1 -port N -coopclient -cooplog path</c> it keeps running in the background and writes what this
    /// machine sees to the log: every toast, and its own diver as its owner knows it (down, seated, aboard, its breath) each
    /// time that changes; since milestone 4 also how it draws the Congregation's figures and the flares (WatchCongregation). The host's playtest bot (the coop scenario) drives the diver through DiverController's debug
    /// requests and reads this log for what the remote crewmate was shown.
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
            Write($"client up, Unity {Application.unityVersion}");
        }

        private void OnDestroy()
        {
            Toast.Shown -= OnToast;
            CongregationFigure.Tolled -= OnTolled;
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
        private readonly System.Collections.Generic.Dictionary<CongregationFigure, (Vector3 drawn, bool held, string state)> figures =
            new System.Collections.Generic.Dictionary<CongregationFigure, (Vector3, bool, string)>();
        private readonly System.Collections.Generic.HashSet<Flare> flaresSeen = new System.Collections.Generic.HashSet<Flare>();
        private float nextHeldMove;

        /// <summary>
        /// Every frame: a figure drawn held here (this machine sees a light on it) that moved since the last frame, also
        /// drawn held, is logged as HELDMOVE (the rule seen from a crewmate's machine); a figure's held, moving and pose as
        /// they change; and each flare as it first appears here, with its age on the server's clock (a flare that arrives
        /// lit and young was carried by its spawn).
        /// </summary>
        private void WatchCongregation()
        {
            foreach (CongregationFigure f in CongregationFigure.All)
            {
                if (f == null) continue;
                Vector3 drawn = f.DrawnPosition;
                bool held = f.HeldHere;
                string state = $"held={held} moving={f.IsMoving} pose={f.ShownPose}";
                if (figures.TryGetValue(f, out (Vector3 drawn, bool held, string state) last))
                {
                    float moved = Vector3.Distance(drawn, last.drawn);
                    if (held && last.held && moved > 0.002f && Time.unscaledTime >= nextHeldMove)
                    {
                        nextHeldMove = Time.unscaledTime + 0.25f;
                        Write($"HELDMOVE {f.name} {moved * 1000f:0.0} mm");
                    }

                    if (state != last.state) Write($"FIGURE {f.name} {state}");
                }

                figures[f] = (drawn, held, state);
            }

            foreach (Flare flare in Flare.All)
            {
                if (flare == null || !flaresSeen.Add(flare)) continue;
                Write($"FLARE age={flare.Age:0.00} holds={flare.Holds} tossed={flare.Tossing}");
            }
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

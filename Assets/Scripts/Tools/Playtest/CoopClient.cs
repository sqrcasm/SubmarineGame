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
    /// time that changes. The host's playtest bot (the coop scenario) drives the diver through DiverController's debug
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
            Write($"client up, Unity {Application.unityVersion}");
        }

        private void OnDestroy()
        {
            Toast.Shown -= OnToast;
            log?.Dispose();
            log = null;
        }

        private void OnToast(string message, float seconds) => Write("TOAST " + message);

        private void Update()
        {
            if (Time.unscaledTime < nextState) return;
            nextState = Time.unscaledTime + 0.2f;
            DiverController d = DiverController.Local;
            string state = d == null
                ? "no diver"
                : $"diver {d.OwnerClientId} dead={d.IsDead} seated={d.IsSeated} aboard={d.CurrentInterior != null} weighted={d.IsWeighted} " +
                  $"breath={d.Breath.mode}";
            if (state == lastState) return;
            lastState = state;
            Write("STATE " + state);
        }

        private void Write(string line)
        {
            log?.WriteLine($"[{Time.realtimeSinceStartup:0.00}] {line}");
        }
    }
}
#endif

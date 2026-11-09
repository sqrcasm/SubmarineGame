using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SubGame.Core;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SubGame
{
    /// <summary>
    /// Automated performance capture for builds. Launch the player with <c>-perfcapture</c>: it waits for the session,
    /// then for each quality tier and a fixed set of viewpoints (hangar, dock, sub interior, open water) it measures
    /// CPU/GPU frame times (FrameTimingManager) and render counters (ProfilerRecorder), writes perf_results.md next to
    /// the executable and quits. Nothing runs without the flag.
    /// </summary>
    public class PerfCapture : MonoBehaviour
    {
        private struct View
        {
            public string Name;
            public Vector3 Position;
            public Vector3 Forward;
            public bool SubLocal;
            /// <summary>Lit by a copy of the diver's helmet lamp on the camera (the chapel has no other light).</summary>
            public bool Lamp;
        }

        private static readonly View[] Views =
        {
            new View { Name = "Hangar overview", Position = new Vector3(-10.5f, 5.2f, -17.5f), Forward = new Vector3(1.2f, -3.2f, 7f) },
            new View { Name = "Dock (sub + services)", Position = new Vector3(-8.2f, 1.75f, 3.4f), Forward = new Vector3(1f, -0.12f, -0.35f) },
            new View { Name = "Sub interior (mid deck)", Position = new Vector3(0.9f, 0.85f, -1.2f), Forward = new Vector3(-0.2f, -0.15f, 1f), SubLocal = true },
            new View { Name = "Open water under station", Position = new Vector3(-20f, -16f, 30f), Forward = new Vector3(0.45f, 0.3f, -1f) },
            // Milestone 2: the Sunken Chapel, 100 m down (ChapelBuilder.Site), seen as a diver sees it.
            new View { Name = "Chapel from the quay", Position = new Vector3(66f, -58f, 404f), Forward = new Vector3(-26f, -1.5f, 12f), Lamp = true },
            new View { Name = "Chapel nave", Position = new Vector3(36.4f, -59.05f, 416.3f), Forward = new Vector3(-1f, 0.05f, 0f), Lamp = true },
            new View { Name = "Chapel crypt", Position = new Vector3(15.6f, -62.25f, 415.3f), Forward = new Vector3(-5.2f, -0.9f, 2.3f), Lamp = true },
        };

        [SerializeField] private float warmupSeconds = 1.5f;
        [SerializeField] private float sampleSeconds = 4f;

        private readonly StringBuilder report = new StringBuilder();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!System.Environment.GetCommandLineArgs().Contains("-perfcapture")) return;
            RuntimeFlags.DisablePersistence = true;   // before any session can load or write a real save (CR-35)
            var go = new GameObject("PerfCapture");
            DontDestroyOnLoad(go);
            go.AddComponent<PerfCapture>();
        }

        private IEnumerator Start()
        {
            Application.targetFrameRate = -1;
            RuntimeFlags.DisablePersistence = true;
            float timeout = Time.realtimeSinceStartup + 30f;
            while ((GameSession.Instance == null || SubmarineVessel.Main == null || DiverController.Local == null) && Time.realtimeSinceStartup < timeout)
                yield return null;
            yield return new WaitForSeconds(2f);

            Camera playerCam = DiverController.Local != null ? DiverController.Local.PlayerCamera : null;
            GameObject camGo = playerCam != null ? Instantiate(playerCam.gameObject) : new GameObject("PerfCam", typeof(Camera));
            camGo.name = "PerfCam";
            foreach (AudioListener l in camGo.GetComponentsInChildren<AudioListener>()) Destroy(l);
            CameraRig rig = camGo.GetComponent<CameraRig>();
            if (rig != null) Destroy(rig);
            camGo.transform.SetParent(null);
            Camera cam = camGo.GetComponent<Camera>();
            cam.enabled = true;
            if (playerCam != null) playerCam.enabled = false;
            // The helmet lamp, for the views lit only by what a diver carries.
            Light helmet = DiverController.Local != null ? DiverController.Local.GetComponentInChildren<HelmetLamp>(true)?.GetComponent<Light>() : null;
            Light lamp = null;
            if (helmet != null)
            {
                lamp = Instantiate(helmet.gameObject, camGo.transform).GetComponent<Light>();
                foreach (MonoBehaviour mb in lamp.GetComponents<MonoBehaviour>()) Destroy(mb);
                lamp.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                lamp.intensity = 40f;
                lamp.enabled = false;
            }
            IEnvironmentProbe env = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude).OfType<IEnvironmentProbe>().FirstOrDefault();
            env?.SetViewOverride(cam);

            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var renderStats = handles.Select(ProfilerRecorderHandle.GetDescription)
                .Where(d => d.Category.Name == ProfilerCategory.Render.Name).Select(d => d.Name).OrderBy(x => x);
            Debug.Log("[PerfCapture] render counters: " + string.Join(", ", renderStats));

            report.AppendLine($"Device: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsMemorySize} MB), CPU: {SystemInfo.processorType}");
            report.AppendLine($"Resolution: {Screen.width}x{Screen.height}, Unity {Application.unityVersion}, {(Debug.isDebugBuild ? "development" : "release")} build");
            report.AppendLine();
            report.AppendLine("| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |");
            report.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");

            string[] names = QualitySettings.names;
            for (int tier = 0; tier < names.Length; tier++)
            {
                if (names[tier] != "Low" && names[tier] != "Medium" && names[tier] != "High") continue;
                QualitySettings.SetQualityLevel(tier, true);
                yield return new WaitForSeconds(0.5f);
                foreach (View v in Views)
                {
                    Place(cam.transform, v);
                    if (lamp != null) lamp.enabled = v.Lamp;
                    yield return Measure(names[tier], v.Name, cam);
                }

                if (lamp != null) lamp.enabled = false;

                // Evaluate the GPU Resident Drawer: repeat Medium with it switched off.
                if (names[tier] == "Medium" && QualitySettings.renderPipeline is UniversalRenderPipelineAsset urp &&
                    urp.gpuResidentDrawerMode != GPUResidentDrawerMode.Disabled)
                {
                    GPUResidentDrawerMode previous = urp.gpuResidentDrawerMode;
                    urp.gpuResidentDrawerMode = GPUResidentDrawerMode.Disabled;
                    yield return new WaitForSeconds(0.5f);
                    foreach (View v in Views)
                    {
                        Place(cam.transform, v);
                        if (lamp != null) lamp.enabled = v.Lamp;
                        yield return Measure("Medium (GRD off)", v.Name, cam);
                    }

                    if (lamp != null) lamp.enabled = false;

                    urp.gpuResidentDrawerMode = previous;
                    yield return new WaitForSeconds(0.5f);
                }
            }

            // Allocation profiles: short binary profiler logs per tier at the dock view, read back in the Editor by
            // SubGame.EditorTools.ProfileAllocReport, which attributes every GC.Alloc to the script or engine system
            // that made it.
            string dir = Path.GetDirectoryName(Application.dataPath) ?? ".";
            foreach (string profiled in new[] { "Low", "Medium" })
            {
                int level = System.Array.IndexOf(names, profiled);
                if (level < 0 || !Debug.isDebugBuild) continue;
                QualitySettings.SetQualityLevel(level, true);
                Place(cam.transform, Views[1]);
                yield return new WaitForSeconds(1f);
                string raw = Path.Combine(dir, $"perf_alloc_{profiled.ToLowerInvariant()}.raw");
                if (File.Exists(raw)) File.Delete(raw);
                Profiler.logFile = raw;
                Profiler.enableBinaryLog = true;
                Profiler.enabled = true;
                for (int i = 0; i < 240; i++) yield return null;
                Profiler.enabled = false;
                Profiler.enableBinaryLog = false;
                Profiler.logFile = string.Empty;
                Debug.Log("[PerfCapture] allocation profile: " + raw);
            }

            env?.SetViewOverride(null);
            string path = Path.Combine(dir, "perf_results.md");
            File.WriteAllText(path, report.ToString());
            Debug.Log("[PerfCapture] wrote " + path + "\n" + report);
            Application.Quit();
        }

        private static void Place(Transform cam, View v)
        {
            SubmarineVessel sub = SubmarineVessel.Main;
            if (v.SubLocal && sub != null)
            {
                cam.SetPositionAndRotation(sub.transform.TransformPoint(v.Position), Quaternion.LookRotation(sub.transform.TransformDirection(v.Forward)));
            }
            else
            {
                cam.SetPositionAndRotation(v.Position, Quaternion.LookRotation(v.Forward.normalized));
            }
        }

        private IEnumerator Measure(string tier, string view, Camera cam)
        {
            float end = Time.realtimeSinceStartup + warmupSeconds;
            while (Time.realtimeSinceStartup < end) yield return null;

            using var setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            // Unity 6.5 splits draw calls by submission path; the total is their sum.
            using var srpDraws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SRP Batcher Draw Calls Count");
            using var brgDraws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "BRG Draw Calls Count");
            using var brgIndirect = ProfilerRecorder.StartNew(ProfilerCategory.Render, "BRG Indirect Draw Calls Count");
            using var stdDraws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Standard Draw Calls Count");
            using var stdInstanced = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Standard Instanced Draw Calls Count");
            using var stdIndirect = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Standard Indirect Draw Calls Count");
            using var casters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
            using var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            using var gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            var frame = new List<float>(16384);   // pre-sized: growing it while sampling would show up in the GC column
            var cpuMain = new List<double>(16384);
            var cpuRender = new List<double>(16384);
            var gpu = new List<double>(16384);
            long setPassSum = 0, srpSum = 0, brgSum = 0, otherSum = 0, casterSum = 0, triSum = 0, gcSum = 0;
            int samples = 0;
            var timings = new FrameTiming[1];
            end = Time.realtimeSinceStartup + sampleSeconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                frame.Add(Time.unscaledDeltaTime * 1000f);
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                {
                    cpuMain.Add(timings[0].cpuMainThreadFrameTime);
                    cpuRender.Add(timings[0].cpuRenderThreadFrameTime);
                    // Drop invalid GPU readings (0, or garbage right after a pipeline setting changes).
                    if (timings[0].gpuFrameTime > 0 && timings[0].gpuFrameTime < 1000) gpu.Add(timings[0].gpuFrameTime);
                }

                setPassSum += setPass.LastValue;
                srpSum += srpDraws.LastValue;
                brgSum += brgDraws.LastValue + brgIndirect.LastValue;
                otherSum += stdDraws.LastValue + stdInstanced.LastValue + stdIndirect.LastValue;
                casterSum += casters.LastValue;
                triSum += tris.LastValue;
                gcSum += gcAlloc.LastValue;
                samples++;
            }

            frame.Sort();
            float avg = frame.Average();
            float p95 = frame[Mathf.Clamp(Mathf.RoundToInt(frame.Count * 0.95f), 0, frame.Count - 1)];
            string Avg(List<double> l) => l.Count > 0 ? l.Average().ToString("0.00") : "n/a";
            int n = Mathf.Max(1, samples);
            // A counter that is missing or never reported in this player reads "n/a" rather than a misleading 0.
            string Count(bool valid, long sum) => valid && sum > 0 ? (sum / n).ToString("N0") : "n/a";
            long drawTotal = (srpSum + brgSum + otherSum) / n;
            string drawCell = srpDraws.Valid ? $"{drawTotal:N0} ({srpSum / n:N0} / {brgSum / n:N0} / {otherSum / n:N0})" : "n/a";
            report.AppendLine($"| {tier} | {view} | {avg:0.00} / {p95:0.00} | {Avg(cpuMain)} | {Avg(cpuRender)} | {Avg(gpu)} | " +
                              $"{Count(setPass.Valid, setPassSum)} | {drawCell} | {(casters.Valid ? (casterSum / n).ToString("N0") : "n/a")} | " +
                              $"{Count(tris.Valid, triSum)} | {(gcAlloc.Valid ? (gcSum / n).ToString("N0") : "n/a")} |");
        }
    }
}

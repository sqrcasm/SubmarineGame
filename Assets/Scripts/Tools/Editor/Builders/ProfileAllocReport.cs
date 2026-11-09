using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Reads the binary profiler log that PerfCapture writes next to the player (perf_alloc.raw) and reports where the
    /// managed allocations come from. Each GC.Alloc sample is attributed to the chain of profiler markers above it
    /// (for example <c>BehaviourUpdate > GameUI.Update()</c>), so script allocations can be told apart from engine and
    /// package ones.
    /// Batch: -executeMethod SubGame.EditorTools.ProfileAllocReport.RunBatch [-allocProfile path]
    /// </summary>
    public static class ProfileAllocReport
    {
        private const int SkipFrames = 10;   // profiler start-up noise
        private const int PathDepth = 4;

        public static void RunBatch()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-allocProfile");
                string[] paths = i >= 0 && i + 1 < args.Length
                    ? args[i + 1].Split(';')
                    : new[] { "Builds/Win64/perf_alloc_low.raw", "Builds/Win64/perf_alloc_medium.raw" };
                foreach (string path in paths)
                {
                    if (System.IO.File.Exists(path)) BuildUtil.Log(Report(path));
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static string Report(string path)
        {
            if (!ProfilerDriver.LoadProfile(path, false)) throw new Exception("could not load profile " + path);
            int first = ProfilerDriver.firstFrameIndex + SkipFrames, last = ProfilerDriver.lastFrameIndex;
            var bytes = new Dictionary<string, long>();
            var counts = new Dictionary<string, int>();
            var stack = new List<(string name, int remaining)>();
            int frames = 0;
            long total = 0;
            for (int f = first; f <= last; f++)
            {
                bool any = false;
                for (int thread = 0; thread < 256; thread++)
                {
                    // Thread indices can have gaps, so skip invalid ones instead of stopping at the first.
                    using (RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(f, thread))
                    {
                        if (view == null || !view.valid) continue;
                        any = true;
                        int gcMarker = view.GetMarkerId("GC.Alloc");
                        if (gcMarker == FrameDataView.invalidMarkerId) continue;
                        string threadName = thread == 0 ? string.Empty : "[" + view.threadName + "] ";
                        stack.Clear();
                        for (int s = 0; s < view.sampleCount; s++)
                        {
                            while (stack.Count > 0 && stack[stack.Count - 1].remaining == 0) stack.RemoveAt(stack.Count - 1);
                            if (stack.Count > 0)
                            {
                                (string name, int remaining) top = stack[stack.Count - 1];
                                stack[stack.Count - 1] = (top.name, top.remaining - 1);
                            }

                            if (view.GetSampleMarkerId(s) == gcMarker)
                            {
                                long size = view.GetSampleMetadataCount(s) > 0 ? view.GetSampleMetadataAsLong(s, 0) : 0;
                                string key = threadName + string.Join(" > ", stack.Skip(Math.Max(0, stack.Count - PathDepth)).Select(e => e.name));
                                bytes[key] = (bytes.TryGetValue(key, out long b) ? b : 0) + size;
                                counts[key] = (counts.TryGetValue(key, out int c) ? c : 0) + 1;
                                total += size;
                            }

                            stack.Add((view.GetSampleName(s), view.GetSampleChildrenCount(s)));
                        }
                    }
                }

                if (any) frames++;
            }

            frames = Math.Max(1, frames);
            var sb = new StringBuilder();
            sb.AppendLine($"allocation profile {path}: {frames} frames, {total / (double)frames:0} B/frame in {counts.Values.Sum() / (double)frames:0.0} allocations/frame");
            foreach (KeyValuePair<string, long> kv in bytes.OrderByDescending(kv => kv.Value).Take(30))
                sb.AppendLine($"[AGENT]   {kv.Value / (double)frames,8:0.0} B/frame  {counts[kv.Key] / (double)frames,5:0.00} allocs/frame  {kv.Key}");
            return sb.ToString();
        }
    }
}

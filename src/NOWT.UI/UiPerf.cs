using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOWT.UI
{
    /// <summary>
    /// Stutter telemetry (setting "UI Stutter Log"). Times NOWT's HUD work per section each frame and watches the
    /// frame time. A frame well over the usual (twice the median of the last 2 s and 20 ms over it) logs one
    /// "Stutter:" line: the frame, NOWT's own time in it (top sections), garbage collections, the impact camera's
    /// render time and any events (camera built, kill cam opened, first render ...) in the last half second.
    /// For 3 s after the impact camera opens, one "Impact cam window:" line a second sums up the frames.
    /// </summary>
    internal static class UiPerf
    {
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static readonly Dictionary<string, double> cur = new Dictionary<string, double>(), prev = new Dictionary<string, double>();
        private static readonly float[] ring = new float[120];
        private static readonly float[] sorted = new float[120];
        private static int ringCount, ringPos;
        private static readonly List<KeyValuePair<float, string>> events = new List<KeyValuePair<float, string>>();
        private static int lastFrame = -1, gc0, gc1, gc2;
        private static float lastStutterLog;
        private static double camRenderMs, prevCamRenderMs;
        private static long camRenderStart;
        private static bool hooked;

        // window after the impact camera opens
        private static float windowEnd = -1f, windowNext;
        private static int wFrames;
        private static float wMax, wSum;
        private static int wStutters;

        internal static bool On => Plugin.Cfg.HudStutterLog.Value;

        /// <summary>A timestamp for <see cref="Add"/>.</summary>
        internal static long Mark() => Clock.ElapsedTicks;

        /// <summary>Adds the time since <paramref name="start"/> to this frame's section.</summary>
        internal static void Add(string section, long start)
        {
            double ms = (Clock.ElapsedTicks - start) * 1000.0 / Stopwatch.Frequency;
            cur.TryGetValue(section, out double v);
            cur[section] = v + ms;
        }

        /// <summary>Something worth knowing about if a stutter follows (logged now as well).</summary>
        internal static void Note(string what)
        {
            if (!On) return;
            events.Add(new KeyValuePair<float, string>(Time.unscaledTime, $"{what} (frame {Time.frameCount})"));
            Plugin.Log.LogInfo($"UI perf: {what} (frame {Time.frameCount})");
        }

        /// <summary>The impact camera has just opened: sum up the next 3 s.</summary>
        internal static void ImpactOpened(string what)
        {
            Note(what);
            if (!On) return;
            windowEnd = Time.unscaledTime + 3f;
            windowNext = Time.unscaledTime + 1f;
            wFrames = 0; wMax = 0f; wSum = 0f; wStutters = 0;
        }

        /// <summary>Call once a frame, before any section of this frame is timed.</summary>
        internal static void FrameStart()
        {
            if (lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            Hook();
            if (!On) { cur.Clear(); events.Clear(); return; }

            // The time of the frame that has just ended, against NOWT's work in it (cur holds that frame's sections).
            float dt = Time.unscaledDeltaTime * 1000f;
            prev.Clear();
            foreach (var kv in cur) prev[kv.Key] = kv.Value;
            cur.Clear();
            prevCamRenderMs = camRenderMs;
            camRenderMs = 0;

            int g0 = System.GC.CollectionCount(0), g1 = System.GC.CollectionCount(1), g2 = System.GC.CollectionCount(2);
            int d0 = g0 - gc0, d1 = g1 - gc1, d2 = g2 - gc2;
            gc0 = g0; gc1 = g1; gc2 = g2;

            float median = Median();
            bool stutter = ringCount >= 30 && dt > median * 2f && dt > median + 20f;
            if (stutter && Time.unscaledTime - lastStutterLog > 0.1f)
            {
                lastStutterLog = Time.unscaledTime;
                Plugin.Log.LogInfo($"Stutter: frame {Time.frameCount - 1} took {dt:F0} ms (usual {median:F1}). {Detail(d0, d1, d2)}");
            }
            Push(dt);

            if (windowEnd >= 0f)
            {
                wFrames++; wSum += dt; if (dt > wMax) wMax = dt; if (stutter) wStutters++;
                if (Time.unscaledTime >= windowNext || Time.unscaledTime >= windowEnd)
                {
                    Plugin.Log.LogInfo($"Impact cam window: {wFrames} frames, avg {(wFrames > 0 ? wSum / wFrames : 0):F1} ms, worst {wMax:F0} ms, {wStutters} stutter(s), usual {median:F1} ms.");
                    wFrames = 0; wMax = 0f; wSum = 0f; wStutters = 0;
                    windowNext = Time.unscaledTime + 1f;
                    if (Time.unscaledTime >= windowEnd) windowEnd = -1f;
                }
            }

            float now = Time.unscaledTime;
            events.RemoveAll(e => now - e.Key > 2f);
        }

        private static string Detail(int d0, int d1, int d2)
        {
            var sb = new StringBuilder();
            double total = 0;
            foreach (var kv in prev) total += kv.Value;
            sb.Append($"NOWT UI {total:F1} ms");
            var list = new List<KeyValuePair<string, double>>(prev);
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < list.Count && i < 4; i++)
                if (list[i].Value >= 0.1) sb.Append(i == 0 ? " (" : ", ").Append(list[i].Key).Append(' ').Append(list[i].Value.ToString("F1"));
            if (list.Count > 0 && list[0].Value >= 0.1) sb.Append(')');
            sb.Append($"; impact cam render {prevCamRenderMs:F1} ms");
            sb.Append($"; GC gen0 +{d0} gen1 +{d1} gen2 +{d2}");
            sb.Append($"; camera {CameraStateManager.cameraMode}");
            float now = Time.unscaledTime;
            bool any = false;
            foreach (var e in events)
            {
                if (now - e.Key > 0.5f) continue;
                sb.Append(any ? " | " : "; recent: ").Append(e.Value);
                any = true;
            }
            return sb.ToString();
        }

        private static void Push(float dt)
        {
            ring[ringPos] = dt;
            ringPos = (ringPos + 1) % ring.Length;
            if (ringCount < ring.Length) ringCount++;
        }

        private static float Median()
        {
            if (ringCount == 0) return 16f;
            System.Array.Copy(ring, sorted, ringCount);
            System.Array.Sort(sorted, 0, ringCount);
            return sorted[ringCount / 2];
        }

        /// <summary>Times the impact camera's render (CPU side of URP's render of it).</summary>
        private static void Hook()
        {
            if (hooked) return;
            hooked = true;
            RenderPipelineManager.beginCameraRendering += (ctx, c) =>
            {
                if (c != null && c.name == "NOWT.ImpactCam") camRenderStart = Clock.ElapsedTicks;
            };
            RenderPipelineManager.endCameraRendering += (ctx, c) =>
            {
                if (c != null && c.name == "NOWT.ImpactCam" && camRenderStart != 0)
                {
                    camRenderMs += (Clock.ElapsedTicks - camRenderStart) * 1000.0 / Stopwatch.Frequency;
                    camRenderStart = 0;
                }
            };
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using UnityEngine;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Learns how each aircraft type answers its controls (overhaul.md "Learner").
    ///
    /// Model, per axis and per 25 m/s speed bin:  d(rate)/dt = A * u(t - delay) - B * rate
    ///   A = deg/s^2 of angular acceleration per unit of stick, B = damping (1/s).
    ///   Steady rate per unit stick = A / B, response time = 1 / B.
    /// Fitted by exponentially-forgetting least squares on what the mod sent to the game and the rate
    /// that came out, so the game's own fly-by-wire shaping is absorbed. Saved between sessions.
    /// Pitch on fly-by-wire aircraft doesn't need this (Instructor uses the game's formula), but it is
    /// still learned for aircraft without one.
    /// </summary>
    internal static class Learner
    {
        public const int Pitch = 0, Roll = 1, Yaw = 2;
        private const float BinWidth = 25f;
        private const int Bins = 28;      // 0 .. 700 m/s
        private const int Delay = 2;      // physics ticks between input and response (telemetry: 2 for roll)
        private const float Forget = 0.998f; // per sample in a bin: ~500-sample memory

        /// <summary>
        /// Defaults from Multirole1 telemetry (2026-12-05). Roll fitted A 350-1400, B 1.5-5 (rounded to the
        /// middle). Yaw fitted poorly (roll coupling), so its default matches the classic controller's
        /// rudder gain instead, and learned yaw A is kept above 15 so the rudder can't become twitchy.
        /// </summary>
        private static readonly float[] DefA = { 150f, 800f, 40f };
        private static readonly float[] DefB = { 5f, 3f, 2f };
        private static readonly float[] MinA = { 10f, 60f, 15f }, MaxA = { 3000f, 5000f, 300f };
        private const float MaxB = 12f;
        // Fits slower than this, or steadier than MaxSteady (deg/s per unit stick = A / B), are the model
        // failing, not the aircraft: yaw fits mostly came out with negative or tiny B (the weathervane and
        // roll coupling, not damping), and a 0.3 / 1439 deg/s roll fit (VTOLTrainer1, 200 m/s) was taken.
        // Those drove the rate loops several times too hard: the side-to-side wobble.
        private static readonly float[] MinB = { 0.2f, 0.8f, 0.8f }, MaxSteady = { 1000f, 600f, 120f };

        private class Bin
        {
            public double Suu, Suw, Sww, Suy, Swy, N;   // weighted sums for x = (u, -w), y = dw/dt
            public float A, B; public bool Valid;
        }

        private class Model
        {
            public readonly Bin[,] B = new Bin[3, Bins];
            public Model() { for (int a = 0; a < 3; a++) for (int i = 0; i < Bins; i++) B[a, i] = new Bin(); }
        }

        private static readonly Dictionary<string, Model> models = new Dictionary<string, Model>();
        private static bool loaded, dirty;
        private static float lastSave;

        // Per-tick history of the local aircraft.
        private static string histKey;
        private static float lastTick = -1f;
        private static readonly Vector3[] uHist = new Vector3[Delay + 1];
        private static int histCount;
        private static Vector3 prevRate;

        private static string FilePath => Path.Combine(Paths.ConfigPath, "NOWT_learned.txt");

        private static Model Get(string key)
        {
            if (!loaded) Load();
            if (!models.TryGetValue(key, out Model m)) { m = new Model(); models[key] = m; }
            return m;
        }

        /// <summary>
        /// Feed one physics tick. rate = (nose up, roll right, yaw right) deg/s; sent = the stick the mod
        /// gave the game this tick in the same signs (nose up / right / right). Call every tick the mod
        /// steers; ok = false for ticks that must not be learned from (ground, hover, ...).
        /// </summary>
        public static void Observe(string key, Vector3 rate, Vector3 sent, float speed, bool ok)
        {
            if (!Plugin.Cfg.LearnFlight.Value) return;
            float now = Time.fixedTime, dt = Time.fixedDeltaTime;
            bool continuous = key == histKey && Mathf.Abs(now - lastTick - dt) < dt * 0.5f;
            if (!continuous) histCount = 0;
            histKey = key; lastTick = now;

            if (ok && histCount > Delay)
            {
                // Before the shift below, uHist[k] is the input from k ticks before the previous tick, so this
                // regresses the rate change since the previous tick on the input sent Delay ticks before it.
                Vector3 u = uHist[Delay];
                Vector3 dw = (rate - prevRate) / dt;
                int bi = Mathf.Clamp(Mathf.FloorToInt(speed / BinWidth), 0, Bins - 1);
                Model m = Get(key);
                for (int a = 0; a < 3; a++) Add(m.B[a, bi], a, u[a], prevRate[a], dw[a]);
                dirty = true;
            }

            // Shift history: uHist[0] = this tick's input.
            for (int i = Delay; i > 0; i--) uHist[i] = uHist[i - 1];
            uHist[0] = sent;
            histCount = Mathf.Min(histCount + 1, Delay + 1);
            prevRate = rate;
            if (!ok) histCount = 0; // don't learn across a gap of excluded ticks

            if (dirty && Time.unscaledTime - lastSave > 60f) Save();
        }

        private static void Add(Bin b, int axis, float u, float w, float y)
        {
            if (float.IsNaN(y) || Mathf.Abs(y) > 5000f) return;
            b.Suu = b.Suu * Forget + u * u;
            b.Suw = b.Suw * Forget - u * w;
            b.Sww = b.Sww * Forget + w * w;
            b.Suy = b.Suy * Forget + u * y;
            b.Swy = b.Swy * Forget - w * y;
            b.N = b.N * Forget + 1.0;
            Solve(b, axis);
        }

        private static void Solve(Bin b, int axis)
        {
            b.Valid = false;
            if (b.N < 150 || b.Suu / b.N < 0.002) return; // too few samples, or the stick hardly moved
            double det = b.Suu * b.Sww - b.Suw * b.Suw;
            if (det <= 1e-6 * b.Suu * b.Sww) return;      // input and rate not independent enough
            double A = (b.Suy * b.Sww - b.Swy * b.Suw) / det;
            double B = (b.Suu * b.Swy - b.Suw * b.Suy) / det;
            if (A < MinA[axis] || A > MaxA[axis] || B < MinB[axis] || B > MaxB || A / B > MaxSteady[axis]) return;
            b.A = (float)A; b.B = (float)B; b.Valid = true;
        }

        /// <summary>A and B for this aircraft, axis and speed: the nearest learned bins, else the defaults.</summary>
        public static void Lookup(string key, int axis, float speed, out float A, out float B, out bool learned)
        {
            A = DefA[axis]; B = DefB[axis]; learned = false;
            if (!Plugin.Cfg.LearnFlight.Value) return;
            Model m = Get(key);
            float f = Mathf.Clamp(speed / BinWidth - 0.5f, 0f, Bins - 1);
            int i0 = Mathf.FloorToInt(f), i1 = Mathf.Min(i0 + 1, Bins - 1);
            float t = f - i0;
            Bin b0 = Nearest(m, axis, i0, -1), b1 = Nearest(m, axis, i1, +1);
            if (b0 == null && b1 == null) return;
            if (b0 == null) b0 = b1; if (b1 == null) b1 = b0;
            A = Mathf.Lerp(b0.A, b1.A, t); B = Mathf.Lerp(b0.B, b1.B, t); learned = true;
        }

        /// <summary>The bin itself if valid, else the closest valid one within 2 bins (searching outward).</summary>
        private static Bin Nearest(Model m, int axis, int i, int dir)
        {
            for (int k = 0; k <= 2; k++)
            {
                int a = i + dir * k, b = i - dir * k;
                if (a >= 0 && a < Bins && m.B[axis, a].Valid) return m.B[axis, a];
                if (b >= 0 && b < Bins && m.B[axis, b].Valid) return m.B[axis, b];
            }
            return null;
        }

        public static void Reset()
        {
            models.Clear();
            loaded = true;
            dirty = false;
            try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
            Plugin.Log.LogInfo("Learner: learned flight data cleared.");
        }

        public static void Save()
        {
            lastSave = Time.unscaledTime;
            if (!dirty) return;
            dirty = false;
            try
            {
                var inv = CultureInfo.InvariantCulture;
                var sb = new StringBuilder("# NOWT learned flight response: type axis bin Suu Suw Sww Suy Swy N\n");
                foreach (var kv in models)
                    for (int a = 0; a < 3; a++)
                        for (int i = 0; i < Bins; i++)
                        {
                            Bin b = kv.Value.B[a, i];
                            if (b.N < 1) continue;
                            sb.Append(kv.Key.Replace(' ', '_')).Append(' ').Append(a).Append(' ').Append(i);
                            foreach (double v in new[] { b.Suu, b.Suw, b.Sww, b.Suy, b.Swy, b.N }) sb.Append(' ').Append(v.ToString("R", inv));
                            sb.Append('\n');
                        }
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Learner: couldn't save: {e.Message}"); }
        }

        private static void Load()
        {
            loaded = true;
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return;
                var inv = CultureInfo.InvariantCulture;
                int n = 0;
                foreach (string line in File.ReadAllLines(path))
                {
                    if (line.StartsWith("#") || line.Trim().Length == 0) continue;
                    string[] p = line.Split(' ');
                    if (p.Length != 9) continue;
                    int a = int.Parse(p[1], inv), i = int.Parse(p[2], inv);
                    if (a < 0 || a > 2 || i < 0 || i >= Bins) continue;
                    if (!models.TryGetValue(p[0], out Model m)) { m = new Model(); models[p[0]] = m; }
                    Bin b = m.B[a, i];
                    b.Suu = double.Parse(p[3], inv); b.Suw = double.Parse(p[4], inv); b.Sww = double.Parse(p[5], inv);
                    b.Suy = double.Parse(p[6], inv); b.Swy = double.Parse(p[7], inv); b.N = double.Parse(p[8], inv);
                    Solve(b, a);
                    n++;
                }
                Plugin.Log.LogInfo($"Learner: loaded {n} bins for {models.Count} aircraft types.");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Learner: couldn't load ({e.Message}); starting fresh."); models.Clear(); }
        }

        public static string KeyOf(Aircraft ac) => (ac.definition != null ? ac.definition.name : ac.name).Replace(' ', '_');
    }
}

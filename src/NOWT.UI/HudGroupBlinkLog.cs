using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Blink telemetry for the fixed HUD (part of the "UI Stutter Log" setting, run from <see cref="HudBlinkLog"/>).
    /// Dec 26: Eddie sees the fixed HUD flicker, which the marker probe doesn't watch. This one watches:
    /// <list type="bullet">
    /// <item>each group of NOWT's own HUD (the root's children and the docks' children: heading tape, weapons, minimap,
    /// missile radar, ...): how many of its graphics would draw (on, opaque, not faded by a CanvasGroup). A drop to half
    /// or less that comes back within half a second is logged as "HUD group blink:".</item>
    /// <item>the game's own flight HUD canvas: how many of its graphics would draw. A rise of 3 or more that goes away
    /// within half a second while NOWT's HUD is up is logged as "Game HUD showed through:" with a few of their names
    /// (the game HUD briefly getting past <see cref="GameHudHider"/>). A drop is logged as "Game HUD blink:".</item>
    /// </list>
    /// Graphic lists are rescanned every 2 s; per frame it only reads flags of the cached graphics.
    /// </summary>
    internal static class HudGroupBlinkLog
    {
        private const float MaxBlink = 0.5f;
        private const float Rescan = 2f;

        private sealed class Group
        {
            public string Name;
            public Transform Root;
            public readonly List<Graphic> Graphics = new List<Graphic>();
            public int Last = -1, Before, Worst, DipFrame;
            public float DipTime;
            public bool InDip;
            public readonly List<string> Changed = new List<string>(); // game HUD: names that appeared/vanished
        }

        private static readonly List<Group> groups = new List<Group>();
        private static readonly Group game = new Group { Name = "game flight HUD" };
        private static Transform scannedRoot;
        private static float nextScan;

        internal static void Reset()
        {
            foreach (Group g in groups) { g.Last = -1; g.InDip = false; }
            game.Last = -1;
            game.InDip = false;
        }

        /// <summary>One frame; returns the lines to log (empty most frames).</summary>
        internal static void Tick(Canvas gameCanvas, List<string> lines)
        {
            float now = Time.unscaledTime;
            Transform nowt = HudRoot.RootTransform;
            if (now >= nextScan || nowt != scannedRoot)
            {
                nextScan = now + Rescan;
                Scan(nowt, gameCanvas);
            }

            bool nowtUp = HudRoot.Visible && nowt != null && nowt.gameObject.activeInHierarchy;
            if (nowtUp)
                foreach (Group g in groups) Step(g, Count(g), now, lines, false);
            else
                foreach (Group g in groups) { g.Last = -1; g.InDip = false; }

            if (nowtUp && gameCanvas != null && gameCanvas.isActiveAndEnabled) Step(game, Count(game), now, lines, true);
            else { game.Last = -1; game.InDip = false; }
        }

        private static void Scan(Transform nowt, Canvas gameCanvas)
        {
            scannedRoot = nowt;
            var keep = new Dictionary<Transform, Group>();
            foreach (Group g in groups) if (g.Root != null) keep[g.Root] = g;
            groups.Clear();
            if (nowt != null)
                foreach (Transform child in nowt)
                {
                    if (child.name.EndsWith("Dock"))
                        foreach (Transform inner in child) Add(inner, child.name + "/" + inner.name, keep);
                    else Add(child, child.name, keep);
                }
            game.Root = gameCanvas != null ? gameCanvas.transform : null;
            game.Graphics.Clear();
            if (game.Root != null) game.Root.GetComponentsInChildren(true, game.Graphics);
        }

        private static void Add(Transform t, string name, Dictionary<Transform, Group> keep)
        {
            if (!keep.TryGetValue(t, out Group g)) g = new Group { Root = t, Name = name };
            g.Graphics.Clear();
            t.GetComponentsInChildren(true, g.Graphics);
            if (g.Graphics.Count > 0) groups.Add(g);
        }

        private static bool Draws(Graphic gr) =>
            gr != null && gr.isActiveAndEnabled && gr.color.a > 0.01f && gr.canvasRenderer.GetInheritedAlpha() > 0.01f;

        private static int Count(Group g)
        {
            int n = 0;
            foreach (Graphic gr in g.Graphics) if (Draws(gr)) n++;
            return n;
        }

        private static bool Down(int was, int now) => (was >= 2 && now * 2 <= was) || (was >= 1 && now == 0);
        private static bool Up(int was, int now) => now >= was + 3;

        private static void Step(Group g, int n, float now, List<string> lines, bool isGame)
        {
            if (g.Last < 0) { g.Last = n; return; }
            bool off = Down(g.Last, n) || (isGame && Up(g.Last, n));
            if (!g.InDip && off)
            {
                g.InDip = true;
                g.Before = g.Last;
                g.Worst = n;
                g.DipFrame = Time.frameCount;
                g.DipTime = now;
                if (isGame) Names(g);
            }
            else if (g.InDip)
            {
                if (Mathf.Abs(n - g.Before) > Mathf.Abs(g.Worst - g.Before)) g.Worst = n;
                bool back = !Down(g.Before, n) && !(isGame && Up(g.Before, n));
                if (back)
                {
                    float secs = now - g.DipTime;
                    if (secs <= MaxBlink) lines.Add(Line(g, isGame, Time.frameCount - g.DipFrame, secs));
                    g.InDip = false;
                }
                else if (now - g.DipTime > MaxBlink) g.InDip = false; // a real change
            }
            g.Last = n;
            if (!g.InDip) Remember(g, isGame);
        }

        // Game HUD: which graphics drew last frame, to name the ones that changed when a blink starts.
        private static readonly HashSet<Graphic> drewLast = new HashSet<Graphic>();

        private static void Remember(Group g, bool isGame)
        {
            if (!isGame) return;
            drewLast.Clear();
            foreach (Graphic gr in g.Graphics) if (Draws(gr)) drewLast.Add(gr);
        }

        private static void Names(Group g)
        {
            g.Changed.Clear();
            foreach (Graphic gr in g.Graphics)
            {
                if (gr == null || Draws(gr) == drewLast.Contains(gr)) continue;
                if (g.Changed.Count < 6) g.Changed.Add(Path(gr.transform));
            }
        }

        private static string Path(Transform t)
        {
            string p = t.name;
            for (int i = 0; i < 2 && t.parent != null; i++) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        private static string Line(Group g, bool isGame, int frames, float secs)
        {
            var sb = new StringBuilder();
            if (isGame && g.Worst > g.Before) sb.Append("Game HUD showed through: ");
            else if (isGame) sb.Append("Game HUD blink: ");
            else sb.Append($"HUD group blink: {g.Name}, ");
            sb.Append($"{g.Before}->{g.Worst} graphics drawing, {frames} frame(s), {secs * 1000f:F0} ms from frame {g.DipFrame}; camera {CameraStateManager.cameraMode}.");
            if (isGame && g.Changed.Count > 0) sb.Append(" Changed: ").Append(string.Join(", ", g.Changed)).Append('.');
            return sb.ToString();
        }
    }
}

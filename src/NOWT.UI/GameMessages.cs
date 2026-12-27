using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Game messages in style B (board "Flight HUD · B Collimated"): replaces the game's grey top-left message box
    /// (airbase captures, nuclear launch warnings, donations, mission messages) for the whole mission (drawn on the
    /// Feeds layer). Chat stays in the game's box. Centred 15px capitals near the top of the screen (top 235, under
    /// the kill camera): newest on top, older ones under it, fainter. Long lines wrap. Alerts (the nuclear launch,
    /// lines the game colours whole) show inverse (green block, dark text). What is said on the radio shows at the side
    /// instead (see <see cref="RadioCaptions"/>).
    /// </summary>
    internal class GameMessages
    {
        private class Entry
        {
            public string text;
            public bool warn; // the line is an alert
            public float start, life;
        }

        private class Row
        {
            public RectTransform rt;
            public CanvasGroup group;
            public HudB.Tag tag;
        }

        private const int Max = 3;
        internal const float Y = 235f;
        private const float W = 900f, Size = 15f, LineH = 24f, Gap = 2f, Fade = 0.5f;
        private static readonly float[] StackFade = { 1f, 0.75f, 0.55f };
        private static readonly Regex AnyTag = new Regex("<[^>]*>");
        private static readonly Regex Captured = new Regex(@"^(.+?) has been captured by (.+)$");

        private static readonly List<Entry> entries = new List<Entry>(); // oldest first

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();
        private List<Entry> current; // what the rows hold

        public GameMessages(Transform parent)
        {
            root = HudB.ScreenBox(parent, "GameMessages", (1920f - W) / 2f, Y, W, 200f);
        }

        internal static bool Replacing => Plugin.Cfg.HudGameMessages.Value && Feeds.Active; // for the whole mission (see Feeds)

        /// <summary>Board y of the bottom of the lines showing now (0 with none), for parts placed under the stack.</summary>
        internal static float Bottom { get; private set; }

        // ---------- input ----------

        /// <summary>A game message, split into lines; with lineDelay each line arrives that much after the last (as the game does).</summary>
        internal static void Add(string message, float lineDelay)
        {
            if (string.IsNullOrEmpty(message)) return;
            float now = Time.time;
            float life = 8f + message.Length * 0.1f; // the game's own timing
            string[] lines = message.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string text = Format(lines[i], out bool warn);
                if (text == null) continue;
                float start = now + (lineDelay > 0f ? lineDelay * (i + 1) : 0f);
                entries.RemoveAll(e => e.text == text); // the same line again: refresh it
                entries.Add(new Entry { text = text, warn = warn, start = start, life = life });
            }
            while (entries.Count > 8) entries.RemoveAt(0);
        }

        /// <summary>A short note about what you just did, such as a weapon released: one line, for as long as asked.</summary>
        internal static void AddNote(string text, float seconds)
        {
            text = Format(text, out _);
            if (text == null) return;
            entries.RemoveAll(e => e.text == text);
            entries.Add(new Entry { text = text, start = Time.time, life = seconds });
        }

        /// <summary>One line to plain capitals; null if empty.</summary>
        internal static string Format(string line, out bool warn) => Plain(line, out warn)?.ToUpperInvariant();

        /// <summary>One line without its tags, in its own letters; null if empty.</summary>
        internal static string Plain(string line, out bool warn)
        {
            string raw = line.Trim();
            string plain = AnyTag.Replace(raw, "").Trim();
            warn = false;
            if (plain.Length == 0) return null;

            // Coloured whole by the game (chat command errors, warnings) or a nuclear launch: an alert.
            warn = (raw.StartsWith("<color") && raw.EndsWith("</color>") && Regex.Matches(raw, "<color").Count == 1)
                || plain.StartsWith("Nuclear weapon launched");

            Match cap = Captured.Match(plain);
            if (cap.Success) plain = cap.Groups[1].Value + " captured by " + cap.Groups[2].Value;
            return plain;
        }

        // ---------- drawing ----------

        private Row MakeRow(int i)
        {
            var r = new Row();
            Vector2 tc = new Vector2(0.5f, 1);
            r.rt = Ui.Place(Ui.Rect("Row" + i, root), tc, tc, Vector2.zero, new Vector2(W, LineH));
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.group.blocksRaycasts = false;
            r.tag = new HudB.Tag(r.rt, "Line", Size, TextAlignmentOptions.Top);
            HudB.At(r.tag.Rect, 0f, 0f, W, LineH);
            r.tag.Text.richText = false; // game text (player and unit names) shown as typed
            r.tag.Text.enableWordWrapping = true;
            Ui.Fill(r.tag.Text.rectTransform, 6, 2, 6, 0);
            return r;
        }

        /// <summary>Off the screen, keeping the lines that are still fresh for later.</summary>
        public void Hide()
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
            Bottom = 0f;
        }

        public void Update()
        {
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            float now = Time.time;
            entries.RemoveAll(e => now - e.start > e.life);

            // Shown: the messages that started, newest first.
            var shown = new List<Entry>();
            for (int i = entries.Count - 1; i >= 0 && shown.Count < Max; i--)
                if (entries[i].start <= now) shown.Add(entries[i]);

            // The whole list: lines last longer the longer they are, so one in the middle can go first.
            if (current == null || !shown.SequenceEqual(current)) Rebuild(shown);

            for (int i = 0; i < shown.Count; i++)
            {
                Entry e = shown[i];
                float fade = Mathf.Clamp01((e.life - (now - e.start)) / Fade);
                rows[i].group.alpha = fade * StackFade[i];
            }
        }

        private void Rebuild(List<Entry> shown)
        {
            current = shown;
            float y = 0f;
            for (int i = 0; i < shown.Count; i++)
            {
                if (i >= rows.Count) rows.Add(MakeRow(i));
                Row r = rows[i];
                Entry e = shown[i];
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                r.tag.SetInverse(e.warn);
                r.tag.Text.text = e.text;
                // One line: the block hugs the text; wrapped: full width.
                float w = Mathf.Min(W, r.tag.Text.GetPreferredValues(e.text).x + 12f);
                float h = Mathf.Max(LineH, r.tag.Text.GetPreferredValues(e.text, W - 12f, 0f).y + 4f);
                HudB.At(r.tag.Rect, (W - w) / 2f, 0f, w, h);
                r.rt.sizeDelta = new Vector2(W, h);
                r.rt.anchoredPosition = new Vector2(0f, -y);
                y += h + Gap;
            }
            for (int i = shown.Count; i < rows.Count; i++)
                if (rows[i].rt.gameObject.activeSelf) rows[i].rt.gameObject.SetActive(false);
            Bottom = shown.Count > 0 ? Y + y : 0f;
        }
    }

    /// <summary>
    /// The game's message box lines go to the new stack while it shows. Chat (player messages, server
    /// messages, chat command replies and errors) stays in the game's box, where the chat input is.
    /// </summary>
    [HarmonyPatch]
    internal static class GameMessageRedirect
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameplayUI), nameof(GameplayUI.GameMessage), new[] { typeof(string) })]
        private static bool Now(string message) => !Take(message, 0f);

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameplayUI), nameof(GameplayUI.GameMessage), new[] { typeof(string), typeof(float) })]
        private static bool Delayed(string message, float delay) => !Take(message, delay);

        private static bool Take(string message, float delay)
        {
            if (!GameMessages.Replacing || FromChat()) return false;
            GameMessages.Add(message, delay);
            return true;
        }

        /// <summary>Called from the game's chat code? (Messages are rare, so walking the stack is cheap enough.)</summary>
        private static bool FromChat()
        {
            try
            {
                StackFrame[] frames = new StackTrace(2, false).GetFrames();
                if (frames == null) return false;
                foreach (StackFrame f in frames)
                {
                    System.Type t = f.GetMethod()?.DeclaringType;
                    if (t == null) continue;
                    if (t.Namespace == "NuclearOption.Chat" || t == typeof(ChatBox)) return true;
                }
            }
            catch { /* unknown caller: treat as a game message */ }
            return false;
        }
    }
}

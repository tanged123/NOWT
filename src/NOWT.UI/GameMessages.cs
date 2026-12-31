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
    /// Game messages: replaces the game's grey top-left message box
    /// (airbase captures, nuclear launch warnings, donations, mission messages) for the whole mission (drawn on the
    /// Feeds layer). Chat stays in the game's box. Centred white words near the top of the screen (top 235, under
    /// the kill camera): newest on top, older ones under it, fainter. Long lines wrap. Alerts (the nuclear launch,
    /// warnings, lines the game colours whole) show in the alert colour. A countdown can stand over them (<see cref="Stand"/>). What is said on the radio shows at the side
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
            public TextMeshProUGUI text;
        }

        private const int Max = 3;
        internal const float Y = 235f;
        private const float W = 900f, Size = BarLook.Text, LineH = 26f, Gap = 2f, Fade = 0.5f;
        private static readonly float[] StackFade = { 1f, 0.75f, 0.55f };
        private static readonly Regex AnyTag = new Regex("<[^>]*>");
        private static readonly Regex Captured = new Regex(@"^(.+?) has been captured by (.+)$");

        private static readonly List<Entry> entries = new List<Entry>(); // oldest first

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();
        private List<Entry> current; // what the rows hold
        private TextMeshProUGUI standing; // over the messages; null until one is needed
        private float standingH; // what it takes, 0 without one

        private static string stands = "";
        private static float standsUntil;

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
                string text = Plain(lines[i], out bool warn);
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
            text = Plain(text ?? "", out _);
            if (text == null) return;
            entries.RemoveAll(e => e.text == text);
            entries.Add(new Entry { text = text, start = Time.time, life = seconds });
        }

        /// <summary>What stands over the messages from now on, one or more lines; it goes unless it is renewed within this many seconds.</summary>
        internal static void Stand(string text, float seconds)
        {
            stands = (text ?? "").Replace("\r", "").Trim();
            standsUntil = Time.unscaledTime + seconds;
        }

        /// <summary>One line without its tags, in its own letters; null if empty.</summary>
        internal static string Plain(string line, out bool warn)
        {
            string raw = line.Trim();
            string plain = AnyTag.Replace(raw, "").Trim();
            warn = false;
            if (plain.Length == 0) return null;

            // Coloured whole by the game (chat command errors, warnings), a nuclear launch or a line that calls itself a warning: an alert.
            warn = (raw.StartsWith("<color") && raw.EndsWith("</color>") && Regex.Matches(raw, "<color").Count == 1)
                || plain.StartsWith("Nuclear weapon launched") || plain.StartsWith("Warning: ");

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
            r.text = HudB.Words(r.rt, "Line", Size, TextAlignmentOptions.Top);
            r.text.richText = false; // game text (player and unit names) shown as typed
            r.text.enableWordWrapping = true;
            Ui.Fill(r.text.rectTransform);
            return r;
        }

        /// <summary>Off the screen, keeping the lines that are still fresh for later.</summary>
        public void Hide()
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
            Bottom = 0f;
            current = null; // laid out again when they are back, which also sets Bottom
        }

        public void Update()
        {
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            float now = Time.time;
            entries.RemoveAll(e => now - e.start > e.life);

            if (ShowStanding()) current = null; // the messages move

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

        /// <summary>Writes the standing line. True when it takes more or less room than before.</summary>
        private bool ShowStanding()
        {
            string text = Time.unscaledTime < standsUntil ? stands : "";
            if (standing == null)
            {
                if (text.Length == 0) return false;
                standing = HudB.Words(root, "Standing", Size, TextAlignmentOptions.Top);
                standing.richText = false;
                standing.enableWordWrapping = true;
            }
            if (standing.text == text) return false;
            standing.text = text;
            float h = text.Length > 0 ? Mathf.Max(LineH, standing.GetPreferredValues(text, W, 0f).y) + Gap : 0f;
            HudB.At(standing.rectTransform, 0f, 0f, W, h);
            if (h == standingH) return false;
            standingH = h;
            return true;
        }

        private void Rebuild(List<Entry> shown)
        {
            current = shown;
            float y = standingH;
            for (int i = 0; i < shown.Count; i++)
            {
                if (i >= rows.Count) rows.Add(MakeRow(i));
                Row r = rows[i];
                Entry e = shown[i];
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                r.text.color = e.warn ? HudB.AlertWords : SortieKit.White;
                r.text.text = e.text;
                float h = Mathf.Max(LineH, r.text.GetPreferredValues(e.text, W, 0f).y);
                r.rt.sizeDelta = new Vector2(W, h);
                r.rt.anchoredPosition = new Vector2(0f, -y);
                y += h + Gap;
            }
            for (int i = shown.Count; i < rows.Count; i++)
                if (rows[i].rt.gameObject.activeSelf) rows[i].rt.gameObject.SetActive(false);
            Bottom = y > 0f ? Y + y : 0f;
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

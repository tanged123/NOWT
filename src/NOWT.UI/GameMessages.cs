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
    /// lines the game colours whole) show inverse (green block, dark text). NO Aces High's radio lines join the stack
    /// with the speaker's callsign in front, inverse for an enemy ace (see <see cref="AcesRadio"/>). Overwatch's live
    /// captions sit on top of the stack for as long as Overwatch shows them (see <see cref="OverwatchCaptions"/>).
    /// </summary>
    internal class GameMessages
    {
        private class Entry
        {
            public string speaker; // a radio line's callsign; null for a game message
            public string text;
            public bool warn;      // the line is an alert; on a radio line, the speaker is an enemy
            public float start, life;
            public float alpha = 1f; // a live radio caption's own fade
        }

        private class Row
        {
            public RectTransform rt;
            public CanvasGroup group;
            public HudB.Tag who, tag;
        }

        private const int Max = 3;
        private const float Y = 235f, W = 900f, Size = 15f, LineH = 24f, Gap = 2f, WhoGap = 6f, Fade = 0.5f;
        private static readonly float[] StackFade = { 1f, 0.75f, 0.55f };
        private static readonly Regex AnyTag = new Regex("<[^>]*>");
        private static readonly Regex Captured = new Regex(@"^(.+?) has been captured by (.+)$");

        private static readonly List<Entry> entries = new List<Entry>(); // oldest first

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();
        private List<Entry> current; // what the rows hold
        private readonly List<Entry> live = new List<Entry>(); // Overwatch's captions this frame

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
                entries.RemoveAll(e => e.speaker == null && e.text == text); // the same line again: refresh it
                entries.Add(new Entry { text = text, warn = warn, start = start, life = life });
            }
            while (entries.Count > 8) entries.RemoveAt(0);
        }

        /// <summary>A radio line: who is talking, then what they say. An enemy's callsign shows inverse.</summary>
        internal static void AddRadio(string speaker, string line, bool enemy)
        {
            string text = Format((line ?? "").Replace('\n', ' '), out _);
            if (text == null) return;
            string who = (speaker ?? "").Trim().ToUpperInvariant();
            entries.RemoveAll(e => e.speaker == who && e.text == text);
            entries.Add(new Entry { speaker = who, text = text, warn = enemy, start = Time.time, life = 8f + (who.Length + text.Length) * 0.1f });
            while (entries.Count > 8) entries.RemoveAt(0);
        }

        /// <summary>One line to plain capitals; null if empty.</summary>
        private static string Format(string line, out bool warn)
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
            return plain.ToUpperInvariant();
        }

        // ---------- drawing ----------

        private Row MakeRow(int i)
        {
            var r = new Row();
            Vector2 tc = new Vector2(0.5f, 1);
            r.rt = Ui.Place(Ui.Rect("Row" + i, root), tc, tc, Vector2.zero, new Vector2(W, LineH));
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.group.blocksRaycasts = false;
            r.who = MakeTag(r.rt, "Speaker");
            r.who.Text.enableWordWrapping = false;
            r.tag = MakeTag(r.rt, "Line");
            r.tag.Text.enableWordWrapping = true;
            return r;
        }

        private static HudB.Tag MakeTag(RectTransform parent, string name)
        {
            var t = new HudB.Tag(parent, name, Size, TextAlignmentOptions.Top);
            HudB.At(t.Rect, 0f, 0f, W, LineH);
            t.Text.richText = false; // game text (player and unit names) shown as typed
            Ui.Fill(t.Text.rectTransform, 6, 2, 6, 0);
            return t;
        }

        public void Update()
        {
            float now = Time.time;
            entries.RemoveAll(e => now - e.start > e.life);

            // Shown: what the radio is saying, then the messages that started, newest first; at most Max of those.
            UpdateLive();
            var shown = new List<Entry>(live);
            int most = live.Count + (live.Count > 0 ? RadioText.MessagesUnder(live.Count, Max) : Max);
            for (int i = entries.Count - 1; i >= 0 && shown.Count < most; i--)
                if (entries[i].start <= now) shown.Add(entries[i]);

            // The whole list: lines last longer the longer they are, so one in the middle can go first.
            if (current == null || !shown.SequenceEqual(current)) Rebuild(shown);

            for (int i = 0; i < shown.Count; i++)
            {
                Entry e = shown[i];
                if (i < live.Count) { rows[i].group.alpha = e.alpha; continue; }
                float fade = Mathf.Clamp01((e.life - (now - e.start)) / Fade);
                rows[i].group.alpha = fade * StackFade[Mathf.Min(i - live.Count, StackFade.Length - 1)];
            }
        }

        /// <summary>
        /// Overwatch's captions as entries. A caption that reads the same as last frame keeps its entry, so the rows are
        /// laid out again only when a line changes.
        /// </summary>
        private void UpdateLive()
        {
            List<OverwatchCaptions.Line> lines = OverwatchCaptions.Current;
            while (live.Count > lines.Count) live.RemoveAt(live.Count - 1);
            for (int i = 0; i < lines.Count; i++)
            {
                OverwatchCaptions.Line l = lines[i];
                string text = (l.Text ?? "").ToUpperInvariant();
                if (i == live.Count) live.Add(null);
                if (live[i] == null || live[i].text != text || live[i].speaker != l.Speaker || live[i].warn != l.Inverse)
                    live[i] = new Entry { speaker = l.Speaker, text = text, warn = l.Inverse };
                live[i].alpha = l.Alpha;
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
                bool radio = !string.IsNullOrEmpty(e.speaker);
                float left = 0f; // what the speaker takes in front of the line
                if (r.who.Rect.gameObject.activeSelf != radio) r.who.Rect.gameObject.SetActive(radio);
                if (radio)
                {
                    r.who.SetInverse(e.warn);
                    r.who.Text.text = e.warn ? e.speaker : e.speaker + ":";
                    left = r.who.Text.GetPreferredValues(r.who.Text.text).x + 12f;
                    r.who.Rect.sizeDelta = new Vector2(left, LineH);
                    if (e.warn) left += WhoGap;
                }
                r.tag.SetInverse(e.warn && !radio);
                r.tag.Text.alignment = radio ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Top;
                r.tag.Text.text = e.text;
                // One line: the block hugs the text; wrapped: full width. Speaker and line are centred as one piece.
                float w = Mathf.Min(W - left, r.tag.Text.GetPreferredValues(e.text).x + 12f);
                float h = Mathf.Max(LineH, r.tag.Text.GetPreferredValues(e.text, W - left - 12f, 0f).y + 4f);
                float x = (W - left - w) / 2f;
                r.who.Rect.anchoredPosition = new Vector2(x, 0f);
                HudB.At(r.tag.Rect, x + left, 0f, w, h);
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

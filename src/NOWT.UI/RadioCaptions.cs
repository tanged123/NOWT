using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Everything said on the radio as captions in the top left corner, under Overwatch's radio panel: Overwatch's
    /// calls for as long as it shows them (see <see cref="OverwatchCaptions"/>), then the lines of NO
    /// Aces High's pilots (see <see cref="AcesRadio"/>), the missions' stories (see
    /// <see cref="StoryVoice"/>) and WSO Yappinator's back-seater (see <see cref="WsoVoice"/>), newest first. Each is a small callsign with the words under it. Over the flight HUD they are green with a dark
    /// shadow, an enemy's callsign inverse; while you watch or command, each stands on a dark panel, in white with the
    /// callsign in its side's colour. In the RTS command view the last ones stay below for a while. They show and hide with NOWT's game messages (on the Feeds layer, for the whole mission).
    /// </summary>
    internal class RadioCaptions
    {
        private class Entry
        {
            public string speaker, text;
            public bool enemy;
            public float start, life;
            public float alpha = 1f; // Overwatch's own fade
        }

        private class Row
        {
            public RectTransform rt;
            public CanvasGroup group;
            public TextMeshProUGUI who, text;
            public HudB.Tag enemy; // over the flight HUD: an enemy's callsign, in place of who
            public Image back, bar; // on a panel: its fill, and the side's colour down its edge
        }

        internal const float W = LeftColumn.W, Size = 14f;
        private const float WhoSize = 12f, WhoH = 18f, LineH = 20f, Gap = 6f, Fade = 0.5f;
        private const float PadX = 12f, PadY = 5f, BarW = 3f, PanelAlpha = 0.85f; // the panel
        private const float PastLife = 20f;

        /// <summary>The widest a line of words gets, the same in both looks.</summary>
        internal const float WordsW = W - 2f * PadX;

        private static readonly List<Entry> entries = new List<Entry>(); // oldest first

        private readonly RectTransform root;
        private readonly List<Row> flight = new List<Row>(), panels = new List<Row>();
        private List<Row> rows; // the ones in use
        private bool onPanel;
        private readonly List<Entry> live = new List<Entry>(); // Overwatch's captions this frame
        private readonly List<Entry> past = new List<Entry>(); // what was said last, newest first; only kept in the command view
        private int history; // rows with the past ones, 0 for none
        private List<Entry> current; // what the rows hold

        public RadioCaptions(Transform parent)
        {
            root = HudB.ScreenBox(parent, "RadioCaptions", LeftColumn.X, LeftColumn.Top, W, 180f);
            rows = flight;
        }

        /// <summary>Height of the captions showing now, 0 with none.</summary>
        internal float Height { get; private set; }

        /// <summary>A line on the radio: who is talking, then what they say, for as long as it takes to read or hear.</summary>
        internal static void Add(string speaker, string line, bool enemy, float seconds = 0f)
        {
            string text = GameMessages.Plain((line ?? "").Replace('\n', ' '), out _);
            if (text == null) return;
            string who = (speaker ?? "").Trim().ToUpperInvariant();
            entries.RemoveAll(e => e.speaker == who && e.text == text); // the same line again: refresh it
            entries.Add(new Entry { speaker = who, text = text, enemy = enemy, start = Time.time, life = Mathf.Max(seconds, RadioText.ReadingTime(text)) });
            while (entries.Count > RadioText.CaptionRows) entries.RemoveAt(0);
        }

        private Row MakeRow(int i, bool panel)
        {
            var r = new Row { rt = HudB.Box(root, (panel ? "Panel" : "Row") + i, 0f, 0f, W, WhoH + LineH) };
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.group.blocksRaycasts = false;
            if (panel)
            {
                r.back = HudB.Fill(r.rt, "Back", 0f, 0f, W, WhoH + LineH, MenuKit.A(SortieKit.BoxBg, PanelAlpha));
                r.bar = HudB.Fill(r.rt, "Side", 0f, 0f, BarW, WhoH + LineH);
                r.who = SortieKit.Label(r.rt, "Speaker", SortieKit.Face.TextMedium, WhoSize + 1f, SortieKit.White, PadX, PadY, WordsW, WhoH);
                r.text = SortieKit.Label(r.rt, "Words", SortieKit.Face.Text, Size + 1f, SortieKit.White, PadX, PadY + WhoH, WordsW, LineH,
                    a: TextAlignmentOptions.TopLeft);
            }
            else
            {
                r.enemy = new HudB.Tag(r.rt, "Enemy", WhoSize, TextAlignmentOptions.MidlineLeft);
                r.enemy.SetInverse(true);
                r.enemy.Text.enableWordWrapping = false;
                r.enemy.Text.richText = false;
                r.who = HudB.LabelAt(r.rt, "Speaker", WhoSize, 0f, 0f, W, TextAlignmentOptions.MidlineLeft);
                r.who.enableWordWrapping = false;
                r.text = HudB.LabelAt(r.rt, "Words", Size, 0f, WhoH + 1f, WordsW, TextAlignmentOptions.TopLeft);
            }
            r.who.richText = r.text.richText = false; // names from the mission and other players
            r.text.enableWordWrapping = true;
            if (!panel)
            {
                HudB.Shadowed(r.who);
                HudB.Shadowed(r.text);
            }
            return r;
        }

        /// <summary>
        /// top: board y to start at. history: rows to fill up with what was said before; 0 for none. panel: dark panels
        /// instead of the flight HUD's look.
        /// </summary>
        public void Update(float top, bool panel, int history = 0)
        {
            if (panel != onPanel)
            {
                Clear(rows, 0);
                onPanel = panel;
                rows = panel ? panels : flight;
                current = null;
            }
            this.history = history;
            root.anchoredPosition = new Vector2(root.anchoredPosition.x, -top);
            float now = Time.time;
            if (history == 0) past.Clear();
            foreach (Entry e in entries) if (now - e.start > e.life) Keep(e);
            entries.RemoveAll(e => now - e.start > e.life);

            UpdateLive();
            past.RemoveAll(e => now - e.start > e.life);
            var shown = new List<Entry>(live);
            for (int i = entries.Count - 1; i >= 0 && shown.Count < RadioText.CaptionRows; i--) shown.Add(entries[i]);
            for (int i = 0; i < past.Count && shown.Count < history; i++) shown.Add(past[i]);
            if (current == null || !shown.SequenceEqual(current)) Rebuild(shown);

            for (int i = 0; i < shown.Count; i++)
            {
                // With a history a line that is over moves down there, so only the end of that fades.
                Entry e = shown[i];
                bool stays = history > 0 && !past.Contains(e);
                rows[i].group.alpha = stays ? 1f : i < live.Count ? e.alpha : Mathf.Clamp01((e.life - (now - e.start)) / Fade);
            }
        }

        /// <summary>
        /// Overwatch's captions as entries. A caption that reads the same as last frame keeps its entry, so the rows are
        /// laid out again only when a line changes.
        /// </summary>
        private void UpdateLive()
        {
            List<OverwatchCaptions.Line> lines = OverwatchCaptions.Current;
            int count = Mathf.Min(lines.Count, RadioText.CaptionRows);
            while (live.Count > count)
            {
                Keep(live[live.Count - 1]);
                live.RemoveAt(live.Count - 1);
            }
            for (int i = 0; i < count; i++)
            {
                OverwatchCaptions.Line l = lines[i];
                string text = l.Text ?? "";
                if (i == live.Count) live.Add(null);
                if (live[i] == null || live[i].text != text || live[i].speaker != l.Speaker)
                {
                    if (live[i] == null || !RadioText.CutShort(live[i].text, text)) Keep(live[i]); // cut off, it is still one call
                    live[i] = new Entry { speaker = l.Speaker, text = text };
                }
                live[i].alpha = l.Alpha;
            }
        }

        /// <summary>A caption that is over goes to the top of the past ones, once.</summary>
        private void Keep(Entry over)
        {
            if (history == 0 || over == null) return;
            past.RemoveAll(e => e.speaker == over.speaker && e.text == over.text);
            past.Insert(0, new Entry { speaker = over.speaker, text = over.text, enemy = over.enemy, start = Time.time, life = PastLife });
            if (past.Count > RadioText.HistoryRows) past.RemoveAt(past.Count - 1);
        }

        private void Rebuild(List<Entry> shown)
        {
            current = shown;
            float y = 0f;
            for (int i = 0; i < shown.Count; i++)
            {
                if (i >= rows.Count) rows.Add(MakeRow(i, onPanel));
                Row r = rows[i];
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                float h = onPanel ? LayPanel(r, shown[i]) : LayFlight(r, shown[i]);
                HudB.At(r.rt, 0f, y, W, h);
                y += h + Gap;
            }
            Clear(rows, shown.Count);
            Height = y;
        }

        /// <summary>Green words on the view, an enemy's callsign inverse. Returns the height.</summary>
        private static float LayFlight(Row r, Entry e)
        {
            TextMeshProUGUI who = e.enemy ? r.enemy.Text : r.who;
            r.enemy.Rect.gameObject.SetActive(e.enemy);
            r.who.text = e.enemy ? "" : e.speaker ?? "";
            who.text = e.speaker ?? "";
            if (e.enemy) HudB.At(r.enemy.Rect, 0f, 0f, r.enemy.Fit(), WhoH);
            r.text.text = e.text;
            float h = Mathf.Max(LineH, r.text.GetPreferredValues(e.text, WordsW, 0f).y);
            HudB.At(r.text.rectTransform, 0f, WhoH + 1f, WordsW, h);
            return WhoH + 1f + h;
        }

        /// <summary>White words on a dark panel, the callsign and the bar in the side's colour. Returns the height.</summary>
        private static float LayPanel(Row r, Entry e)
        {
            r.bar.color = r.who.color = e.enemy ? Ui.HudHostile : HudB.Ink;
            r.who.text = e.speaker ?? "";
            r.text.text = e.text;
            float words = Mathf.Max(LineH, r.text.GetPreferredValues(e.text, WordsW, 0f).y);
            HudB.At(r.text.rectTransform, PadX, PadY + WhoH, WordsW, words);
            float h = PadY + WhoH + words + PadY;
            HudB.At(r.back.rectTransform, 0f, 0f, W, h);
            HudB.At(r.bar.rectTransform, 0f, 0f, BarW, h);
            return h;
        }

        private static void Clear(List<Row> rows, int from)
        {
            for (int i = from; i < rows.Count; i++)
                if (rows[i].rt.gameObject.activeSelf) rows[i].rt.gameObject.SetActive(false);
        }
    }
}

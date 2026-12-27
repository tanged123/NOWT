using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Everything said on the radio as captions in the top left corner, under Overwatch's radio panel: Overwatch's
    /// calls for as long as it shows them (see <see cref="OverwatchCaptions"/>), then the lines of NO
    /// Aces High's pilots (see <see cref="AcesRadio"/>), the missions' stories (see
    /// <see cref="StoryVoice"/>) and WSO Yappinator's back-seater (see <see cref="WsoVoice"/>), newest first. Each is a small callsign with the words under it; an enemy's callsign shows inverse. They show and
    /// hide with NOWT's game messages (on the Feeds layer, for the whole mission).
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
            public HudB.Tag who;
            public TextMeshProUGUI text;
        }

        internal const float W = LeftColumn.W, Size = 14f;
        private const float WhoSize = 12f, WhoH = 18f, LineH = 20f, Gap = 6f, Fade = 0.5f;

        private static readonly List<Entry> entries = new List<Entry>(); // oldest first

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();
        private readonly List<Entry> live = new List<Entry>(); // Overwatch's captions this frame
        private List<Entry> current; // what the rows hold

        public RadioCaptions(Transform parent)
        {
            root = HudB.ScreenBox(parent, "RadioCaptions", LeftColumn.X, LeftColumn.Top, W, 180f);
        }

        /// <summary>Height of the captions showing now, 0 with none.</summary>
        internal float Height { get; private set; }

        /// <summary>A line on the radio: who is talking, then what they say, for as long as it takes to read or hear.</summary>
        internal static void Add(string speaker, string line, bool enemy, float seconds = 0f)
        {
            string text = GameMessages.Format((line ?? "").Replace('\n', ' '), out _);
            if (text == null) return;
            string who = (speaker ?? "").Trim().ToUpperInvariant();
            entries.RemoveAll(e => e.speaker == who && e.text == text); // the same line again: refresh it
            entries.Add(new Entry { speaker = who, text = text, enemy = enemy, start = Time.time, life = Mathf.Max(seconds, RadioText.ReadingTime(text)) });
            while (entries.Count > RadioText.CaptionRows) entries.RemoveAt(0);
        }

        private Row MakeRow(int i)
        {
            var r = new Row { rt = HudB.Box(root, "Row" + i, 0f, 0f, W, WhoH + LineH) };
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.group.blocksRaycasts = false;
            r.who = new HudB.Tag(r.rt, "Speaker", WhoSize, TextAlignmentOptions.MidlineLeft);
            HudB.At(r.who.Rect, 0f, 0f, W, WhoH);
            r.who.Text.enableWordWrapping = false;
            r.who.Text.richText = false; // names from the mission and other players
            r.text = HudB.LabelAt(r.rt, "Words", Size, 0f, WhoH, W, TextAlignmentOptions.TopLeft);
            r.text.enableWordWrapping = true;
            r.text.richText = false;
            return r;
        }

        /// <summary>top: board y to start at.</summary>
        public void Update(float top)
        {
            root.anchoredPosition = new Vector2(root.anchoredPosition.x, -top);
            float now = Time.time;
            entries.RemoveAll(e => now - e.start > e.life);

            UpdateLive();
            var shown = new List<Entry>(live);
            for (int i = entries.Count - 1; i >= 0 && shown.Count < RadioText.CaptionRows; i--) shown.Add(entries[i]);
            if (current == null || !shown.SequenceEqual(current)) Rebuild(shown);

            for (int i = 0; i < shown.Count; i++)
            {
                Entry e = shown[i];
                rows[i].group.alpha = i < live.Count ? e.alpha : Mathf.Clamp01((e.life - (now - e.start)) / Fade);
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
            while (live.Count > count) live.RemoveAt(live.Count - 1);
            for (int i = 0; i < count; i++)
            {
                OverwatchCaptions.Line l = lines[i];
                string text = (l.Text ?? "").ToUpperInvariant();
                if (i == live.Count) live.Add(null);
                if (live[i] == null || live[i].text != text || live[i].speaker != l.Speaker)
                    live[i] = new Entry { speaker = l.Speaker, text = text };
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
                // An enemy's tag has padding; the others start at the same edge as the words.
                float pad = e.enemy ? 6f : 0f;
                r.who.SetInverse(e.enemy);
                r.who.Text.text = e.speaker ?? "";
                Ui.Fill(r.who.Text.rectTransform, pad, 0f, pad, 0f);
                HudB.At(r.who.Rect, 0f, 0f, r.who.Text.GetPreferredValues(r.who.Text.text).x + 2f * pad, WhoH);
                r.text.text = e.text;
                float h = Mathf.Max(LineH, r.text.GetPreferredValues(e.text, W, 0f).y);
                HudB.At(r.text.rectTransform, 0f, WhoH + 1f, W, h);
                HudB.At(r.rt, 0f, y, W, WhoH + 1f + h);
                y += WhoH + 1f + h + Gap;
            }
            for (int i = shown.Count; i < rows.Count; i++)
                if (rows[i].rt.gameObject.activeSelf) rows[i].rt.gameObject.SetActive(false);
            Height = y;
        }
    }
}

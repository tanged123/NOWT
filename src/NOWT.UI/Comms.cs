using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Radio chatter (docs/hud-layout.md, zone Comms): NO Aces High's AWACS and ace lines, which it sends to the
    /// game's top-left message box, where they ran into the flight data. While NOWT's feeds run they show here
    /// instead, as subtitles at the bottom centre over the status messages: the speaker as a small tracked label
    /// (amber for your side, orange for the enemy) over the line in off-white, no backing, shadowed like the rest
    /// of the HUD. Newest at the bottom, up to <see cref="Max"/> lines, each fading after its reading time.
    /// The game's own messages and chat are untouched (see <see cref="GameMessages"/>).
    /// </summary>
    internal class Comms
    {
        private class Entry
        {
            public string speaker, text;
            public bool enemy;
            public float start, life;
        }

        private class Row
        {
            public RectTransform rt;
            public CanvasGroup group;
            public TextMeshProUGUI speaker, text;
        }

        private const int Max = 3;
        private const float W = 1000f, SpeakerH = 16f, Gap = 10f, Fade = 0.5f;
        /// <summary>Bottom edge above the screen bottom: clear of the status messages (4 rows from 32).</summary>
        private const float Bottom = 180f;

        private static readonly List<Entry> entries = new List<Entry>(); // oldest first

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();

        internal static bool Replacing => Plugin.Cfg.HudComms.Value && Feeds.Active; // for the whole mission (see Feeds)

        /// <summary>Above zero while NO Aces High is showing a radio line (its game-message call is ours to take).</summary>
        internal static int InRadio;

        public Comms(Transform parent)
        {
            Vector2 bc = new Vector2(0.5f, 0);
            root = Ui.Place(Ui.Rect("Comms", parent), bc, bc, new Vector2(0, Bottom), new Vector2(W, 300));
        }

        /// <summary>Takes one radio line as NO Aces High wrote it.</summary>
        internal static void Add(string raw)
        {
            if (!CommsText.TryParse(raw, out string speaker, out string text, out bool enemy)) return;
            entries.Add(new Entry { speaker = speaker.ToUpperInvariant(), text = text, enemy = enemy, start = Time.time, life = CommsText.Life(text) });
            while (entries.Count > Max) entries.RemoveAt(0);
        }

        private Row MakeRow(int i)
        {
            var r = new Row();
            Vector2 bc = new Vector2(0.5f, 0);
            r.rt = Ui.Place(Ui.Rect("Line" + i, root), bc, bc, Vector2.zero, new Vector2(W, 40));
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.group.blocksRaycasts = false;
            Vector2 tc = new Vector2(0.5f, 1);
            r.speaker = Ui.Label(r.rt, "Speaker", 12, Ui.HudCaution, TextAlignmentOptions.Midline, bold: true);
            r.speaker.characterSpacing = 14f;
            Ui.Place(r.speaker.rectTransform, tc, tc, Vector2.zero, new Vector2(W, SpeakerH));
            r.text = Ui.Label(r.rt, "Text", 18, Ui.HudPaper, TextAlignmentOptions.Top);
            r.text.enableWordWrapping = true;
            r.text.overflowMode = TextOverflowModes.Overflow;
            r.text.richText = false;
            Ui.Place(r.text.rectTransform, tc, tc, new Vector2(0, -SpeakerH - 2), new Vector2(W, 24));
            Ui.DropShadow(r.speaker);
            Ui.DropShadow(r.text);
            return r;
        }

        public void Update()
        {
            float now = Time.time;
            entries.RemoveAll(e => now - e.start > e.life);
            root.anchoredPosition = new Vector2(0, Bottom + HudRoot.BottomInset); // rises with the bottom dock over NO Aces High's bars

            float y = 0f;
            int shown = 0;
            for (int i = entries.Count - 1; i >= 0; i--, shown++) // newest at the bottom
            {
                Entry e = entries[i];
                if (shown >= rows.Count) rows.Add(MakeRow(shown));
                Row r = rows[shown];
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);

                Ui.SetText(r.speaker, e.speaker);
                r.speaker.gameObject.SetActive(e.speaker.Length > 0);
                Color c = e.enemy ? Ui.Orange : Ui.HudCaution;
                if (r.speaker.color != c) r.speaker.color = c;
                Ui.SetText(r.text, e.text);

                float textH = Mathf.Ceil(r.text.GetPreferredValues(e.text, W, 0f).y);
                float top = e.speaker.Length > 0 ? SpeakerH + 2f : 0f;
                r.text.rectTransform.anchoredPosition = new Vector2(0, -top);
                r.text.rectTransform.sizeDelta = new Vector2(W, textH);
                float h = top + textH;
                r.rt.sizeDelta = new Vector2(W, h);
                r.rt.anchoredPosition = new Vector2(0, y);
                y += h + Gap;

                float left = e.life - (now - e.start);
                r.group.alpha = Mathf.Clamp01(left / Fade);
            }
            for (int i = shown; i < rows.Count; i++)
                if (rows[i].rt.gameObject.activeSelf) rows[i].rt.gameObject.SetActive(false);
        }
    }

    /// <summary>Marks the span of NO Aces High's ShowLocal (it shows one radio line) so <see cref="CommsRedirect"/> knows the line is radio.</summary>
    [HarmonyPatch]
    internal static class CommsRadioScope
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = AccessTools.TypeByName("NOAcesHigh.Chatter");
            target = t != null ? AccessTools.Method(t, "ShowLocal") : null;
            return target != null;
        }

        private static MethodBase TargetMethod() => target;

        private static void Prefix() => Comms.InRadio++;

        private static Exception Finalizer(Exception __exception)
        {
            Comms.InRadio = Math.Max(0, Comms.InRadio - 1);
            return __exception;
        }
    }

    /// <summary>
    /// The game message NO Aces High sends for a radio line goes to the comms slot instead of the game's box.
    /// Anything else (and everything while NOWT's feeds aren't running) goes on to the game as before.
    /// </summary>
    [HarmonyPatch(typeof(MessageUI), nameof(MessageUI.GameMessage), new[] { typeof(string) })]
    internal static class CommsRedirect
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(string message)
        {
            if (Comms.InRadio <= 0 || !Comms.Replacing) return true;
            Comms.Add(message);
            return false;
        }
    }
}

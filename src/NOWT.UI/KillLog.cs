using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Kill feed (docs/hud-layout.md, zone L2): replaces the game's top-left kill feed while the new HUD shows.
    /// Plain text on the world under the flight data panel, left-aligned, newest on top, fading out after a
    /// few seconds. Names keep the game's case: your side in light blue, others in peach; the words between
    /// them are off-white (amber when you made the kill, orange when you were the one killed).
    /// Everything the game sends to its kill feed (kills, captures, repairs) shows here, filtered by
    /// the game's own kill feed settings.
    /// </summary>
    internal class KillLog
    {
        private class Entry
        {
            public string text;
            public bool youKiller, youVictim;
            public float time;
        }

        private class Row
        {
            public RectTransform rt;
            public CanvasGroup group;
            public SlantCard card;
            public TextMeshProUGUI text;
        }

        private const int Max = 7;
        private const float Life = 8f, Fade = 1f, H = 26f, Gap = 2f;
        private static readonly Color Blue = Ui.HudGauge, Other = Ui.HudPeach;
        private static readonly float[] StackFade = { 1f, 1f, 1f, 0.92f, 0.8f, 0.65f, 0.5f };
        private static readonly Regex ColorTag = new Regex(@"<color=#?([0-9A-Fa-f]{6,8})>(.*?)</color>");

        private static readonly List<Entry> entries = new List<Entry>();
        private static bool dirty;

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();

        public KillLog(Transform parent) : this(parent, new Vector2(32, -(32 + FlightDataPanel.H + 16))) { }

        /// <summary>
        /// Top edge in reference px below the screen top: under the flight block (Corners), or with the centre tapes
        /// at the margin, under any radio subtitles in the corner (docs/hud-layout.md, zone L2).
        /// </summary>
        public void Follow(bool centreLayout, float commsHeight)
        {
            float top = centreLayout ? 32f + (commsHeight > 0f ? commsHeight + 16f : 0f) : 32f + FlightDataPanel.H + 16f;
            Vector2 want = new Vector2(32f, -top);
            if ((root.anchoredPosition - want).sqrMagnitude > 0.01f)
                root.anchoredPosition = Vector2.Lerp(root.anchoredPosition, want, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
        }

        /// <summary>topLeft: offset from the screen's top-left corner (the spawn screen puts it at the top).</summary>
        public KillLog(Transform parent, Vector2 topLeft)
        {
            Vector2 tl = new Vector2(0, 1);
            root = Ui.Place(Ui.Rect("KillLog", parent), tl, tl, topLeft, new Vector2(520, 200));
        }

        internal static bool Replacing => Plugin.Cfg.HudKillLog.Value && Feeds.Active; // for the whole mission (see Feeds)

        // ---------- input ----------

        /// <summary>Turn one game kill feed line into a styled entry.</summary>
        internal static void Add(string message, bool youKiller, bool youVictim)
        {
            if (string.IsNullOrEmpty(message)) return;
            string friendly = FriendlyHex();
            string verbHex = Ui.Hex(youKiller ? Ui.HudCaution : youVictim ? Ui.Orange : Ui.HudPaper);

            var sb = new StringBuilder();
            int last = 0;
            foreach (Match m in ColorTag.Matches(message))
            {
                Plain(sb, message.Substring(last, m.Index - last), verbHex);
                string hex = m.Groups[1].Value.ToUpperInvariant();
                Color c;
                if (friendly != null) c = hex.StartsWith(friendly.Substring(0, 6)) ? Blue : Other;
                else if (!ColorUtility.TryParseHtmlString("#" + hex, out c)) c = Ui.HudPaper;
                sb.Append($"<color={Ui.Hex(c)}>{StripTags(m.Groups[2].Value)}</color>");
                last = m.Index + m.Length;
            }
            Plain(sb, message.Substring(last), verbHex);

            entries.Insert(0, new Entry { text = sb.ToString().Trim(), youKiller = youKiller, youVictim = youVictim, time = Time.time });
            while (entries.Count > Max) entries.RemoveAt(entries.Count - 1);
            dirty = true;
        }

        /// <summary>Text between unit names ("shot down", "was rescued by"), as the game wrote it.</summary>
        private static void Plain(StringBuilder sb, string s, string hex)
        {
            s = StripTags(s).Trim();
            if (s.Length == 0) { sb.Append(' '); return; }
            sb.Append($" <color={hex}>{s}</color> ");
        }

        private static string StripTags(string s) => Regex.Replace(s, "<[^>]*>", "");

        private static string friendlyHex;
        private static FactionHQ friendlyHq;

        /// <summary>The colour the game gives your own faction (RRGGBBAA), or null with no faction.</summary>
        internal static string FriendlyHex()
        {
            if (!GameManager.GetLocalHQ(out FactionHQ hq) || hq == null) return null;
            if (hq != friendlyHq)
            {
                friendlyHq = hq;
                friendlyHex = null;
                try
                {
                    var m = AccessTools.Method(typeof(MessageManager), "ColorFromFaction");
                    if (m != null) friendlyHex = ColorUtility.ToHtmlStringRGBA((Color)m.Invoke(null, new object[] { hq })).ToUpperInvariant();
                }
                catch { friendlyHex = null; }
            }
            return friendlyHex;
        }

        // ---------- drawing ----------

        private Row MakeRow(int i)
        {
            var r = new Row();
            r.rt = Ui.Place(Ui.Rect("Row" + i, root), new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(100, H));
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.group.blocksRaycasts = false;
            r.card = Ui.Slant(r.rt, "Card", Color.clear, Color.clear, 0f);
            r.card.Slant = 0f; // straight rows (design: no tilt)
            Ui.Fill(r.card.rectTransform);
            r.text = Ui.Label(r.card.rectTransform, "Text", 18, Ui.HudPaper, TextAlignmentOptions.MidlineLeft, bold: true);
            r.text.overflowMode = TextOverflowModes.Overflow;
            r.text.richText = true;
            Ui.Fill(r.text.rectTransform, 0, 2, 0, 0);
            Ui.OutlineOutside(r.text, 0.2f);
            Ui.DropShadow(r.text);
            return r;
        }

        public void Update()
        {
            float now = Time.time;
            for (int i = entries.Count - 1; i >= 0; i--)
                if (now - entries[i].time > Life) { entries.RemoveAt(i); dirty = true; }

            if (dirty) Rebuild();

            for (int i = 0; i < entries.Count && i < rows.Count; i++)
            {
                float fade = Mathf.Clamp01((Life - (now - entries[i].time)) / Fade);
                rows[i].group.alpha = fade * StackFade[Mathf.Min(i, StackFade.Length - 1)];
            }
        }

        private void Rebuild()
        {
            dirty = false;
            float y = 0f;
            for (int i = 0; i < entries.Count; i++)
            {
                if (i >= rows.Count) rows.Add(MakeRow(i));
                Row r = rows[i];
                Entry e = entries[i];
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                // text only, no frame (design 2026-12-04); the shadow keeps it readable
                r.card.color = Color.clear;
                r.card.Edge = Color.clear;
                r.text.text = e.text;
                float w = r.text.GetPreferredValues(e.text).x + 8f;
                r.rt.sizeDelta = new Vector2(w, H);
                r.rt.anchoredPosition = new Vector2(0f, -y);
                y += H + Gap;
            }
            for (int i = entries.Count; i < rows.Count; i++)
                if (rows[i].rt.gameObject.activeSelf) rows[i].rt.gameObject.SetActive(false);
        }

        public static void Clear()
        {
            entries.Clear();
            dirty = true;
        }
    }

    /// <summary>Every line the game sends to its kill feed goes to the new one instead.</summary>
    [HarmonyPatch(typeof(GameplayUI), nameof(GameplayUI.KillFeed))]
    internal static class KillFeedRedirect
    {
        private static bool Prefix(string message)
        {
            if (!KillLog.Replacing || PlayerSettings.killFeedNbLines == 0) return true;
            KillLog.Add(message, KillRpcContext.YouKiller, KillRpcContext.YouVictim);
            return false;
        }
    }

    /// <summary>Notes whether the local player is the killer or the victim of the kill being reported.</summary>
    [HarmonyPatch(typeof(MessageManager), "UserCode_RpcKillMessage_635947223")]
    internal static class KillRpcContext
    {
        internal static bool YouKiller, YouVictim;

        private static void Prefix(PersistentID killerID, PersistentID killedID)
        {
            YouKiller = UnitRegistry.TryGetPersistentUnit(killerID, out PersistentUnit killer) && killer != null && GameManager.IsLocalPlayer(killer.player);
            YouVictim = UnitRegistry.TryGetPersistentUnit(killedID, out PersistentUnit killed) && killed != null && GameManager.IsLocalPlayer(killed.player);
        }

        private static void Finalizer()
        {
            YouKiller = YouVictim = false;
        }
    }
}

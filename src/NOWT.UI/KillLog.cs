using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Kill feed in style B (board "Flight HUD · B Collimated"): replaces the game's top-left kill feed while the
    /// new HUD shows. Top-left at (32, 32), 15px lines, newest on top, fading out after a few seconds. One colour:
    /// names in capitals, the words between them fainter; lines without you in them at 60%.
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
            public TextMeshProUGUI text;
        }

        private const int Max = 7;
        private const float Life = 8f, Fade = 1f, H = 25.5f, Gap = 0f; // 15px at line-height 1.7
        private static readonly float[] StackFade = { 1f, 1f, 1f, 0.92f, 0.8f, 0.65f, 0.5f };
        private static readonly Regex ColorTag = new Regex(@"<color=#?([0-9A-Fa-f]{6,8})>(.*?)</color>");

        private static readonly List<Entry> entries = new List<Entry>();
        private static bool dirty;

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();
        private float room = float.MaxValue;

        public KillLog(Transform parent)
        {
            Vector2 tl = new Vector2(0, 1);
            root = Ui.Place(Ui.Rect("KillLog", parent), tl, tl, new Vector2(LeftColumn.X, -LeftColumn.Top), new Vector2(520, 200));
        }

        internal static bool Replacing => Plugin.Cfg.HudKillLog.Value && Feeds.Active; // for the whole mission (see Feeds)

        // ---------- input ----------

        /// <summary>Turn one game kill feed line into a styled entry.</summary>
        internal static void Add(string message, bool youKiller, bool youVictim)
        {
            if (string.IsNullOrEmpty(message)) return;
            var sb = new StringBuilder();
            int last = 0;
            foreach (Match m in ColorTag.Matches(message))
            {
                Plain(sb, message.Substring(last, m.Index - last));
                sb.Append("<noparse>").Append(StripTags(m.Groups[2].Value).ToUpperInvariant()).Append("</noparse>");
                last = m.Index + m.Length;
            }
            Plain(sb, message.Substring(last));

            entries.Insert(0, new Entry { text = sb.ToString().Trim(), youKiller = youKiller, youVictim = youVictim, time = Time.time });
            while (entries.Count > Max) entries.RemoveAt(entries.Count - 1);
            dirty = true;
        }

        /// <summary>Text between unit names ("shot down", "was rescued by"), fainter.</summary>
        private static void Plain(StringBuilder sb, string s)
        {
            s = StripTags(s).Trim();
            if (s.Length == 0) { sb.Append(' '); return; }
            sb.Append(" <alpha=#8C><noparse>").Append(s.ToUpperInvariant()).Append("</noparse><alpha=#FF> ");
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
            r.text = HudB.Label(r.rt, "Text", 15, TextAlignmentOptions.MidlineLeft);
            r.text.richText = true;
            r.text.overflowMode = TextOverflowModes.Ellipsis; // a line longer than the room beside the big map
            Ui.Fill(r.text.rectTransform);
            return r;
        }

        /// <summary>top: board y to start at; the oldest lines that would reach past the column's end stay hidden. room: the widest a line may be.</summary>
        public void Update(float top, float room = float.MaxValue)
        {
            if (room != this.room) { this.room = room; dirty = true; }
            root.anchoredPosition = new Vector2(LeftColumn.X, -top);
            int fit = LeftColumn.Rows(top, H, Max);
            float now = Time.time;
            for (int i = entries.Count - 1; i >= 0; i--)
                if (now - entries[i].time > Life) { entries.RemoveAt(i); dirty = true; }

            if (dirty) Rebuild();

            for (int i = 0; i < entries.Count && i < rows.Count; i++)
            {
                float fade = Mathf.Clamp01((Life - (now - entries[i].time)) / Fade);
                bool you = entries[i].youKiller || entries[i].youVictim;
                rows[i].group.alpha = i >= fit ? 0f : fade * StackFade[Mathf.Min(i, StackFade.Length - 1)] * (you ? 1f : 0.6f);
            }
        }

        /// <summary>Height of the rows showing from there, 0 with none.</summary>
        internal static float Height(float top)
        {
            int n = Mathf.Min(entries.Count, LeftColumn.Rows(top, H, Max));
            return n > 0 ? n * (H + Gap) - Gap : 0f;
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
                r.text.text = e.text;
                float w = Mathf.Min(r.text.GetPreferredValues(e.text).x + 8f, room);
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
    [HarmonyPatch]
    internal static class KillRpcContext
    {
        internal static bool YouKiller, YouVictim;

        private static System.Reflection.MethodBase TargetMethod() => MirageRpc.UserCode(typeof(MessageManager), "RpcKillMessage");

        private static bool Prepare() => TargetMethod() != null;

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

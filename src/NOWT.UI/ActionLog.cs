using System.Collections.Generic;
using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Aircraft status messages: "Stability Assist Enabled",
    /// "Cleared to taxi to Runway 23", "Flares rearmed by ...", system failures ... Replaces the game's green box at
    /// the top centre (AircraftActionsReport) while the new HUD shows: white words centred over the minimap (board
    /// 1567..1907, bottom line at 742), newest at the bottom, at 75%, each staying as long as the game asked.
    /// Failures (the game colours them as alerts) show in the alert colour at full strength. Lives in the bottom dock.
    /// </summary>
    internal class ActionLog
    {
        private class Entry
        {
            public string text;
            public bool warn;
            public float time, life;
        }

        private class Row
        {
            public RectTransform rt;
            public CanvasGroup group;
            public TextMeshProUGUI text;
        }

        private const int Max = 4;
        private const float X = 1567f, Y = 742f, W = 340f, H = 22f, Fade = 0.5f, Faint = 0.85f, MaxLife = 12f;
        private static readonly Regex AnyTag = new Regex(@"<[^>]*>"); // every rich-text tag (0.35 sends <b> too)
        private static readonly List<Entry> entries = new List<Entry>();
        private static bool dirty;

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();

        public ActionLog(Transform parent)
        {
            root = HudB.ScreenBox(parent, "ActionLog", X, Y, W, H, bottom: true);
        }

        internal static bool Enabled => Plugin.Cfg.HudActionLog.Value && Plugin.Cfg.NewHud.Value && !ModCompat.UiPlus.OwnsHud;

        private static AircraftActionsReport box;
        private static CanvasGroup boxGroup;

        /// <summary>
        /// Hide the game's own box while the new HUD shows (show it again otherwise). Messages are
        /// always copied here too, so ones sent before the HUD appears (e.g. at spawn) still show.
        /// </summary>
        internal static void SyncGameBox(bool hide)
        {
            hide &= Enabled;
            AircraftActionsReport r = SceneSingleton<AircraftActionsReport>.i;
            if (r == null) return;
            if (r != box) { box = r; boxGroup = r.GetComponent<CanvasGroup>(); }
            if (boxGroup == null)
            {
                if (!hide) return;
                boxGroup = r.gameObject.AddComponent<CanvasGroup>();
                boxGroup.blocksRaycasts = false;
            }
            float a = hide ? 0f : 1f;
            if (boxGroup.alpha != a) boxGroup.alpha = a;
        }

        internal static void Add(string report, float seconds)
        {
            if (string.IsNullOrEmpty(report)) return;
            bool warn = report.Contains("<color");
            string text = AnyTag.Replace(report, "").Trim();
            foreach (string line in text.Split('\n'))
            {
                string l = line.Trim();
                if (l.Length == 0) continue;
                // Same message again while it still shows: keep the one on screen (and its clock), so a
                // message the game keeps re-sending can't stay up forever.
                if (entries.Exists(e => e.text == l)) continue;
                entries.Add(new Entry { text = l, warn = warn, time = Time.time, life = Mathf.Clamp(seconds, 1.5f, MaxLife) });
            }
            while (entries.Count > Max) entries.RemoveAt(0);
            dirty = true;
        }

        /// <summary>A new aircraft (respawn): drop what the last one was told.</summary>
        internal static void Reset()
        {
            entries.Clear();
            dirty = true;
        }

        private Row MakeRow(int i)
        {
            var r = new Row();
            r.text = HudB.Words(root, "Row" + i, BarLook.Caption, TextAlignmentOptions.Midline);
            r.text.richText = false;
            r.rt = HudB.At(r.text.rectTransform, 0, 0, 10, H);
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.group.blocksRaycasts = false;
            return r;
        }

        public void Update()
        {
            float now = Time.time;
            for (int i = entries.Count - 1; i >= 0; i--)
                if (now - entries[i].time > entries[i].life) { entries.RemoveAt(i); dirty = true; }

            if (dirty) Rebuild();

            // rows[0] is the newest (bottom)
            for (int i = 0; i < entries.Count && i < rows.Count; i++)
            {
                Entry e = entries[entries.Count - 1 - i];
                rows[i].group.alpha = Mathf.Clamp01((e.life - (now - e.time)) / Fade) * (e.warn ? 1f : Faint);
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
                Entry e = entries[entries.Count - 1 - i];
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                r.text.color = e.warn ? HudB.AlertWords : SortieKit.White;
                r.text.text = e.text;
                float w = r.text.GetPreferredValues(e.text).x + 2f;
                r.rt.sizeDelta = new Vector2(w, H);
                // Centred over the map; a line longer than the map ends at its right edge, short of the screen's.
                r.rt.anchoredPosition = new Vector2(Mathf.Min((W - w) / 2f, W - w), y);
                y += H;
            }
            for (int i = entries.Count; i < rows.Count; i++)
                if (rows[i].rt.gameObject.activeSelf) rows[i].rt.gameObject.SetActive(false);
        }
    }

    /// <summary>The game's top-centre status box: copy every line to the new one (the game's box is hidden while the HUD shows).</summary>
    [HarmonyPatch(typeof(AircraftActionsReport), nameof(AircraftActionsReport.ReportText))]
    internal static class ActionsReportRedirect
    {
        private static void Prefix(string report, float displayTime)
        {
            if (ActionLog.Enabled) ActionLog.Add(report, displayTime);
        }
    }

    /// <summary>The game empties its box for each new aircraft; empty ours too.</summary>
    [HarmonyPatch(typeof(AircraftActionsReport), nameof(AircraftActionsReport.Initialize))]
    internal static class ActionsReportReset
    {
        private static void Prefix() => ActionLog.Reset();
    }
}

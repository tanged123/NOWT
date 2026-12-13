using System.Collections.Generic;
using System.Text.RegularExpressions;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Aircraft status messages ("Stability Assist Enabled", "Cleared to taxi to Runway 23", "Rearmed 100%
    /// complete - cost: $415.0k ...", system failures ...), docs/hud-layout.md zone BC. Replaces the game's green
    /// box at the top centre (AircraftActionsReport) while the new HUD shows: one-line shadowed notices at the
    /// bottom centre, newest at the bottom, each staying as long as the game asked. Failures (the game colours
    /// them as alerts) are orange.
    /// Receipts: with "Funds In Flight" = Receipt, a line that names money and arrives within a couple of
    /// seconds of a funds change gets the game's confirmed new balance added, and stays at least 4 s.
    /// </summary>
    internal class ActionLog
    {
        private class Entry
        {
            public string text, baseText;
            public bool warn;
            public float time, life;
        }

        private class Row
        {
            public RectTransform rt;
            public CanvasGroup group;
            public UnityEngine.UI.Image card;
            public TextMeshProUGUI text;
        }

        private const int Max = 4;
        private const float H = 30f, Gap = 4f, Fade = 0.5f, Bottom = 32f, ReceiptLife = 4f;
        private static readonly Regex ColorTag = new Regex(@"</?color[^>]*>");
        private static readonly List<Entry> entries = new List<Entry>();
        private static bool dirty;

        private readonly RectTransform root;
        private readonly List<Row> rows = new List<Row>();

        public ActionLog(Transform parent)
        {
            Vector2 bc = new Vector2(0.5f, 0);
            root = Ui.Place(Ui.Rect("ActionLog", parent), bc, bc, new Vector2(0, Bottom), new Vector2(900, 200));
        }

        internal static bool Enabled => Plugin.Cfg.HudActionLog.Value && Plugin.Cfg.NewHud.Value && HudShare.Runs(Plugin.Cfg.KeepFeeds);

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
            string text = ColorTag.Replace(report, "").Trim();
            foreach (string line in text.Split('\n'))
            {
                string l = line.Trim();
                if (l.Length == 0) continue;
                // Same message again: refresh it instead of stacking a copy.
                entries.RemoveAll(e => e.baseText == l);
                var e = new Entry { text = l, baseText = l, warn = warn, time = Time.time, life = Mathf.Max(seconds, 1.5f) };
                entries.Add(e);
                if (Receipts && HudText.IsReceipt(l, Time.time - fundsTime)) AttachBalance(e);
            }
            while (entries.Count > Max) entries.RemoveAt(0);
            dirty = true;
        }

        private static float fundsTime = -100f;
        private static double fundsBalance;

        private static bool Receipts => Plugin.Cfg.HudFunds.Value && Plugin.Cfg.FundsInFlight.Value == FundsDisplay.Receipt;

        /// <summary>
        /// The player's money just changed to balance (whole dollars, the game's own value). The newest status
        /// line about money, if it came in within the receipt window, shows the balance; a line that comes in
        /// shortly after gets it in <see cref="Add"/>.
        /// </summary>
        internal static void NoteFunds(double balance)
        {
            fundsTime = Time.time;
            fundsBalance = balance;
            if (!Receipts) return;
            for (int i = entries.Count - 1; i >= 0; i--)
                if (HudText.IsReceipt(entries[i].baseText, Time.time - entries[i].time)) { AttachBalance(entries[i]); break; }
        }

        private static void AttachBalance(Entry e)
        {
            e.text = HudText.WithBalance(e.baseText, fundsBalance);
            float left = e.life - (Time.time - e.time);
            if (left < ReceiptLife) e.life += ReceiptLife - left;
            dirty = true;
        }

        private Row MakeRow(int i)
        {
            var r = new Row();
            Vector2 bc = new Vector2(0.5f, 0);
            r.rt = Ui.Place(Ui.Rect("Row" + i, root), bc, bc, Vector2.zero, new Vector2(100, H));
            r.group = r.rt.gameObject.AddComponent<CanvasGroup>();
            r.group.blocksRaycasts = false;
            r.card = Ui.Image(r.rt, "Card", Ui.HudOpen);
            Ui.Fill(r.card.rectTransform);
            r.text = Ui.Label(r.card.rectTransform, "Text", 15, Ui.HudPaper, TextAlignmentOptions.Midline, bold: true);
            r.text.overflowMode = TextOverflowModes.Overflow;
            r.text.richText = true;
            Ui.Fill(r.text.rectTransform, 0, 2.5f, 0, 0);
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
                rows[i].group.alpha = Mathf.Clamp01((e.life - (now - e.time)) / Fade);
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
                r.text.color = e.warn ? Ui.Orange : Ui.HudPaper;
                r.text.text = e.text;
                float w = r.text.GetPreferredValues(e.text).x + 28f;
                r.rt.sizeDelta = new Vector2(w, H);
                r.rt.anchoredPosition = new Vector2(0, y);
                y += H + Gap;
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
}

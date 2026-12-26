using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The aircraft page's FACTS: the game's own figures, and from the modpack's guide (AircraftFacts) the mod an aircraft
    /// comes from, what was changed for balance and why, and how many weapons each station can carry.
    /// </summary>
    internal static partial class EncyclopediaAircraft
    {
        private const float FactPad = 24f, FactRowH = 43f;
        private static float FactW => RightW - 2 * FactPad;
        private static ScrollRect factsScroll;
        private static RectTransform factsContent;

        private static void BuildFacts(RectTransform p)
        {
            float h = p.sizeDelta.y - 16f;
            factsScroll = H.Scroller(p, "Rows", FactPad, 8, RightW - FactPad - 4f, h, out factsContent);
        }

        /// <summary>Writes the page anew for another aircraft.</summary>
        private static void ShowFacts(Craft c)
        {
            foreach (Transform old in factsContent) Object.Destroy(old.gameObject);
            AircraftDefinition d = c.def;
            AircraftFacts f = c.facts;
            string arrow = S.Has(Fc.Text, "→") ? " → " : " > ";
            string Change(string before, string now) => before == null ? now : $"<color=#8C9096>{before}{arrow}</color>{now}";
            string rank = d.aircraftParameters.rankRequired.ToString();

            float y = 8f, colW = (FactW - 34f) / 2f;
            var figures = new List<(string, string)>
            {
                ("Price", Change(f.PriceBefore is float p ? UnitConverter.ValueReading(p) : null, UnitConverter.ValueReading(d.value))),
                ("Radar signature", Change(f.RcsBefore?.ToString("0.####"), d.radarSize.ToString("0.####"))),
                ("Rank", Change(f.RankBefore?.ToString("0"), rank)),
                ("Empty weight", EncyclopediaScreen.GameText("emptyWeight")),
                ("Top speed", UnitConverter.SpeedReading(d.aircraftInfo.maxSpeed / 3.6f)),
                ("Length", UnitConverter.DimensionReading(d.length)),
                ("Stall speed", UnitConverter.SpeedReading(d.aircraftInfo.stallSpeed / 3.6f)),
                ("Width", UnitConverter.DimensionReading(d.width)),
                ("Turn", d.aircraftInfo.maneuverability.ToString("0.0") + " g"),
                ("Height", UnitConverter.DimensionReading(d.height)),
            };
            for (int i = 0; i < figures.Count; i++)
                Fact(figures[i].Item1, figures[i].Item2, i % 2 * (colW + 34f), y + i / 2 * FactRowH, colW);
            y += (figures.Count + 1) / 2 * FactRowH;

            if (f.Known)
            {
                y = Section("WHERE IT COMES FROM", y);
                void Row(string k, string v)
                {
                    if (v.Length == 0) return;
                    Fact(k, MissionsScreen.Esc(v), 0, y, FactW);
                    y += FactRowH;
                }
                Row("Mod", f.Modded ? f.Mod : "None, it is the game's own");
                Row(f.Modded ? "Author" : "Studio", f.Author);
                Row("Flown by the AI", f.AiUse);
                if (f.Note.Length > 0) y = Paragraph(MissionsScreen.Esc(f.Note), y + 8f);
            }
            if (f.Rebalanced || f.Why.Length > 0)
            {
                y = Section("CHANGED FOR BALANCE", y);
                var changes = new List<string>();
                if (f.PriceBefore is float price) changes.Add($"Price {UnitConverter.ValueReading(price)}{arrow}{UnitConverter.ValueReading(d.value)}.");
                if (f.RankBefore is float oldRank) changes.Add($"Rank {oldRank:0}{arrow}{rank}.");
                if (f.RcsBefore is float rcs) changes.Add($"Radar signature {rcs:0.####}{arrow}{d.radarSize:0.####}.");
                string text = changes.Count > 0 ? $"<color=#F2C14E>{string.Join(" ", changes)}</color> " : "";
                y = Paragraph(text + MissionsScreen.Esc(f.Why), y + 4f);
            }

            HardpointSet[] sets = shown != null && shown.weaponManager != null ? shown.weaponManager.hardpointSets : null;
            if (sets != null && sets.Length > 0)
            {
                y = Section("WHAT IT CARRIES", y) + 4f;
                float w = (FactW - 8f) / 2f;
                for (int i = 0; i <= sets.Length; i++)
                {
                    float x = i % 2 * (w + 8f), top = y + i / 2 * 58f;
                    if (i == sets.Length)
                    {
                        H.SBtn go = H.MakeBtn(factsContent, "Fit", x, top, 50, "FIT WEAPONS", true, () => SetTab(true), w, 15f, 0.1f);
                        H.Paint(go, true);
                        break;
                    }
                    int count = AircraftFitting.WeaponsFor(sets[i]).Count;
                    RectTransform box = H.SBox(factsContent, "Station", x, top, w, 50);
                    TextMeshProUGUI n = S.Label(box, "N", Fc.Text, 19, S.Dim, w - 134, 0, 120, 50, 0f, TextAlignmentOptions.MidlineRight);
                    n.text = count == 1 ? "1 weapon" : count + " weapons";
                    TextMeshProUGUI name = H.Cut(box, "Name", Fc.Text, 22, S.White, 14, 0, w - 34 - S.Width(n), 50);
                    H.ShrinkToFit(name, 15f);
                    name.text = MissionsScreen.Esc(sets[i].name ?? "");
                }
                y += (sets.Length + 2) / 2 * 58f;
            }
            factsContent.sizeDelta = new Vector2(factsContent.sizeDelta.x, y + 8f);
            factsScroll.StopMovement();
            factsContent.anchoredPosition = Vector2.zero;
        }

        private static float Section(string title, float y)
        {
            S.Label(factsContent, "Section", Fc.Wide, 14, S.Gold, 0, y + 20f, FactW, 24, 0.08f).text = title;
            return y + 50f;
        }

        private static float Paragraph(string text, float y)
        {
            TextMeshProUGUI t = S.Label(factsContent, "Text", Fc.Text, 23, S.Body, 0, y, FactW, 10, 0f, TextAlignmentOptions.TopLeft);
            t.enableWordWrapping = true;
            t.lineSpacing = -8f;
            t.text = text;
            float h = Mathf.Ceil(MenuKit.Height(t, text, FactW)) + 4f;
            t.rectTransform.sizeDelta = new Vector2(FactW, h);
            return y + h;
        }

        private static void Fact(string key, string value, float x, float y, float w)
        {
            MenuKit.Box(factsContent, "Line", x, y + FactRowH - 1f, w, 1f, S.Line);
            TextMeshProUGUI k = S.Label(factsContent, "K", Fc.Text, 22, S.Dim, x, y, w, FactRowH);
            k.text = key;
            float kw = S.Width(k) + 16f;
            TextMeshProUGUI v = H.Cut(factsContent, "V", Fc.Text, 22, S.White, x + kw, y, w - kw, FactRowH, TextAlignmentOptions.MidlineRight);
            H.ShrinkToFit(v, 16f);
            v.text = value;
        }
    }
}

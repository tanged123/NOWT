using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using static NOWT.UI.EncyclopediaKit;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The aircraft page's FACTS: the game's own figures, and from the modpack's guide (AircraftFacts) the mod an aircraft
    /// comes from, what was changed for balance and why, and how many weapons each station can carry.
    /// </summary>
    internal static partial class EncyclopediaAircraft
    {
        private static FactSheet sheet;

        /// <summary>Writes the page anew for another aircraft.</summary>
        private static void ShowFacts(Craft c)
        {
            sheet.Clear();
            AircraftDefinition d = c.def;
            AircraftFacts f = c.facts;
            string Change(string before, string now) => FactSheet.Change(before, now);
            string rank = d.aircraftParameters.rankRequired.ToString();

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
            float y = sheet.Figures(figures, 8f);

            if (f.Known)
            {
                y = sheet.Section("WHERE IT COMES FROM", y);
                y = sheet.Row("Mod", f.Modded ? f.Mod : "None, it is the game's own", y);
                y = sheet.Row(f.Modded ? "Author" : "Studio", f.Author, y);
                y = sheet.Row("Flown by the AI", f.AiUse, y);
                if (f.Note.Length > 0) y = sheet.Paragraph(MissionsScreen.Esc(f.Note), y + 8f);
            }
            if (f.Rebalanced || f.Why.Length > 0)
            {
                y = sheet.Section("CHANGED FOR BALANCE", y);
                var changes = new List<string>();
                if (f.PriceBefore is float price) changes.Add(FactSheet.ChangeNote("Price", UnitConverter.ValueReading(price), UnitConverter.ValueReading(d.value)));
                if (f.RankBefore is float oldRank) changes.Add(FactSheet.ChangeNote("Rank", $"{oldRank:0}", rank));
                if (f.RcsBefore is float rcs) changes.Add(FactSheet.ChangeNote("Radar signature", $"{rcs:0.####}", $"{d.radarSize:0.####}"));
                string text = changes.Count > 0 ? $"<color=#F2C14E>{string.Join(" ", changes)}</color> " : "";
                y = sheet.Paragraph(text + MissionsScreen.Esc(f.Why), y + 4f);
            }

            HardpointSet[] sets = shown != null && shown.weaponManager != null ? shown.weaponManager.hardpointSets : null;
            if (sets != null && sets.Length > 0)
            {
                y = sheet.Section("WHAT IT CARRIES", y) + 4f;
                float w = (FactW - 8f) / 2f;
                for (int i = 0; i <= sets.Length; i++)
                {
                    float x = i % 2 * (w + 8f), top = y + i / 2 * 58f;
                    if (i == sets.Length)
                    {
                        H.SBtn go = H.MakeBtn(sheet.content, "Fit", x, top, 50, "FIT WEAPONS", true, () => SetTab(true), w, 15f, 0.1f);
                        H.Paint(go, true);
                        break;
                    }
                    int count = AircraftFitting.WeaponsFor(sets[i]).Count;
                    RectTransform box = H.SBox(sheet.content, "Station", x, top, w, 50);
                    TextMeshProUGUI n = S.Label(box, "N", Fc.Text, 19, S.Dim, w - 134, 0, 120, 50, 0f, TextAlignmentOptions.MidlineRight);
                    n.text = count == 1 ? "1 weapon" : count + " weapons";
                    TextMeshProUGUI name = H.Cut(box, "Name", Fc.Text, 22, S.White, 14, 0, w - 34 - S.Width(n), 50);
                    H.ShrinkToFit(name, 15f);
                    name.text = MissionsScreen.Esc(sets[i].name ?? "");
                }
                y += (sets.Length + 2) / 2 * 58f;
            }
            sheet.Finish(y);
        }
    }
}

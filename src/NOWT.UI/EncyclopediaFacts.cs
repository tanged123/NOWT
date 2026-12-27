using System.Collections.Generic;
using static NOWT.UI.EncyclopediaKit;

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

            float y = 0f;
            void Figure(string key, string value) => y = sheet.Rich(key, value, y);
            Figure("Price", Change(f.PriceBefore is float p ? UnitConverter.ValueReading(p) : null, UnitConverter.ValueReading(d.value)));
            Figure("Rank", Change(f.RankBefore?.ToString("0"), rank));
            y = sheet.Row("Class", ClassOf(c.tags), y);
            Figure("Top speed", UnitConverter.SpeedReading(d.aircraftInfo.maxSpeed / 3.6f));
            Figure("Stall speed", UnitConverter.SpeedReading(d.aircraftInfo.stallSpeed / 3.6f));
            Figure("Turn", d.aircraftInfo.maneuverability.ToString("0.0") + " g");
            Figure("Radar signature", Change(f.RcsBefore?.ToString("0.####"), d.radarSize.ToString("0.####")));
            Figure("Empty weight", EncyclopediaScreen.GameText("emptyWeight"));
            Figure("Size", FactSheet.Size(d));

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
                y = sheet.Section("WHAT IT CARRIES", y);
                foreach (HardpointSet set in sets)
                {
                    int count = AircraftFitting.WeaponsFor(set).Count;
                    y = sheet.Row(set.name ?? "", count == 1 ? "1 weapon" : count + " weapons", y);
                }
            }
            sheet.Finish(y);
        }

        /// <summary>"Elite, Russia"; only what is known.</summary>
        private static string ClassOf(AircraftTags tags)
        {
            string tier = tags.Tier >= 0 ? AircraftTags.TierLabels[tags.Tier] : "", nation = tags.Nation >= 0 ? AircraftTags.Nations[tags.Nation] : "";
            if (tier.Length > 0) tier = tier.Substring(0, 1) + tier.Substring(1).ToLowerInvariant();
            return tier.Length > 0 && nation.Length > 0 ? $"{tier}, {nation}" : tier + nation;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The aircraft page's list (ListPanel): every aircraft the game's encyclopedia has, in the hangar's groups, one row
    /// for each family of variants, which opens to its versions. The search also finds a nation, a mod or its author.
    /// </summary>
    internal static partial class EncyclopediaAircraft
    {
        private class Craft : ListEntry
        {
            public AircraftDefinition def;
            public int index; // in the game's browse list
            public AircraftFacts facts;
            public Sprite icon;
        }

        private static readonly string[] Orders = { "rank", "price", "name" };
        private static readonly Dictionary<AircraftDefinition, Craft> crafts = new Dictionary<AircraftDefinition, Craft>();
        private static readonly ListFilter filter = new ListFilter(); // for the visit
        private static int rosterFor = -1; // the length of the game's list it was read from
        private static ListPanel list;

        private static void BuildRoster(Transform t) =>
            list = new ListPanel(t, "Search name, nation, mod or author", true, Look, e => Pick((Craft)e));

        /// <summary>The encyclopedia was opened: it lists everything again.</summary>
        internal static void StartVisit() => ListPanel.StartVisit(list, filter);

        private static Craft CraftOf(AircraftDefinition def) =>
            // shown by the game although the list leaves it out (a variant switched off in its mod's settings)
            crafts.TryGetValue(def, out Craft c) ? c : Read(def, -1);

        private static Craft Read(AircraftDefinition def, int index)
        {
            var c = new Craft
            {
                def = def, index = index, tags = ModCompat.ModpackBalance.TagsOf(def.jsonKey), facts = ModCompat.ModpackBalance.FactsOf(def.jsonKey),
                icon = Ui.LineIcon(def.mapIcon, onlyOnBlack: true), name = AircraftSorting.CodeOf(def), price = def.value,
                rank = def.aircraftParameters != null ? AircraftRanks.Group(def.aircraftParameters.rankRequired) : -1
            };
            c.strength = c.rank;
            c.words = new[] { def.code, def.unitName, c.tags.NationName, c.facts.Mod, c.facts.Author, ModCompat.ModpackBalance.FamilyOf(def.jsonKey).name };
            return c;
        }

        /// <summary>Reads the game's list, without the variants their mods switch off, and sorts it into families.</summary>
        private static void ReadCrafts()
        {
            crafts.Clear();
            IReadOnlyList<UnitDefinition> all = EncyclopediaScreen.BrowseList;
            var entries = new List<Craft>();
            for (int i = 0; i < all.Count; i++)
            {
                if (!(all[i] is AircraftDefinition def) || !EncyclopediaScreen.Browsable(def) || crafts.ContainsKey(def)
                    || !ModCompat.VariantSwitches.Offered(def, null)) continue;
                entries.Add(crafts[def] = Read(def, i));
            }
            AircraftSorting.SetFamilies(entries, c => c.def);
            rosterFor = all.Count;
            list.Fill(entries, "aircraft", AircraftSorting.GroupNames, AircraftSorting.GroupNames, Orders, filter);
        }

        private static void Look(ListEntry e, ListLine line, ListLook look)
        {
            var c = (Craft)e;
            if (line.version)
            {
                look.name = c.name;
                look.more = AircraftSorting.VersionNote(c, c.def);
                look.note = UnitConverter.ValueReading(c.def.value);
                return;
            }
            look.icon = c.icon;
            AircraftSorting.NameRow(c, c.def, line.count, out look.name, out look.more);
            look.note = c.tags.Nation >= 0 ? AircraftTags.Nations[c.tags.Nation] : "";
        }
    }
}

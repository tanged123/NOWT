using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The unit page's list (ListPanel): the category's units under the headings of UnitGroups, each with its price. The
    /// versions of one ship or vehicle share a row (UnitFamilies). The search also finds a class, a mod or its author. Every category keeps its own filters for the visit.
    /// </summary>
    internal static partial class EncyclopediaUnits
    {
        private class Entry : ListEntry
        {
            public UnitDefinition def;
            public int index; // in the game's browse list
            public UnitKind kind;
            public UnitFacts facts;
            public MissileFigures missile; // null for anything else
        }

        private static readonly string[] Orders = { null, "price", "name" }, Nouns = { "aircraft", "vehicles", "ships", "buildings", "missiles" };
        private static readonly List<Entry> entries = new List<Entry>();
        private static readonly Dictionary<int, ListFilter> filters = new Dictionary<int, ListFilter>();
        private static int listFor = -1; // the length of the game's list it was read from
        private static ListPanel list;

        /// <summary>The encyclopedia was opened: every category lists everything again.</summary>
        internal static void StartVisit() => ListPanel.StartVisit(list, filters.Values.ToArray());

        private static string NameOf(UnitDefinition d) => string.IsNullOrEmpty(d.unitName) ? d.name : d.unitName.Replace("  ", " ");

        private static void ReadEntries(int cat)
        {
            category = cat;
            current = null;
            entries.Clear();
            IReadOnlyList<UnitDefinition> all = EncyclopediaScreen.BrowseList;
            listFor = all.Count;
            UnitGroup[] groups = cat == 1 ? UnitGroups.Vehicles : cat == 2 ? UnitGroups.Ships : cat == 3 ? UnitGroups.Buildings : UnitGroups.Missiles;
            for (int i = 0; i < all.Count; i++)
                if (EncyclopediaScreen.Browsable(all[i])) entries.Add(Read(all[i], i));
            UnitFamilies.Arrange(entries, e => ModCompat.ModpackBalance.FamilyOf(e.def.jsonKey));
            if (!filters.TryGetValue(cat, out ListFilter filter)) filters[cat] = filter = new ListFilter();
            list.Fill(entries, Nouns[cat], groups.Select(g => g.heading).ToArray(), groups.Select(g => g.filter).ToArray(), Orders, filter);
        }

        private static Entry Read(UnitDefinition d, int index)
        {
            Entry e = ReadFacts(d, index);
            e.name = NameOf(d);
            e.group = e.kind.group;
            e.words = new[] { d.unitName, d.code, e.kind.label, e.facts.Mod, e.facts.Author, ModCompat.ModpackBalance.FamilyOf(d.jsonKey).name };
            return e;
        }

        private static Entry ReadFacts(UnitDefinition d, int index)
        {
            var e = new Entry { def = d, index = index, price = d.value };
            if (d is MissileDefinition m)
            {
                e.missile = MissileFigures.Of(m);
                e.facts = ModCompat.ModpackBalance.WeaponFactsOf(e.missile.info != null ? e.missile.info.weaponName : null);
                if (!e.facts.Known) e.facts = ModCompat.ModpackBalance.WeaponFactsOf(d.unitName);
                e.kind = UnitGroups.Missile(e.missile.traits);
                if (e.missile.info != null) e.price = e.missile.info.costPerRound;
                return e;
            }
            e.facts = ModCompat.ModpackBalance.UnitFactsOf(d.jsonKey);
            if (d is AircraftDefinition) e.kind = UnitGroups.Ship("Submarine", null, null); // see EncyclopediaSubmarines
            else if (d is ShipDefinition s) e.kind = UnitGroups.Ship(e.facts.Kind, d.unitName, s.shipType.ToString());
            else if (d is BuildingDefinition b) e.kind = UnitGroups.Building(b.buildingType.ToString(), Armed(d));
            else e.kind = UnitGroups.Vehicle(e.facts.Kind, d.code, d is VehicleDefinition v ? v.vehicleType.ToString() : "");
            return e;
        }

        private static bool Armed(UnitDefinition d)
        {
            Unit unit = d.unitPrefab != null ? d.unitPrefab.GetComponent<Unit>() : null;
            return unit != null && unit.weaponStations != null && unit.weaponStations.Exists(s => s?.WeaponInfo != null && !s.Cargo);
        }

        private static void BuildList(Transform t) =>
            list = new ListPanel(t, "Search name, type, mod or author", false, Look, e => Pick((Entry)e));

        private static void Look(ListEntry e, ListLine line, ListLook look)
        {
            bool family = line.count > 1;
            look.name = family ? e.title : line.version ? e.version : e.name;
            look.more = family ? UnitFamilies.Count(line.count) : "";
            look.note = list.PriceOf(line);
        }
    }
}

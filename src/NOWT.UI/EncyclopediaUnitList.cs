using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;
using static NOWT.UI.Compact;
using static NOWT.UI.EncyclopediaKit;

namespace NOWT.UI
{
    /// <summary>
    /// The unit page's list: the category's units under the headings of UnitGroups, each a row with its name and price,
    /// two to a line. The search also finds a class, a mod or its author; the filters beside the list also sort it by name or by price.
    /// </summary>
    internal static partial class EncyclopediaUnits
    {
        private class Entry
        {
            public UnitDefinition def;
            public int index; // in the game's browse list
            public UnitKind kind;
            public UnitFacts facts;
            public float price; // millions
            public MissileFigures missile; // null for anything else
            public float y;    // where its row is in the list, or -1 when the list leaves it out
        }

        private const int Columns = 2;
        private const float RowGap = 4f, RowW = (ListW - (Columns - 1) * Gap) / Columns;
        private static readonly RosterSizes Sizes = new RosterSizes(HeadingH, RowH, RowGap);

        private static readonly List<Entry> entries = new List<Entry>();
        private static readonly List<Entry> listed = new List<Entry>(); // in the list's order, for previous / next
        private static UnitGroup[] groups = UnitGroups.Vehicles;
        private static int listFor = -1; // the length of the game's list it was read from
        private static int onlyGroup = -1;
        private static bool onlyModded, byPrice, dirty;
        private static string query = "";

        private static ListPanel list;
        private static H.SBtn allBtn, moddedBtn, sortBtn;
        private static readonly List<H.SBtn> groupBtns = new List<H.SBtn>();
        private static readonly List<Row> rows = new List<Row>();
        private static readonly List<Heading> headings = new List<Heading>();

        private static string NameOf(UnitDefinition d) => string.IsNullOrEmpty(d.unitName) ? d.name : d.unitName.Replace("  ", " ");

        private static void ReadEntries(int cat)
        {
            if (cat != category) { onlyGroup = -1; onlyModded = false; list.search.text = ""; }
            category = cat;
            current = null;
            entries.Clear();
            IReadOnlyList<UnitDefinition> all = EncyclopediaScreen.BrowseList;
            listFor = all.Count;
            groups = cat == 1 ? UnitGroups.Vehicles : cat == 2 ? UnitGroups.Ships : cat == 3 ? UnitGroups.Buildings : UnitGroups.Missiles;
            for (int i = 0; i < all.Count; i++)
                if (EncyclopediaScreen.Browsable(all[i])) entries.Add(Read(all[i], i));
            LayOutFilters();
            ToTop();
        }

        private static Entry Read(UnitDefinition d, int index)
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

        // ---------- build ----------

        private static void BuildList(Transform t)
        {
            list = new ListPanel(t, "Search name, type or mod", "Nothing matches");
            list.search.onValueChanged.AddListener(s => { query = (s ?? "").Trim(); ToTop(); });

            H.SBtn Make(string text, Action click) => list.filters.Button(text, () => { click(); ToTop(); });
            allBtn = Make("ALL", () => { onlyGroup = -1; onlyModded = false; list.search.text = ""; });
            int most = new[] { UnitGroups.Vehicles, UnitGroups.Ships, UnitGroups.Buildings, UnitGroups.Missiles }.Max(g => g.Length);
            for (int i = 0; i < most; i++)
            {
                int group = i;
                groupBtns.Add(Make("GROUP " + i, () => { onlyGroup = onlyGroup == group ? -1 : group; list.search.text = ""; }));
                headings.Add(new Heading(list.content, i, ListW));
            }
            moddedBtn = Make("MODDED ONLY", () => { onlyModded = !onlyModded; list.search.text = ""; });
            sortBtn = Make(SortText(true), () => byPrice = !byPrice);
        }

        private static string SortText(bool price) => price ? "SORTED BY PRICE" : "SORTED BY NAME";

        private static void ToTop()
        {
            dirty = true;
            list.ToTop();
        }

        /// <summary>The groups that have units, then modded only and the order.</summary>
        private static void LayOutFilters()
        {
            var inUse = new List<H.SBtn> { allBtn };
            for (int i = 0; i < groupBtns.Count; i++)
            {
                bool use = i < groups.Length && entries.Exists(e => e.kind.group == i);
                groupBtns[i].rt.gameObject.SetActive(use);
                if (!use) continue;
                groupBtns[i].label.text = groups[i].filter;
                inUse.Add(groupBtns[i]);
            }
            bool modded = entries.Exists(e => e.facts.Modded);
            moddedBtn.rt.gameObject.SetActive(modded);
            sortBtn.label.text = SortText(true); // the longer text, for its width
            list.filters.LayOut(inUse, modded ? new List<H.SBtn> { moddedBtn, sortBtn } : new List<H.SBtn> { sortBtn });
        }

        // ---------- draw ----------

        private static bool Passes(Entry e) => query.Length > 0
            ? e.facts.Matches(query, e.def.unitName, e.def.code, e.kind.label)
            : (onlyGroup < 0 || e.kind.group == onlyGroup) && (!onlyModded || e.facts.Modded);

        /// <summary>Places the headings and rows; only when what is listed or its order has changed.</summary>
        private static void LayOutList()
        {
            dirty = false;
            listed.Clear();
            foreach (Entry e in entries) e.y = -1f;
            IEnumerable<Entry> passing = entries.Where(Passes).OrderBy(e => e.kind.group);
            listed.AddRange((byPrice ? ((IOrderedEnumerable<Entry>)passing).ThenBy(e => e.price) : (IOrderedEnumerable<Entry>)passing)
                .ThenBy(e => NameOf(e.def), StringComparer.OrdinalIgnoreCase));
            var tiles = new int[groups.Length];
            foreach (Entry e in listed) tiles[e.kind.group]++;
            var tops = new float[groups.Length];
            list.Fit(RosterLayout.Place(tiles, Columns, Sizes, tops));

            for (int g = 0; g < headings.Count; g++)
            {
                Heading h = headings[g];
                bool any = g < groups.Length && tiles[g] > 0;
                h.rt.gameObject.SetActive(any);
                if (!any) continue;
                h.y = tops[g];
                h.rt.anchoredPosition = new Vector2(0f, -h.y);
                h.Set(groups[g].heading, tiles[g]);
            }

            var at = new int[groups.Length];
            for (int i = 0; i < listed.Count; i++)
            {
                Entry e = listed[i];
                int n = at[e.kind.group]++;
                e.y = tops[e.kind.group] + HeadingH + n / Columns * (RowH + RowGap);
                if (i >= rows.Count) rows.Add(new Row(i));
                rows[i].rt.anchoredPosition = new Vector2(n % Columns * (RowW + Gap), -e.y);
                rows[i].Set(e);
            }
            for (int i = 0; i < rows.Count; i++) rows[i].rt.gameObject.SetActive(i < listed.Count);
        }

        private static void DrawList()
        {
            if (dirty) LayOutList();
            foreach (Heading h in headings)
                if (h.rt.gameObject.activeSelf) H.Fade(h.group, list.Whole(h.y, h.y + HeadingH + RowH)); // not without its first row
            for (int i = 0; i < listed.Count; i++)
                rows[i].Paint(listed[i] == current, list.Whole(listed[i].y, listed[i].y + RowH));

            bool awake = query.Length == 0;
            list.filters.Paint(awake && (onlyGroup >= 0 || onlyModded));
            if (!list.filters.Open) return;
            Filters.Paint(allBtn, awake && onlyGroup < 0 && !onlyModded);
            for (int i = 0; i < groups.Length; i++) Filters.Paint(groupBtns[i], awake && onlyGroup == i);
            Filters.Paint(moddedBtn, awake && onlyModded);
            Filters.Paint(sortBtn, false);
            Ui.SetText(sortBtn.label, SortText(byPrice));
        }

        /// <summary>Scrolls just far enough to show the unit's row, with the heading over it.</summary>
        private static void ScrollTo(Entry e)
        {
            if (dirty) LayOutList();
            if (e.y < 0f) return;
            list.Show(e.y - HeadingH, e.y + RowH);
        }

        private class Row
        {
            public readonly RectTransform rt;
            private readonly CanvasGroup group;
            private readonly Image bg, bar;
            private readonly TextMeshProUGUI name, price;
            private readonly Hit hit;
            private Entry entry;
            private const float Smallest = 23f;

            public Row(int n)
            {
                bg = MenuKit.Box(list.content, "Row" + n, 0, 0, RowW, RowH, Color.clear);
                rt = bg.rectTransform;
                group = rt.gameObject.AddComponent<CanvasGroup>();
                hit = MenuKit.Hit(bg, () => Pick(entry));
                bar = MenuKit.Box(rt, "Bar", 0, 0, 6, RowH, Color.clear);
                MenuKit.Box(rt, "Line", 0, RowH - 2f, RowW, 2f, S.Line);
                price = S.Label(rt, "Price", Fc.Text, 25, S.Dim, RowW - 130f, 0, 124f, RowH, 0f, TextAlignmentOptions.MidlineRight);
                name = H.Cut(rt, "Name", Fc.TextMedium, Reading, S.Body, 14, 0, 10f, RowH);
                H.ShrinkToFit(name, Smallest);
            }

            public void Set(Entry e)
            {
                if (entry == e) return;
                entry = e;
                price.text = UnitConverter.ValueReading(e.price);
                name.text = MissionsScreen.Esc(NameOf(e.def));
                float room = RowW - 14f - 6f, beside = room - 12f - S.Width(price);
                bool both = S.Width(name) * Smallest / Reading <= beside; // a long name matters more here; the facts have the price too
                price.enabled = both;
                name.rectTransform.sizeDelta = new Vector2(both ? beside : room, RowH);
            }

            public void Paint(bool on, bool whole)
            {
                H.Fade(group, whole);
                bg.color = on ? MenuKit.A(S.Gold, 0.16f) : hit.hover ? S.Hover : Color.clear;
                bar.color = on ? S.Gold : Color.clear;
                name.color = on ? S.Gold : hit.hover ? S.White : S.Body;
            }
        }
    }
}

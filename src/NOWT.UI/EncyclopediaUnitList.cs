using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;
using static NOWT.UI.EncyclopediaKit;

namespace NOWT.UI
{
    /// <summary>
    /// The unit page's list: the category's units under the headings of UnitGroups, each a row with its name and price,
    /// two or more to a line. The search also finds a class, a mod or its author; a button sorts by name or by price.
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

        private const float RowH = 44f, RowGap = 4f, HeadingH = 40f, LineGap = 8f;
        private static readonly RosterSizes Sizes = new RosterSizes(HeadingH, RowH, RowGap);
        private static int Columns => WideLayout.Columns(ListW, 290f, LineGap, 2);
        private static float RowW => (ListW - (Columns - 1) * LineGap) / Columns;

        private static readonly List<Entry> entries = new List<Entry>();
        private static readonly List<Entry> listed = new List<Entry>(); // in the list's order, for previous / next
        private static UnitGroup[] groups = UnitGroups.Vehicles;
        private static int listFor = -1; // the length of the game's list it was read from
        private static int onlyGroup = -1;
        private static bool onlyModded, byPrice, dirty;
        private static string query = "";

        private static TMP_InputField search;
        private static ScrollRect scroll;
        private static RectTransform content;
        private static TextMeshProUGUI noMatch;
        private static H.SBtn allBtn, moddedBtn, sortBtn;
        private static readonly List<H.SBtn> groupBtns = new List<H.SBtn>();
        private static readonly List<Row> rows = new List<Row>();
        private class Heading { public RectTransform rt, rule; public CanvasGroup group; public TextMeshProUGUI name, count; public float y; }
        private static readonly List<Heading> headings = new List<Heading>();

        private static string NameOf(UnitDefinition d) => string.IsNullOrEmpty(d.unitName) ? d.name : d.unitName.Replace("  ", " ");

        private static void ReadEntries(int cat)
        {
            if (cat != category) { onlyGroup = -1; onlyModded = false; search.text = ""; }
            category = cat;
            current = null;
            entries.Clear();
            IReadOnlyList<UnitDefinition> list = EncyclopediaScreen.BrowseList;
            listFor = list.Count;
            groups = cat == 1 ? UnitGroups.Vehicles : cat == 2 ? UnitGroups.Ships : cat == 3 ? UnitGroups.Buildings : UnitGroups.Missiles;
            for (int i = 0; i < list.Count; i++)
                if (EncyclopediaScreen.Browsable(list[i])) entries.Add(Read(list[i], i));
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
            MenuKit.Box(t, "ListBack", Pad - 16f, BodyY - 12f, ListW + 32f, BodyB - BodyY + 14f, S.BoxBg).raycastTarget = true;
            search = H.SearchField(t, "Search", Pad, BodyY, ListW, SearchH, "Search name, type, mod or author", 23f);
            search.onValueChanged.AddListener(s => { query = (s ?? "").Trim(); ToTop(); });

            allBtn = FilterButton(t, "ALL", () => { onlyGroup = -1; onlyModded = false; search.text = ""; });
            int most = new[] { UnitGroups.Vehicles, UnitGroups.Ships, UnitGroups.Buildings, UnitGroups.Missiles }.Max(g => g.Length);
            for (int i = 0; i < most; i++)
            {
                int group = i;
                groupBtns.Add(FilterButton(t, "GROUP " + i, () => { onlyGroup = onlyGroup == group ? -1 : group; search.text = ""; }));
            }
            moddedBtn = FilterButton(t, "MODDED ONLY", () => { onlyModded = !onlyModded; search.text = ""; });
            sortBtn = FilterButton(t, "SORTED BY PRICE", () => byPrice = !byPrice); // the longer text, for its width

            scroll = H.Scroller(t, "Units", Pad, BodyY, ListW + 14f, 100f, out content);
            for (int g = 0; g < most; g++)
            {
                RectTransform rt = MenuKit.TL(content, "Head" + g, 0, 0, ListW, HeadingH);
                headings.Add(new Heading
                {
                    rt = rt,
                    group = rt.gameObject.AddComponent<CanvasGroup>(),
                    name = S.Label(rt, "T", Fc.Wide, 14, S.Gold, 2, 8, 500, 26, 0.1f),
                    count = S.Label(rt, "N", Fc.TextBold, 18, S.Body, 0, 8, 50, 26),
                    rule = MenuKit.Box(rt, "Rule", 0, 21f, 10f, 2f, S.Line).rectTransform
                });
            }
            noMatch = S.Label(t, "NoMatch", Fc.Text, 24, S.Dim, Pad, 480, ListW, 60, 0f, TextAlignmentOptions.Center);
            noMatch.text = "Nothing matches";
        }

        private static H.SBtn FilterButton(Transform t, string text, Action click) =>
            H.MakeBtn(t, "Filter " + text, Pad, 0, FilterH, text, false, () => { click(); ToTop(); }, 10f, 12.5f, 0.06f);

        private static void ToTop()
        {
            dirty = true;
            scroll.StopMovement();
            content.anchoredPosition = Vector2.zero;
        }

        /// <summary>The groups that have units, then modded only and the order, in as many rows as they need.</summary>
        private static void LayOutFilters()
        {
            float y = BodyY + SearchH + 8f;
            var row = new List<H.SBtn>();
            float used = 0f;
            void Flush()
            {
                if (row.Count == 0) return;
                foreach (H.SBtn b in row) b.rt.anchoredPosition = new Vector2(Pad, -y);
                H.SpreadFilters(row, Pad, ListW, null);
                y += FilterH + 8f;
                row.Clear();
                used = 0f;
            }
            void Add(H.SBtn b, bool use, string text = null)
            {
                b.rt.gameObject.SetActive(use);
                if (!use) return;
                if (text != null) b.label.text = text;
                b.label.fontSize = 14f; // what SpreadFilters starts from
                float w = S.Width(b.label) + 32f;
                if (used + w > ListW) Flush();
                row.Add(b);
                used += w;
            }
            Add(allBtn, true);
            for (int i = 0; i < groupBtns.Count; i++)
                Add(groupBtns[i], i < groups.Length && entries.Exists(e => e.kind.group == i), i < groups.Length ? groups[i].filter : null);
            Flush();
            Add(moddedBtn, entries.Exists(e => e.facts.Modded));
            Add(sortBtn, true, "SORTED BY PRICE");
            Flush();
            y += 4f;
            float h = BodyB - y;
            MenuKit.Move(scroll.viewport, Pad, y, ListW + 14f, h);
            MenuKit.Move((RectTransform)scroll.verticalScrollbar.transform, Pad + ListW + 6f, y, 6f, h);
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
            int columns = Columns;
            float height = RosterLayout.Place(tiles, columns, Sizes, tops), step = RowW + LineGap;

            for (int g = 0; g < headings.Count; g++)
            {
                Heading h = headings[g];
                bool any = g < groups.Length && tiles[g] > 0;
                h.rt.gameObject.SetActive(any);
                if (!any) continue;
                h.y = tops[g];
                h.rt.anchoredPosition = new Vector2(0f, -h.y);
                h.name.text = groups[g].heading;
                h.count.text = tiles[g].ToString();
                float x = 2f + S.Width(h.name) + 12f;
                h.count.rectTransform.anchoredPosition = new Vector2(x, h.count.rectTransform.anchoredPosition.y);
                x += S.Width(h.count) + 14f;
                h.rule.anchoredPosition = new Vector2(x, h.rule.anchoredPosition.y);
                h.rule.sizeDelta = new Vector2(Mathf.Max(0f, ListW - x), 2f);
            }

            var at = new int[groups.Length];
            for (int i = 0; i < listed.Count; i++)
            {
                Entry e = listed[i];
                int n = at[e.kind.group]++;
                e.y = tops[e.kind.group] + HeadingH + n / columns * (RowH + RowGap);
                if (i >= rows.Count) rows.Add(new Row(i));
                rows[i].rt.anchoredPosition = new Vector2(n % columns * step, -e.y);
                rows[i].Set(e);
            }
            for (int i = 0; i < rows.Count; i++) rows[i].rt.gameObject.SetActive(i < listed.Count);
            content.sizeDelta = new Vector2(ListW + 14f, height);
            noMatch.gameObject.SetActive(listed.Count == 0);
        }

        private static void DrawList()
        {
            if (dirty) LayOutList();
            float from = content.anchoredPosition.y, shownH = scroll.viewport.sizeDelta.y;
            foreach (Heading h in headings)
                if (h.rt.gameObject.activeSelf) H.Fade(h.group, RosterLayout.Whole(h.y, h.y + HeadingH + RowH, from, shownH)); // not without its first row
            for (int i = 0; i < listed.Count; i++)
                rows[i].Paint(listed[i] == current, RosterLayout.Whole(listed[i].y, listed[i].y + RowH, from, shownH));

            bool awake = query.Length == 0;
            void Draw(H.SBtn b, bool on)
            {
                H.Paint(b, true);
                b.neon.SetGold(on);
                b.label.color = on ? S.Gold : b.hit.hover ? S.White : S.Body;
            }
            Draw(allBtn, awake && onlyGroup < 0 && !onlyModded);
            for (int i = 0; i < groups.Length; i++) Draw(groupBtns[i], awake && onlyGroup == i);
            Draw(moddedBtn, awake && onlyModded);
            Draw(sortBtn, false);
            Ui.SetText(sortBtn.label, byPrice ? "SORTED BY PRICE" : "SORTED BY NAME");
        }

        /// <summary>Scrolls just far enough to show the unit's row, with the heading over it.</summary>
        private static void ScrollTo(Entry e)
        {
            if (dirty) LayOutList();
            if (e.y < 0f) return;
            float shownH = scroll.viewport.sizeDelta.y, most = Mathf.Max(0f, content.sizeDelta.y - shownH), from = content.anchoredPosition.y;
            float to = Mathf.Clamp(Mathf.Clamp(from, e.y + RowH - shownH, Mathf.Max(0f, e.y - HeadingH)), 0f, most);
            if (to == from) return;
            scroll.StopMovement();
            content.anchoredPosition = new Vector2(0f, to);
        }

        private class Row
        {
            public readonly RectTransform rt;
            private readonly CanvasGroup group;
            private readonly Image bg, bar;
            private readonly TextMeshProUGUI name, price;
            private readonly Hit hit;
            private Entry entry;

            public Row(int n)
            {
                bg = MenuKit.Box(content, "Row" + n, 0, 0, RowW, RowH, Color.clear);
                rt = bg.rectTransform;
                group = rt.gameObject.AddComponent<CanvasGroup>();
                hit = MenuKit.Hit(bg, () => Pick(entry));
                bar = MenuKit.Box(rt, "Bar", 0, 0, 4, RowH, Color.clear);
                MenuKit.Box(rt, "Line", 0, RowH - 1f, RowW, 1f, S.Line);
                price = S.Label(rt, "Price", Fc.Text, 18, S.Dim, RowW - 110f, 0, 100f, RowH, 0f, TextAlignmentOptions.MidlineRight);
                name = H.Cut(rt, "Name", Fc.TextMedium, 21, S.Body, 14, 0, 10f, RowH);
                H.ShrinkToFit(name, 16f);
            }

            public void Set(Entry e)
            {
                if (entry == e) return;
                entry = e;
                price.text = UnitConverter.ValueReading(e.price);
                name.rectTransform.sizeDelta = new Vector2(RowW - 14f - 10f - 12f - S.Width(price), RowH);
                name.text = MissionsScreen.Esc(NameOf(e.def));
            }

            public void Paint(bool on, bool whole)
            {
                H.Fade(group, whole);
                bg.color = on ? MenuKit.A(S.Gold, 0.16f) : hit.hover ? H.HoverFill : Color.clear;
                bar.color = on ? S.Gold : Color.clear;
                name.color = on ? S.Gold : hit.hover ? S.White : S.Body;
            }
        }
    }
}

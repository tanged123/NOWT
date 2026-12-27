using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using Kind = NOWT.ListFilter.Kind;
using S = NOWT.UI.SortieKit;
using static NOWT.UI.Compact;

namespace NOWT.UI
{
    /// <summary>What a line of a ListPanel shows about its unit. The page fills it; null leaves a part out.</summary>
    internal sealed class ListLook
    {
        public Sprite icon;
        /// <summary>The name, and what may be cut when there is no room: the rest of it, dimmer.</summary>
        public string name, rest;
        /// <summary>At the right: a gold mark (what the player owns), a figure, a short word.</summary>
        public string badge, figure, word;
        public Color figureColor, wordColor;
        /// <summary>How many of the tier's bars are lit, -1 for no bars.</summary>
        public int bars;
        public bool faint;

        public void Reset()
        {
            icon = null;
            name = rest = badge = figure = word = null;
            figureColor = wordColor = S.Dim;
            bars = -1;
            faint = false;
        }
    }

    /// <summary>
    /// The list of units at the left of the encyclopedia's pages and of the hangar's first step. A search over it, every
    /// filter beside it in a column (group, tier or rank, nation, origin), always in view and one click each, and one line
    /// for each unit. What the lines are is ListPlan's; what they say is the page's (ListLook).
    /// </summary>
    internal sealed class ListPanel
    {
        public const float PanelW = 912f, ListW = PanelW - RailW - 2f * Pad;
        private const float RailW = 292f, RailIn = RailW - 2f * Pad, ListX = RailW + Pad, TopY = Pad + ButtonH + Gap, HeadH = 48f;
        /// <summary>The lowest the panel reaches: over the strip in the corner.</summary>
        private const float PanelBottom = FootY - Edge - PanelY - Pad;

        public readonly TMP_InputField search;
        private readonly RectTransform rt, content, rule;
        private readonly ScrollRect scroll;
        private readonly TextMeshProUGUI count, noMatch;
        private readonly Chip sort;
        private readonly bool byRank;
        private readonly Action<ListEntry, ListLine, ListLook> look;
        private readonly Action<ListEntry> pick;
        private readonly ListLook data = new ListLook();

        private readonly List<GroupRow> groupRows = new List<GroupRow>();
        private readonly List<TextMeshProUGUI> captions = new List<TextMeshProUGUI>();
        private readonly List<Chip> chips = new List<Chip>(), active = new List<Chip>();
        private readonly List<Row> rows = new List<Row>();
        private readonly List<Heading> headings = new List<Heading>();

        private IReadOnlyList<ListEntry> all = Array.Empty<ListEntry>();
        private string noun = "units";
        private string[] groups = Array.Empty<string>(), shortNames = Array.Empty<string>();
        private string[] orders;
        private ListEntry current;
        private int openGroup = -1;
        private bool dirty = true, showCurrent;
        private float railBottom;

        public ListFilter Filter { get; private set; } = new ListFilter();
        public ListOrder Order { get; private set; }
        /// <summary>Everything the filter lets through, in the list's order, for previous and next.</summary>
        public IReadOnlyList<ListEntry> Listed { get; private set; } = Array.Empty<ListEntry>();

        /// <param name="byRank">Ranks instead of tiers in the column.</param>
        /// <param name="look">Says what a line shows about its unit.</param>
        public ListPanel(Transform t, string placeholder, bool byRank, Action<ListEntry, ListLine, ListLook> look, Action<ListEntry> pick)
        {
            this.byRank = byRank;
            this.look = look;
            this.pick = pick;
            rt = Panel(t, "List", Edge, PanelY, PanelW, 200f);
            search = H.SearchField(rt, "Search", Pad, Pad, PanelW - 2f * Pad, ButtonH, placeholder, 28f, clear: true);
            search.onValueChanged.AddListener(s => { Filter.Search(s); Changed(); });
            rule = MenuKit.Box(rt, "Rule", RailW, TopY, 2f, 10f, S.Line).rectTransform;
            count = S.Label(rt, "Count", Fc.Text, 28, S.Body, ListX, TopY, 280f, HeadH);
            sort = new Chip(rt, "Sort", NextOrder);
            scroll = Scroller(rt, "Rows", ListX, TopY + HeadH + Gap, ListW, 100f, out content);
            noMatch = S.Label(rt, "NoMatch", Fc.Text, Reading, S.Dim, ListX, 0, ListW, RowH);
        }

        // ---------- what it lists ----------

        /// <summary>
        /// Other units, or other facts about them. The entries of a family come together, the original first.
        /// </summary>
        /// <param name="noun">What the units are called together: "aircraft".</param>
        /// <param name="groupNames">The headings of the groups, in their order; and the shorter names for the column.</param>
        /// <param name="orderNames">What the ways to sort are called: strength (null if it means nothing here), price, name.</param>
        /// <param name="keep">The filter these units had last time.</param>
        public void Fill(IReadOnlyList<ListEntry> entries, string noun, string[] groupNames, string[] shortGroupNames, string[] orderNames, ListFilter keep)
        {
            all = entries;
            groups = groupNames;
            shortNames = shortGroupNames;
            this.noun = noun;
            noMatch.text = $"No {noun} match";
            orders = orderNames;
            if (orders[(int)Order] == null) Order = ListOrder.Name;
            if (Filter != keep)
            {
                Filter = keep;
                search.SetTextWithoutNotify(keep.Query);
                search.onValueChanged.Invoke(keep.Query); // for the field's ✕
                scroll.StopMovement();
                content.anchoredPosition = Vector2.zero;
            }
            LayOutRail();
            dirty = true;
        }

        /// <summary>The unit on show: its line is gold, and its group opens.</summary>
        public void SetCurrent(ListEntry e)
        {
            if (e == current) return;
            current = e;
            if (e != null) openGroup = e.group;
            showCurrent = true;
            dirty = true;
        }

        private void Changed()
        {
            dirty = true;
            scroll.StopMovement();
            content.anchoredPosition = Vector2.zero;
        }

        private void NextOrder()
        {
            int n = (int)Order;
            do n = (n + 1) % orders.Length; while (orders[n] == null);
            Order = (ListOrder)n;
            Changed();
        }

        // ---------- the column of filters ----------

        private sealed class GroupRow
        {
            public RectTransform rt;
            public Image bg, bar;
            public TextMeshProUGUI name, count;
            public Hit hit;
            public int number;
        }

        private GroupRow MakeGroupRow(int group)
        {
            var r = new GroupRow { bg = MenuKit.Box(rt, "Group" + group, 2f, 0, RailW - 2f, RailRowH, Color.clear) };
            r.rt = r.bg.rectTransform;
            r.bar = MenuKit.Box(r.rt, "Bar", 0, 0, 6f, RailRowH, S.Gold);
            r.count = S.Label(r.rt, "Count", Fc.Text, 28, S.Dim, RailW - 2f - Pad - 60f, 0, 60f, RailRowH, 0f, TextAlignmentOptions.MidlineRight);
            r.name = H.Cut(r.rt, "Name", Fc.Text, Reading, S.White, Pad, 0, RailW - 2f * Pad - 64f, RailRowH);
            H.ShrinkToFit(r.name, 22f);
            r.hit = MenuKit.Hit(r.bg, () => { Filter.ShowGroup(Filter.Group == group ? -1 : group); Changed(); });
            return r;
        }

        private const float RailRowH = 50f;

        /// <summary>The groups that have units, then the tiers or ranks, nations and origins that do.</summary>
        private void LayOutRail()
        {
            float y = TopY;
            var counts = ListPlan.GroupCounts(all, new ListFilter(), groups.Length);
            for (int i = 0; i <= Mathf.Max(groups.Length, groupRows.Count - 1); i++)
            {
                if (i >= groupRows.Count) groupRows.Add(MakeGroupRow(i - 1)); // the first is all of them
                GroupRow r = groupRows[i];
                bool use = i == 0 || (i <= groups.Length && counts[i - 1] > 0);
                r.rt.gameObject.SetActive(use);
                if (!use) continue;
                r.name.text = i == 0 ? "All" : ListPlan.Plain(shortNames[i - 1]);
                r.rt.anchoredPosition = new Vector2(2f, -y);
                y += RailRowH;
            }

            int block = 0, chip = 0;
            void Block(string title, Kind kind, int columns, IEnumerable<int> values)
            {
                List<int> used = values.Where(v => all.Any(e => ListFilter.Value(e, kind) == v)).ToList();
                if (used.Count == 0) return;
                y += Gap;
                if (title != null)
                {
                    if (block >= captions.Count) captions.Add(S.Label(rt, "Caption", Fc.Wide, Caption, S.Dim, Pad, 0, RailIn, 30f, 0.05f));
                    captions[block].gameObject.SetActive(true);
                    captions[block].text = title;
                    captions[block++].rectTransform.anchoredPosition = new Vector2(Pad, -y);
                    y += 34f;
                }
                float w = (RailIn - (columns - 1) * TileGap) / columns;
                while (chips.Count < chip + used.Count) chips.Add(new Chip(rt, "Filter", null));
                // one size for all of them, the longest word's
                float size = Chip.Size;
                for (int i = 0; i < used.Count; i++) size = Mathf.Min(size, chips[chip + i].SizeFor(NameOf(kind, used[i]), w));
                for (int i = 0; i < used.Count; i++)
                {
                    Chip c = chips[chip++];
                    int value = used[i];
                    c.kind = kind;
                    c.value = value;
                    c.click = () => { Filter.Toggle(kind, value); Changed(); };
                    c.Set(NameOf(kind, value), Pad + i % columns * (w + TileGap), y + i / columns * (ChipH + TileGap), w, size);
                }
                y += (used.Count + columns - 1) / columns * (ChipH + TileGap) - TileGap;
            }
            if (byRank) Block("RANK", Kind.Rank, 4, Enumerable.Range(0, AircraftRanks.Count));
            else Block("CLASS", Kind.Tier, 2, Enumerable.Range(0, AircraftTags.Tiers.Length));
            Block("NATION", Kind.Nation, 3, Enumerable.Range(0, AircraftTags.Nations.Length));
            Block(null, Kind.Rebalanced, 1, new[] { 1 });
            Block(null, Kind.Modded, 1, new[] { 1 });
            for (; block < captions.Count; block++) captions[block].gameObject.SetActive(false);
            for (; chip < chips.Count; chip++) chips[chip].Hide();
            railBottom = y;
        }

        private static string NameOf(Kind kind, int value)
        {
            switch (kind)
            {
                case Kind.Rank: return value.ToString();
                case Kind.Tier: return AircraftTags.Tiers[value];
                case Kind.Nation: return AircraftTags.NationCodes[value];
                case Kind.Rebalanced: return "Rebalanced";
                default: return "Modded only";
            }
        }

        private void PaintRail()
        {
            for (int i = 0; i <= groups.Length && i < groupRows.Count; i++)
            {
                GroupRow r = groupRows[i];
                bool on = Filter.Group == i - 1;
                r.bg.color = on ? MenuKit.A(S.Gold, 0.16f) : r.hit.hover ? S.Hover : Color.clear;
                r.bar.enabled = on;
                r.name.color = on ? S.Gold : r.number == 0 ? S.Faint : S.White;
                r.count.color = on ? S.Gold : r.number == 0 ? S.Faint : S.Dim;
            }
            foreach (Chip c in chips) c.Paint(c.Shown && Filter.Has(c.kind, c.value));
            foreach (Chip c in active) c.Paint(true);
            sort.Paint(false);
        }

        // ---------- the list ----------

        /// <summary>Lays the list out when something changed, and draws it for this frame.</summary>
        /// <param name="live">What the lines say may have changed: asks the page again.</param>
        public void Draw(bool live = false)
        {
            bool again = dirty;
            if (dirty) LayOut();
            foreach (Heading h in headings)
                if (h.line.open || h.rt.gameObject.activeSelf) h.Paint(Whole(h.y, h.y + (h.line.open ? HeadingRowH + RowPitch : HeadingRowH)), !Filter.Any);
            foreach (Row r in rows)
            {
                if (!r.rt.gameObject.activeSelf) continue;
                if (again || live)
                {
                    data.Reset();
                    look(r.line.entry, r.line, data);
                    r.Set(data);
                }
                r.Paint(r.line.entry == current, Whole(r.y, r.y + RowH));
            }
            PaintRail();
        }

        private const float RowPitch = RowH + 2f, HeadingRowH = 54f;

        private void LayOut()
        {
            dirty = false;
            Listed = ListPlan.Listed(all, Filter, Order);
            List<ListLine> lines = ListPlan.Lines(Listed, Filter, openGroup, current);

            int[] counts = ListPlan.GroupCounts(all, Filter, groups.Length);
            int found = 0;
            foreach (int n in counts) found += n;
            for (int i = 0; i <= groups.Length; i++)
            {
                groupRows[i].number = i == 0 ? found : counts[i - 1];
                groupRows[i].count.text = groupRows[i].number.ToString();
            }
            foreach (Chip c in chips)
                if (c.Shown) c.none = !all.Any(e => ListFilter.Value(e, c.kind) == c.value && Filter.Passes(e, c.kind));

            count.text = $"{(Filter.Group < 0 ? found : counts[Filter.Group])} {noun}";
            float sortW = sort.WidthFor("Sort: " + orders[(int)Order]);
            sort.Set("Sort: " + orders[(int)Order], ListX + ListW - sortW, TopY, sortW);
            float top = LayOutActive(TopY + HeadH + Gap);

            float y = 0f, currentTop = -1f;
            int head = 0, row = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                ListLine line = lines[i];
                if (line.entry == null)
                {
                    if (head >= headings.Count) headings.Add(new Heading(this));
                    if (y > 0f && (line.open || lines[i - 1].entry != null)) y += Gap;
                    headings[head++].Place(line, groups[line.group], y);
                    y += HeadingRowH;
                    continue;
                }
                if (row >= rows.Count) rows.Add(new Row(this));
                rows[row++].Place(line, y);
                if (line.entry == current) currentTop = y;
                y += RowPitch;
            }
            for (; head < headings.Count; head++) headings[head].Hide();
            for (; row < rows.Count; row++) rows[row].rt.gameObject.SetActive(false);

            // as tall as the longer of the two, down to the strip at most: then the list scrolls
            bool any = lines.Count > 0;
            noMatch.gameObject.SetActive(!any);
            noMatch.rectTransform.anchoredPosition = new Vector2(ListX, -top);
            content.sizeDelta = new Vector2(ListW, y);
            float shown = PanelFit.Height(y, PanelBottom - top);
            MoveScroller(scroll, ListX, top, ListW, shown);
            float bottom = Mathf.Max(railBottom, top + (any ? shown : RowH));
            rt.sizeDelta = new Vector2(PanelW, bottom + Pad);
            rule.sizeDelta = new Vector2(2f, bottom - TopY);
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(content.anchoredPosition.y, 0f, Mathf.Max(0f, y - shown)));
            if (showCurrent && currentTop >= 0f) Show(currentTop - HeadingRowH, currentTop + RowH); // with a heading right over it
            showCurrent = false;
        }

        /// <summary>What is filtered, each with a ✕ to drop it, in as many lines as it takes. Returns where the list starts.</summary>
        private float LayOutActive(float y)
        {
            var on = new List<(string text, Action drop)>();
            if (Filter.Group >= 0) on.Add((ListPlan.Plain(shortNames[Filter.Group]), () => Filter.ShowGroup(-1)));
            foreach (Kind kind in new[] { Kind.Rank, Kind.Tier, Kind.Nation, Kind.Rebalanced, Kind.Modded })
                foreach (int v in Filter.Chosen(kind))
                    on.Add((kind == Kind.Rank ? "Rank " + v : kind == Kind.Nation ? AircraftTags.Nations[v] : NameOf(kind, v), () => Filter.Toggle(kind, v)));
            if (Filter.Searching) on.Add(("“" + Filter.Query + "”", () => search.text = ""));
            if (on.Count > 1) on.Add(("Clear all", () => { Filter.Clear(); search.text = ""; }));

            while (active.Count < on.Count) active.Add(new Chip(rt, "Active", null, cross: true));
            var widths = new List<float>();
            for (int i = 0; i < on.Count; i++) widths.Add(Mathf.Min(ListW, active[i].WidthFor(MissionsScreen.Esc(on[i].text))));
            int at = 0;
            foreach (int n in PanelFit.Lines(widths, TileGap, ListW))
            {
                float x = ListX;
                for (int k = 0; k < n; k++, at++)
                {
                    Action drop = on[at].drop;
                    active[at].click = () => { drop(); Changed(); };
                    active[at].Set(MissionsScreen.Esc(on[at].text), x, y, widths[at]);
                    x += widths[at] + TileGap;
                }
                y += ChipH + TileGap;
            }
            for (int i = on.Count; i < active.Count; i++) active[i].Hide();
            return on.Count > 0 ? y - TileGap + Gap : y;
        }

        private bool Whole(float top, float bottom) => ListPlan.Whole(top, bottom, content.anchoredPosition.y, scroll.viewport.sizeDelta.y);

        /// <summary>Scrolls just far enough to show what lies from top to bottom.</summary>
        private void Show(float top, float bottom)
        {
            float room = scroll.viewport.sizeDelta.y, most = Mathf.Max(0f, content.sizeDelta.y - room), from = content.anchoredPosition.y;
            float to = Mathf.Clamp(Mathf.Clamp(from, bottom - room, Mathf.Max(0f, top)), 0f, most);
            if (to == from) return;
            scroll.StopMovement();
            content.anchoredPosition = new Vector2(0f, to);
        }

        // ---------- its parts ----------

        /// <summary>A small button whose text always fits: the filters, what is filtered (with a ✕) and the order.</summary>
        private sealed class Chip
        {
            private const float Side = 14f, CrossW = 26f, Tight = 9f;
            public const float Size = 27f;
            public Kind kind;
            public int value;
            /// <summary>Choosing it would leave nothing: faint.</summary>
            public bool none;
            public Action click;
            public bool Shown => rt.gameObject.activeSelf;
            private readonly RectTransform rt, x;
            private readonly Neon neon;
            private readonly Hit hit;
            private readonly TextMeshProUGUI label;

            public Chip(Transform parent, string name, Action click, bool cross = false)
            {
                this.click = click;
                Image bg = MenuKit.Box(parent, name, 0, 0, 10, ChipH, Color.clear);
                rt = bg.rectTransform;
                neon = Neon.Add(rt, behind: true);
                hit = MenuKit.Hit(bg, () => this.click?.Invoke());
                label = H.Cut(rt, "Label", Fc.Text, Size, S.White, 0, 0, 10, ChipH, cross ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center);
                H.ShrinkToFit(label, 18f);
                if (!cross) return;
                x = MenuKit.TL(rt, "Cross", 0, (ChipH - 16f) / 2f, 16, 16);
                for (int k = 0; k < 2; k++)
                {
                    Image bar = Ui.Image(x, "Bar", S.White);
                    bar.raycastTarget = false;
                    Ui.Place(bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18f, 2.4f));
                    bar.rectTransform.localEulerAngles = new Vector3(0, 0, k == 0 ? 45f : -45f);
                }
            }

            private float CrossRoom => x != null ? CrossW : 0f;

            public float WidthFor(string text)
            {
                label.fontSize = label.fontSizeMax = Size; // it is measured at the latter
                label.text = text;
                return Mathf.Ceil(S.Width(label)) + 4f + 2f * Side + CrossRoom;
            }

            /// <summary>The size at which a centred text fits a chip that wide.</summary>
            public float SizeFor(string text, float w)
            {
                label.fontSize = label.fontSizeMax = Size; // it is measured at the latter
                label.text = text;
                return Mathf.Floor(Size * Mathf.Min(1f, (w - 2f * Tight) / (S.Width(label) + 1f)));
            }

            public void Set(string text, float left, float top, float w, float size = Size)
            {
                rt.gameObject.SetActive(true);
                MenuKit.Move(rt, left, top, w, ChipH);
                label.text = text;
                label.fontSizeMax = size;
                float side = x != null ? Side : Tight; // centred text needs less room at its sides
                MenuKit.Move(label.rectTransform, side, 0, w - 2f * side - CrossRoom, ChipH);
                if (x != null) x.anchoredPosition = new Vector2(w - Side - 16f, x.anchoredPosition.y);
            }

            public void Hide() => rt.gameObject.SetActive(false);

            public void Paint(bool on)
            {
                if (!Shown) return;
                neon.SetGold(on);
                neon.SetFill(hit.hover ? S.Hover : S.BoxBg);
                label.color = on ? S.Gold : none ? S.Faint : S.White;
            }
        }

        /// <summary>A group's line: click it to open the group, or to fold it again.</summary>
        private sealed class Heading
        {
            public readonly RectTransform rt;
            public ListLine line;
            public float y;
            private readonly Image bg;
            private readonly CanvasGroup group;
            private readonly TextMeshProUGUI name, count;
            private readonly RectTransform arrow;
            private readonly Hit hit;

            public Heading(ListPanel list)
            {
                bg = MenuKit.Box(list.content, "Heading", 0, 0, ListW, HeadingRowH, Color.clear);
                rt = bg.rectTransform;
                group = rt.gameObject.AddComponent<CanvasGroup>();
                arrow = MissionsScreen.Chevron(rt, 14f, HeadingRowH / 2f, S.Gold, false, 1.2f);
                arrow.pivot = new Vector2(0.5f, 0.5f); // it turns when the group opens
                arrow.anchoredPosition = new Vector2(14f, -HeadingRowH / 2f);
                name = S.Label(rt, "Name", Fc.Wide, 21, S.White, 34, 0, ListW - 34f - 80f, HeadingRowH, 0.05f);
                H.ShrinkToFit(name, 14f);
                count = S.Label(rt, "Count", Fc.Text, 28, S.Dim, ListW - 74f, 0, 60f, HeadingRowH, 0f, TextAlignmentOptions.MidlineRight);
                MenuKit.Box(rt, "Line", 0, HeadingRowH - 2f, ListW, 2f, S.Line);
                hit = MenuKit.Hit(bg, () =>
                {
                    if (list.Filter.Any) return; // everything found is open
                    list.openGroup = line.open ? -1 : line.group;
                    list.dirty = true;
                });
            }

            public void Place(ListLine l, string text, float top)
            {
                line = l;
                y = top;
                rt.gameObject.SetActive(true);
                rt.anchoredPosition = new Vector2(0f, -top);
                name.text = text;
                count.text = l.count.ToString();
                arrow.localEulerAngles = new Vector3(0f, 0f, l.open ? -90f : 0f);
            }

            public void Hide() => rt.gameObject.SetActive(false);

            public void Paint(bool whole, bool folds)
            {
                H.Fade(group, whole);
                bg.color = folds && hit.hover ? S.Hover : Color.clear;
                name.color = line.open ? S.Gold : S.White;
            }
        }

        /// <summary>One unit: icon, name, then from the right its bars, word, figure and badge. The name gets what they leave.</summary>
        private sealed class Row
        {
            private const float IconW = 44f, Side = 12f, TextX = 66f, Inset = 28f, Least = 21f, PartGap = 14f;
            public readonly RectTransform rt;
            public ListLine line;
            public float y;
            private readonly CanvasGroup group;
            private readonly Image bg, bar, icon, badge;
            private readonly TextMeshProUGUI name, figure, word, badgeText;
            private readonly Image[] bars;
            private readonly Hit hit;
            private int lit;
            private bool faint;

            public Row(ListPanel list)
            {
                bg = MenuKit.Box(list.content, "Row", 0, 0, ListW, RowH, Color.clear);
                rt = bg.rectTransform;
                group = rt.gameObject.AddComponent<CanvasGroup>();
                hit = MenuKit.Hit(bg, () => list.pick(line.entry));
                bar = MenuKit.Box(rt, "Bar", 0, 0, 6f, RowH, S.Gold);
                MenuKit.Box(rt, "Line", 0, RowH - 2f, ListW, 2f, S.Line);
                icon = MenuKit.Box(rt, "Icon", Side, 7f, IconW, RowH - 14f, S.Body);
                icon.preserveAspect = true;
                name = H.Cut(rt, "Name", Fc.TextMedium, 31, S.White, TextX, 0, 10, RowH);
                H.ShrinkToFit(name, Least);
                figure = S.Label(rt, "Figure", Fc.Text, 27, S.Dim, 0, 0, 10, RowH, 0f, TextAlignmentOptions.MidlineRight);
                word = S.Label(rt, "Word", Fc.Text, 27, S.Dim, 0, 0, 10, RowH, 0f, TextAlignmentOptions.MidlineRight);
                badge = MenuKit.Box(rt, "Badge", 0, (RowH - 30f) / 2f, 30f, 30f, S.Gold);
                badgeText = S.Label(badge.transform, "N", Fc.TextBold, 23, S.Black, 0, 0, 30f, 30f, 0f, TextAlignmentOptions.Center);
                bars = H.MakeBars(rt);
            }

            public void Place(ListLine l, float top)
            {
                line = l;
                y = top;
                rt.gameObject.SetActive(true);
                rt.anchoredPosition = new Vector2(0f, -top);
            }

            public void Set(ListLook d)
            {
                float left = line.variant ? Inset : 0f, right = ListW - Side;
                icon.sprite = d.icon;
                icon.enabled = d.icon != null;
                icon.rectTransform.anchoredPosition = new Vector2(Side + left, icon.rectTransform.anchoredPosition.y);
                left += d.icon != null ? TextX : 14f;

                lit = d.bars;
                if (lit >= 0)
                {
                    right -= bars.Length * 11f - 3f;
                    for (int i = 0; i < bars.Length; i++) MenuKit.Move(bars[i].rectTransform, right + i * 11f, RowH / 2f - 3f, 8f, 6f);
                    right -= PartGap;
                }
                H.LightBars(bars, Mathf.Max(0, lit), S.Dim);
                right = Part(word, d.word, d.wordColor, right, 48f);
                right = Part(figure, d.figure, d.figureColor, right, 0f);

                bool mine = d.badge != null;
                if (badge.gameObject.activeSelf != mine) badge.gameObject.SetActive(mine);
                if (mine)
                {
                    Ui.SetText(badgeText, d.badge);
                    float w = Mathf.Max(30f, S.Width(badgeText) + 14f);
                    MenuKit.Move(badge.rectTransform, right - w, (RowH - 30f) / 2f, w, 30f);
                    badgeText.rectTransform.sizeDelta = new Vector2(w, 30f);
                    right -= w + PartGap;
                }

                faint = d.faint;
                Ui.SetText(name, MissionsScreen.Esc(d.name) + (string.IsNullOrEmpty(d.rest) ? "" : $"<size=88%><color=#8C9096>  {MissionsScreen.Esc(d.rest)}</color></size>"));
                float room = right - left;
                // a long name with nothing to cut matters more than the figure beside it, which the page has too
                if (figure.enabled && string.IsNullOrEmpty(d.rest) && S.Width(name) * Least / name.fontSizeMax > room)
                {
                    figure.enabled = false;
                    room = ListW - Side - left;
                }
                MenuKit.Move(name.rectTransform, left, 0, room, RowH);
            }

            /// <summary>A text whose right edge is there; returns where the next one ends. The least width keeps columns straight.</summary>
            private static float Part(TextMeshProUGUI t, string text, Color c, float right, float least)
            {
                t.enabled = !string.IsNullOrEmpty(text);
                if (!t.enabled) return right;
                Ui.SetText(t, text);
                t.color = c;
                float w = Mathf.Max(least, Mathf.Ceil(S.Width(t)) + 2f);
                MenuKit.Move(t.rectTransform, right - w, 0, w, RowH);
                return right - w - PartGap;
            }

            public void Paint(bool on, bool whole)
            {
                H.Fade(group, whole);
                bg.color = on ? MenuKit.A(S.Gold, 0.16f) : hit.hover ? S.Hover : Color.clear;
                bar.enabled = on;
                name.color = on ? S.Gold : faint ? S.Faint : S.White;
                icon.color = on ? S.Gold : faint ? S.Faint : S.Body;
                if (lit > 0) H.LightBars(bars, lit, on ? S.Gold : faint ? S.Faint : S.Dim);
            }
        }
    }
}

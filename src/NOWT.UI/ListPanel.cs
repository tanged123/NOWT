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
    /// <summary>What a row of a ListPanel shows about its unit. The page fills it.</summary>
    internal sealed class ListLook
    {
        public Sprite icon;
        public string name;
        /// <summary>Quiet words after the name, and at the row's end.</summary>
        public string more, note;
        /// <summary>A small line under the note, or null: "None in stock" under the price.</summary>
        public string state;
        /// <summary>The unit is out of the player's reach now.</summary>
        public bool faint;

        public void Reset()
        {
            icon = null;
            name = more = note = state = null;
            faint = false;
        }
    }

    /// <summary>
    /// The list of units at the left of the encyclopedia's pages and of the hangar's first step. At the top the search,
    /// then the filters and the groups as plain words, always in view; under them the units, one to a row, with their
    /// outline where they have one: all of them under their groups' names, or the picked group's. A family of variants is
    /// one row; a click opens its versions under it, a second one closes it, and the clicked row stays where it is. One
    /// family is open at a time, but a search opens all it finds. A filter's word opens its choices right under it. What is listed is ListPlan's, what a
    /// row says is the page's (ListLook).
    /// </summary>
    internal sealed class ListPanel
    {
        public const float PanelW = 880f;
        private const float ListW = PanelW - 2f * Pad, WordX = Pad - ListWord.Side, WordW = ListW + 2f * ListWord.Side;
        private const float WordsY = Pad + ButtonH + 14f, CaptionH = 48f;
        /// <summary>Rows reach a little past the text over them, so that what is in them stands under it.</summary>
        private const float RowsX = WordX, RowW = WordW, PictureRowH = 92f;

        public readonly TMP_InputField search;
        private readonly RectTransform rt, content;
        private readonly ScrollRect scroll;
        private readonly TextMeshProUGUI found;
        private readonly ListWord sort, clear, everything;
        private readonly ListWord available; // null for a list that doesn't offer it
        private readonly bool pictures;
        private readonly float itemH;
        private readonly Action<ListEntry, ListLine, ListLook> look;
        private readonly Action<ListEntry> pick;
        private readonly ListLook data = new ListLook();

        private readonly FilterWord[] filters;
        private readonly List<ListWord> groupWords = new List<ListWord>(), choices = new List<ListWord>();
        private readonly List<(Kind kind, int value)> chosen = new List<(Kind, int)>(); // what each of the choices stands for
        private readonly List<Row> rows = new List<Row>();
        private readonly List<TextMeshProUGUI> captions = new List<TextMeshProUGUI>();
        private readonly List<float> captionYs = new List<float>();

        private IReadOnlyList<ListEntry> all = Array.Empty<ListEntry>();
        private string noun = "units";
        private string[] groups = Array.Empty<string>(), shortNames = Array.Empty<string>();
        private string[] orders;
        private ListEntry current;
        private ListEntry opened; // any member of the open family
        private readonly Dictionary<string, string> lastOf = new Dictionary<string, string>(); // family: its version picked last
        private ListEntry clicked; // the family row just clicked, and how far under the list's upper edge it stood
        private float clickedAt;
        private FilterWord open;
        private bool dirty = true, showCurrent, arriving;

        public ListFilter Filter { get; private set; } = new ListFilter();
        public ListOrder Order { get; private set; }
        /// <summary>What is listed, in its order, for previous and next.</summary>
        public IReadOnlyList<ListEntry> Listed { get; private set; } = Array.Empty<ListEntry>();

        /// <param name="pictures">Whether the units have an outline, which makes the rows taller.</param>
        /// <param name="look">Says what a row shows about its unit.</param>
        /// <param name="availability">Offers to list only what is available. The page then keeps <see cref="ListEntry.available"/>
        /// up to date and calls <see cref="AvailabilityChanged"/>.</param>
        public ListPanel(Transform t, string placeholder, bool pictures, Action<ListEntry, ListLine, ListLook> look, Action<ListEntry> pick, bool availability = false)
        {
            this.pictures = pictures;
            itemH = pictures ? PictureRowH : RowH;
            this.look = look;
            this.pick = pick;
            rt = Panel(t, "List", Edge, PanelY, PanelW, 200f);
            search = H.SearchField(rt, "Search", Pad, Pad, ListW, ButtonH, placeholder, Reading, clear: true);
            search.onValueChanged.AddListener(s => { Filter.Search(s); Changed(); });
            filters = new[]
            {
                new FilterWord(this, "Any rank", Kind.Rank),
                new FilterWord(this, "Any nation", Kind.Nation)
            };
            if (availability) available = new ListWord(rt, "Available", () => { Filter.OnlyAvailable = !Filter.OnlyAvailable; Changed(); });
            sort = new ListWord(rt, "Sort", NextOrder);
            clear = new ListWord(rt, "Clear", () => { Filter.Widen(); search.text = ""; Changed(); });
            everything = new ListWord(rt, "All", () => PickGroup(-1));
            found = S.Label(rt, "Found", Fc.Text, Caption, S.Dim, Pad, 0, ListW - 200f, ChipH);
            scroll = Scroller(rt, "Rows", RowsX, 0, RowW, 100f, out content);
        }

        // ---------- what it lists ----------

        /// <summary>
        /// Other units, or other facts about them. The entries of a family come together, the original first.
        /// </summary>
        /// <param name="noun">What the units are called together: "aircraft".</param>
        /// <param name="groupNames">The groups' names, in their order; and the shorter ones for the words over the list.</param>
        /// <param name="orderNames">What the ways to sort are called: strength (null if it means nothing here), price, name.</param>
        /// <param name="keep">The filter these units had last time.</param>
        public void Fill(IReadOnlyList<ListEntry> entries, string noun, string[] groupNames, string[] shortGroupNames, string[] orderNames, ListFilter keep)
        {
            all = entries;
            current = null;
            groups = groupNames;
            shortNames = shortGroupNames;
            this.noun = noun;
            orders = orderNames;
            if (orders[(int)Order] == null) Order = ListOrder.Name;
            if (Filter != keep)
            {
                Filter = keep;
                ReadFilter();
            }
            while (groupWords.Count < groups.Length)
            {
                int g = groupWords.Count;
                groupWords.Add(new ListWord(rt, "Group" + g, () => PickGroup(g)));
            }
            dirty = true;
        }

        /// <summary>
        /// A new visit to the page: no search and no filter, everything from the top. How it is sorted stays.
        /// </summary>
        /// <param name="kept">The filters of the page's units. A page has one before its list exists, or while another's is on show.</param>
        public static void StartVisit(ListPanel list, params ListFilter[] kept)
        {
            foreach (ListFilter f in kept) f.Clear();
            if (list == null || list.rt == null) return;
            list.opened = null;
            list.arriving = true;
            list.ReadFilter();
        }

        /// <summary>Shows what a filter changed elsewhere says.</summary>
        private void ReadFilter()
        {
            open = null;
            search.SetTextWithoutNotify(Filter.Query);
            search.onValueChanged.Invoke(Filter.Query); // for the field's ✕, and lists anew
        }

        /// <summary>
        /// The unit on show: its row is lit, and a list of another group turns to its own. The list opens the family of a unit
        /// picked elsewhere and scrolls to it, but not for the first one of a visit: it begins closed and at its top.
        /// </summary>
        public void SetCurrent(ListEntry e)
        {
            if (e == current) return;
            showCurrent = current != null && !arriving;
            current = e;
            if (e?.family != null)
            {
                lastOf[e.family] = e.name;
                if (showCurrent) opened = e;
            }
            if (e != null && Filter.Group >= 0 && Filter.Group != e.group) Filter.ShowGroup(e.group);
            dirty = true;
        }

        /// <summary>What a row's unit costs, or for a family the range of what is listed of it.</summary>
        public string PriceOf(ListLine line)
        {
            (float least, float most) = line.count > 1 ? ListPlan.Prices(Listed, line.entry) : (line.entry.price, line.entry.price);
            string from = UnitConverter.ValueReading(least), to = UnitConverter.ValueReading(most);
            return from == to ? from : $"{from} to {to}";
        }

        private void Click(Row row)
        {
            ListEntry e = row.line.entry;
            if (row.line.count == 1)
            {
                if (e != current) pick(e);
                return;
            }
            clicked = e;
            clickedAt = row.y - content.anchoredPosition.y;
            dirty = true;
            if (row.line.open && !Filter.Searching) { opened = null; return; }
            opened = e;
            if (ListPlan.Same(e, current)) return;
            // the details beside the list show one of the family: the version picked last, else the first
            lastOf.TryGetValue(e.family, out string last);
            pick(Listed.FirstOrDefault(v => ListPlan.Same(v, e) && v.name == last) ?? e);
        }

        private void Changed()
        {
            dirty = true;
            ToTop();
        }

        /// <summary>Some units came into reach or went out of it: the list follows where it stands, without going to its top.</summary>
        public void AvailabilityChanged() => dirty = true;

        private void ToTop()
        {
            scroll.StopMovement();
            content.anchoredPosition = Vector2.zero;
        }

        /// <summary>Lists one group, or all with -1; a second click on a group lets go of it.</summary>
        private void PickGroup(int group)
        {
            Filter.ShowGroup(Filter.Group == group ? -1 : group);
            Changed();
        }

        private void NextOrder()
        {
            int n = (int)Order;
            do n = (n + 1) % orders.Length; while (orders[n] == null);
            Order = (ListOrder)n;
            Changed();
        }

        // ---------- the words over the list ----------

        /// <summary>A filter: what is chosen of it, or what it is called with nothing chosen.</summary>
        private sealed class FilterWord
        {
            public readonly ListWord word;
            public readonly Kind[] kinds;
            public string any;

            public FilterWord(ListPanel list, string any, params Kind[] kinds)
            {
                this.any = any;
                this.kinds = kinds;
                word = new ListWord(list.rt, "Filter", () => { list.open = list.open == this ? null : this; list.dirty = true; }, opens: true);
            }

            public bool On(ListFilter f) => kinds.Any(k => f.Chosen(k).Any());

            public string Text(ListFilter f)
            {
                List<string> on = kinds.SelectMany(k => f.Chosen(k).Select(v => NameOf(k, v))).ToList();
                if (on.Count == 0) return any;
                if (on.Count > 2) return $"{on.Count} {(kinds[0] == Kind.Nation ? "nations" : "ranks")}";
                return (kinds[0] == Kind.Rank ? "Rank " : "") + string.Join(", ", on);
            }
        }

        /// <summary>The values of a kind that some unit has.</summary>
        private List<int> Values(Kind kind)
        {
            int n = kind == Kind.Rank ? AircraftRanks.Count : AircraftTags.Nations.Length;
            return Enumerable.Range(0, n).Where(v => all.Any(e => ListFilter.Value(e, kind) == v)).ToList();
        }

        private static string NameOf(Kind kind, int value)
        {
            switch (kind)
            {
                case Kind.Rank: return value.ToString();
                default: return AircraftTags.Nations[value];
            }
        }

        /// <summary>Lays words out from y down, as many on a line as fit. Returns where they end.</summary>
        private static float Flow(IReadOnlyList<(ListWord word, string text)> words, float y)
        {
            List<float> widths = words.Select(w => w.word.Say(w.text)).ToList();
            int at = 0;
            foreach (int n in PanelFit.Lines(widths, 0f, WordW))
            {
                float x = WordX;
                for (int k = 0; k < n; k++, at++)
                {
                    float w = Mathf.Min(widths[at], WordW);
                    words[at].word.Place(x, y, w);
                    x += w;
                }
                y += ChipH;
            }
            return y;
        }

        /// <summary>Filters, the choices of the open one, groups, and the <paramref name="n"/> units found while something is filtered.</summary>
        private float LayOutWords(int[] counts, int n)
        {
            float x = WordX, y = WordsY, right = WordX + WordW;
            string order = "By " + orders[(int)Order];
            float sortW = sort.Say(order);
            sort.Place(right - sortW, y, sortW);
            void Add(ListWord word, string text)
            {
                float w = word.Say(text);
                if (x + w > (y == WordsY ? right - sortW : right)) { x = WordX; y += ChipH; }
                word.Place(x, y, w);
                x += w;
            }
            foreach (FilterWord f in filters)
            {
                if (!f.kinds.Any(k => Values(k).Count > 0)) { f.word.Hide(); continue; }
                Add(f.word, f.Text(Filter));
            }
            if (available != null)
            {
                available.none = !all.Any(e => e.available);
                Add(available, "Available");
            }
            y += ChipH;

            chosen.Clear();
            if (open != null)
                foreach (Kind kind in open.kinds)
                    foreach (int v in Values(kind)) chosen.Add((kind, v));
            for (int i = choices.Count; i < chosen.Count; i++)
            {
                int at = i;
                choices.Add(new ListWord(rt, "Choice", () => { Filter.Toggle(chosen[at].kind, chosen[at].value); Changed(); }));
            }
            for (int i = 0; i < choices.Count; i++)
            {
                if (i >= chosen.Count) { choices[i].Hide(); continue; }
                (Kind kind, int v) = chosen[i];
                choices[i].none = !all.Any(e => ListFilter.Value(e, kind) == v && Filter.Passes(e, kind));
            }
            if (chosen.Count > 0) y = Flow(chosen.Select((c, i) => (choices[i], NameOf(c.kind, c.value))).ToList(), y) + 14f;

            y += 6f;
            int used = 0;
            var words = new List<(ListWord, string)> { (everything, "All") };
            int[] whole = ListPlan.GroupCounts(all, new ListFilter(), groups.Length);
            for (int i = 0; i < groupWords.Count; i++)
            {
                bool use = i < groups.Length && whole[i] > 0;
                if (!use) { groupWords[i].Hide(); continue; }
                used++;
                groupWords[i].none = counts[i] == 0;
                words.Add((groupWords[i], ListPlan.Plain(shortNames[i])));
            }
            if (used > 1) y = Flow(words, y);
            else foreach ((ListWord w, _) in words) w.Hide();

            bool tell = Filter.Narrowed || n == 0;
            found.gameObject.SetActive(tell);
            if (!tell) { clear.Hide(); return y + 14f; }
            found.text = n == 0 ? $"No {noun} match" : $"{n} {(n == 1 ? One(noun) : noun)}";
            found.rectTransform.anchoredPosition = new Vector2(Pad, -y);
            float clearW = clear.Say("Clear filters");
            clear.Place(right - clearW, y, clearW);
            return y + ChipH + 6f;
        }

        private static string One(string noun) => noun.EndsWith("s") ? noun.Substring(0, noun.Length - 1) : noun;

        private void PaintWords()
        {
            foreach (FilterWord f in filters) f.word.Paint(f == open, f.On(Filter));
            for (int i = 0; i < chosen.Count; i++) choices[i].Paint(Filter.Has(chosen[i].kind, chosen[i].value));
            for (int i = 0; i < groupWords.Count; i++) groupWords[i].Paint(Filter.Group == i);
            everything.Paint(Filter.Group < 0);
            available?.Paint(Filter.OnlyAvailable);
            sort.Paint(false);
            clear.Paint(false);
        }

        // ---------- the rows ----------

        /// <summary>Lays the list out when something changed, and draws it for this frame.</summary>
        /// <param name="live">What the rows say may have changed: asks the page again.</param>
        public void Draw(bool live = false)
        {
            bool again = dirty;
            if (dirty) LayOut();
            foreach (Row t in rows)
            {
                if (!t.rt.gameObject.activeSelf) continue;
                t.stale |= again || live;
                if (t.stale && InView(t.y, t.y + t.h)) // the page is asked only about what can be seen
                {
                    t.stale = false;
                    data.Reset();
                    look(t.line.entry, t.line, data);
                    t.Set(data);
                }
                // an open family has its lit row among the versions
                t.Paint(t.line.count > 1 ? !t.line.open && ListPlan.Same(t.line.entry, current) : t.line.entry == current, Whole(t.y, t.y + t.h));
            }
            for (int i = 0; i < captionYs.Count; i++) H.Fade(captions[i].GetComponent<CanvasGroup>(), Whole(captionYs[i], captionYs[i] + CaptionH + itemH)); // not without a row under it
            PaintWords();
        }

        private void LayOut()
        {
            dirty = false;
            if (current != null) arriving = false;
            Listed = ListPlan.Listed(all, Filter, Order);
            List<ListLine> lines = ListPlan.Lines(Listed, Filter, Order == ListOrder.Strength, opened);
            float top = LayOutWords(ListPlan.GroupCounts(all, Filter, groups.Length), lines.Count(l => l.count > 0 && !l.version));

            float y = 0f, currentTop = -1f, currentEnd = 0f, openTop = -1f, openEnd = 0f, clickedTop = -1f;
            int row = 0;
            captionYs.Clear();
            foreach (ListLine line in lines)
            {
                if (line.entry == null)
                {
                    if (y > 0f) y += 8f;
                    if (captionYs.Count >= captions.Count)
                    {
                        captions.Add(S.Label(content, "Caption", Fc.Text, Caption, S.Dim, 0, 0, ListW, CaptionH));
                        captions[captions.Count - 1].gameObject.AddComponent<CanvasGroup>();
                    }
                    TextMeshProUGUI c = captions[captionYs.Count];
                    c.gameObject.SetActive(true);
                    c.text = SectionName(line.section);
                    c.rectTransform.anchoredPosition = new Vector2(Pad - RowsX, -y);
                    captionYs.Add(y);
                    y += CaptionH;
                    continue;
                }
                if (row >= rows.Count) rows.Add(new Row(this));
                Row r = rows[row++];
                r.Place(line, y);
                if (line.open) openTop = y;
                if (!line.version && line.entry == clicked) clickedTop = y;
                if (line.count > 1 ? !line.open && ListPlan.Same(line.entry, current) : line.entry == current)
                {
                    currentTop = line.version ? openTop : y - CaptionH; // with the family's row, or a caption right over it
                    currentEnd = y + r.h;
                }
                y += r.h;
                if (line.version) openEnd = y;
            }
            for (; row < rows.Count; row++) rows[row].rt.gameObject.SetActive(false);
            for (int i = captionYs.Count; i < captions.Count; i++) captions[i].gameObject.SetActive(false);

            content.sizeDelta = new Vector2(RowW, y);
            float shown = PanelFit.Height(y, PanelMost - top - Pad);
            MoveScroller(scroll, RowsX, top, RowW, shown);
            rt.sizeDelta = new Vector2(PanelW, top + shown + (y > 0f ? Pad : 0f));
            // the clicked row stays under the mouse, although a family over it may have closed
            float at = clickedTop >= 0f ? clickedTop - clickedAt : content.anchoredPosition.y;
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(at, 0f, Mathf.Max(0f, y - shown)));
            if (clickedTop >= 0f && openTop >= 0f) Show(openTop, Mathf.Min(openEnd, openTop + shown));
            if (showCurrent && currentEnd > 0f) Show(Mathf.Max(currentTop, currentEnd - shown), currentEnd);
            clicked = null;
            showCurrent = false;
        }

        private string SectionName(int section)
        {
            if (Filter.Group < 0) return ListPlan.Plain(groups[section]);
            return section >= 0 ? "Rank " + section : "Other";
        }

        private bool Whole(float top, float bottom) => ListPlan.Whole(top, bottom, content.anchoredPosition.y, scroll.viewport.sizeDelta.y);

        private bool InView(float top, float bottom) =>
            bottom > content.anchoredPosition.y && top < content.anchoredPosition.y + scroll.viewport.sizeDelta.y;

        /// <summary>Scrolls just far enough to show what lies from top to bottom.</summary>
        private void Show(float top, float bottom)
        {
            float room = scroll.viewport.sizeDelta.y, most = Mathf.Max(0f, content.sizeDelta.y - room), from = content.anchoredPosition.y;
            float to = Mathf.Clamp(Mathf.Clamp(from, bottom - room, Mathf.Max(0f, top)), 0f, most);
            if (to == from) return;
            scroll.StopMovement();
            content.anchoredPosition = new Vector2(0f, to);
        }

        /// <summary>
        /// One unit: its outline, its name and quiet words after it, and something at the end. A family's has an arrow after
        /// the words; its versions are lower rows without an outline, set in under its name.
        /// </summary>
        private sealed class Row
        {
            private const float Side = ListWord.Side, IconW = 84f, IconH = 76f, NoteMost = 220f, RangeMost = 340f, SetIn = 28f, ArrowW = 34f, NoteH = 34f, StateH = 30f;
            public readonly RectTransform rt;
            public float h;
            public ListLine line;
            public float y;
            /// <summary>What it says may be out of date.</summary>
            public bool stale;
            private readonly float fullH;
            private readonly CanvasGroup group;
            private readonly Plate plate;
            private readonly LineMark closed, open; // the arrow: to the right, or down
            private readonly Image icon;
            private readonly TextMeshProUGUI name, more, note, state;
            private readonly Hit hit;
            private bool faint;

            public Row(ListPanel list)
            {
                h = fullH = list.itemH;
                rt = MenuKit.TL(list.content, "Row", 0, 0, RowW, h);
                plate = rt.gameObject.AddComponent<Plate>();
                group = rt.gameObject.AddComponent<CanvasGroup>();
                hit = MenuKit.Hit(plate, () => list.Click(this));
                if (list.pictures) icon = MenuKit.Picture(rt, "Icon", Side, (h - IconH) / 2f, IconW, IconH, S.Body);
                name = H.Cut(rt, "Name", Fc.TextMedium, icon != null ? 36f : 32f, S.White, 0, 0, 10, h);
                more = H.Cut(rt, "More", Fc.Text, 30f, S.Dim, 0, 0, 10, h);
                note = H.Cut(rt, "Note", Fc.Text, icon != null ? 30f : Caption, S.Dim, 0, 0, 10, h, TextAlignmentOptions.MidlineRight);
                state = H.Cut(rt, "State", Fc.Text, 26f, S.Dim, 0, 0, 10, StateH, TextAlignmentOptions.MidlineRight);
                closed = LineMark.Chevron(rt, 0, 0, S.Dim, false, 1.5f);
                open = LineMark.Down(rt, 0, 0, S.Dim, 1.5f);
            }

            public void Place(ListLine l, float top)
            {
                line = l;
                y = top;
                h = l.version ? RowH : fullH;
                rt.gameObject.SetActive(true);
                MenuKit.Move(rt, 0f, top, RowW, h);
                closed.gameObject.SetActive(l.count > 1 && !l.open);
                open.gameObject.SetActive(l.open);
            }

            /// <summary>The name gets the room it needs, and the quiet words what is left.</summary>
            public void Set(ListLook d)
            {
                if (icon != null)
                {
                    icon.sprite = d.icon;
                    icon.enabled = d.icon != null && !line.version;
                }
                faint = d.faint;
                name.fontSize = icon != null && !line.version ? 36f : 32f;
                Ui.SetText(name, MissionsScreen.Esc(d.name));
                Ui.SetText(more, MissionsScreen.Esc(d.more));
                Ui.SetText(note, MissionsScreen.Esc(d.note));
                Ui.SetText(state, MissionsScreen.Esc(d.state));
                bool two = !string.IsNullOrEmpty(d.state);
                float x = (icon != null ? Side + IconW + 22f : Side) + (line.version ? SetIn : 0f), noteW = Mathf.Min(Mathf.Ceil(Mathf.Max(S.Width(note), two ? S.Width(state) : 0f)) + 2f, line.count > 1 ? RangeMost : NoteMost), end = RowW - Side - noteW;
                float nameW = Mathf.Min(Mathf.Ceil(S.Width(name)) + 2f, end - 16f - x), moreX = x + nameW + 18f;
                float noteY = (h - NoteH - StateH) / 2f;
                MenuKit.Move(note.rectTransform, end, two ? noteY : 0f, noteW, two ? NoteH : h);
                MenuKit.Move(state.rectTransform, end, noteY + NoteH, noteW, StateH);
                MenuKit.Move(name.rectTransform, x, 0, nameW, h);
                float moreW = Mathf.Max(0f, end - 16f - moreX - (line.count > 1 ? ArrowW : 0f));
                MenuKit.Move(more.rectTransform, moreX, 0, moreW, h);
                float arrowX = moreX + Mathf.Min(Mathf.Ceil(S.Width(more)), moreW) + 10f, size = closed.rectTransform.sizeDelta.x;
                closed.rectTransform.anchoredPosition = open.rectTransform.anchoredPosition = new Vector2(arrowX, -(h - size) / 2f);
            }

            public void Paint(bool on, bool whole)
            {
                H.Fade(group, whole);
                plate.SetPicked(on);
                plate.SetFill(hit.hover ? S.Hover : Color.clear);
                name.color = faint && !on ? S.Faint : S.White;
                more.color = note.color = state.color = closed.color = open.color = faint && !on ? S.Faint : S.Dim;
                if (icon != null) icon.color = faint && !on ? S.Faint : on ? S.White : S.Body;
            }
        }
    }
}

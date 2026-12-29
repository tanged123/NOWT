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
    /// <summary>What a tile of a ListPanel shows about its unit. The page fills it.</summary>
    internal sealed class ListLook
    {
        public Sprite icon;
        public string name;
        /// <summary>One quiet line under the name.</summary>
        public string note;
        /// <summary>The unit is out of the player's reach now.</summary>
        public bool faint;

        public void Reset()
        {
            icon = null;
            name = note = null;
            faint = false;
        }
    }

    /// <summary>
    /// The list of units at the left of the encyclopedia's pages and of the hangar's first step. At the top the search,
    /// then the filters and the groups as plain words, always in view; under them the picked group's units, as tiles with
    /// their outline or, without outlines, as lines. A filter's word opens its choices right under it. What is listed is ListPlan's, what a tile says is
    /// the page's (ListLook).
    /// </summary>
    internal sealed class ListPanel
    {
        public const float PanelW = 880f;
        private const float ListW = PanelW - 2f * Pad, WordX = Pad - ListWord.Side, WordW = ListW + 2f * ListWord.Side;
        private const float WordsY = Pad + ButtonH + 14f, CaptionH = 48f;
        private const float TileW = (ListW - 2f * TileGap) / 3f, TileH = 176f;

        /// <summary>Lines reach a little past the text over them, so that the text in them stands under it.</summary>
        private float TilesX => pictures ? Pad : WordX;
        private float TilesW => pictures ? ListW : WordW;

        public readonly TMP_InputField search;
        private readonly RectTransform rt, content;
        private readonly ScrollRect scroll;
        private readonly TextMeshProUGUI found;
        private readonly ListWord sort, all_, clear;
        private readonly bool byRank, pictures;
        private readonly int columns;
        private readonly float itemW, itemH, gap;
        private readonly Action<ListEntry, ListLine, ListLook> look;
        private readonly Action<ListEntry> pick;
        private readonly ListLook data = new ListLook();

        private readonly FilterWord[] filters;
        private readonly List<ListWord> groupWords = new List<ListWord>(), choices = new List<ListWord>();
        private readonly List<(Kind kind, int value)> chosen = new List<(Kind, int)>(); // what each of the choices stands for
        private readonly List<Tile> tiles = new List<Tile>();
        private readonly List<TextMeshProUGUI> captions = new List<TextMeshProUGUI>();
        private readonly List<float> captionYs = new List<float>();

        private IReadOnlyList<ListEntry> all = Array.Empty<ListEntry>();
        private string noun = "units";
        private string[] groups = Array.Empty<string>(), shortNames = Array.Empty<string>();
        private string[] orders;
        private ListEntry current;
        private FilterWord open;
        private bool everyGroup; // the player asked for all of them
        private bool dirty = true, showCurrent;

        public ListFilter Filter { get; private set; } = new ListFilter();
        public ListOrder Order { get; private set; }
        /// <summary>What is listed, in its order, for previous and next.</summary>
        public IReadOnlyList<ListEntry> Listed { get; private set; } = Array.Empty<ListEntry>();

        /// <param name="byRank">Ranks instead of classes, as a filter and as captions.</param>
        /// <param name="pictures">Whether the units have an outline: three tiles beside each other, else a line for each.</param>
        /// <param name="look">Says what a tile shows about its unit.</param>
        public ListPanel(Transform t, string placeholder, bool byRank, bool pictures, Action<ListEntry, ListLine, ListLook> look, Action<ListEntry> pick)
        {
            this.byRank = byRank;
            this.pictures = pictures;
            columns = pictures ? 3 : 1;
            itemW = pictures ? TileW : WordW;
            itemH = pictures ? TileH : RowH;
            gap = pictures ? TileGap : 0f;
            this.look = look;
            this.pick = pick;
            rt = Panel(t, "List", Edge, PanelY, PanelW, 200f);
            search = H.SearchField(rt, "Search", Pad, Pad, ListW, ButtonH, placeholder, Reading, clear: true);
            search.onValueChanged.AddListener(s => { Filter.Search(s); Changed(); });
            filters = new[]
            {
                byRank ? new FilterWord(this, "Any rank", Kind.Rank) : new FilterWord(this, "Any class", Kind.Tier),
                new FilterWord(this, "Any nation", Kind.Nation),
                new FilterWord(this, null, Kind.Rebalanced, Kind.Modded)
            };
            sort = new ListWord(rt, "Sort", NextOrder);
            all_ = new ListWord(rt, "All", () => PickGroup(-1));
            clear = new ListWord(rt, "Clear", () => { Filter.Widen(); search.text = ""; Changed(); });
            found = S.Label(rt, "Found", Fc.Text, Caption, S.Dim, Pad, 0, ListW - 200f, ChipH);
            scroll = Scroller(rt, "Tiles", TilesX, 0, TilesW, 100f, out content);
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
            groups = groupNames;
            shortNames = shortGroupNames;
            this.noun = noun;
            orders = orderNames;
            if (orders[(int)Order] == null) Order = ListOrder.Name;
            if (Filter != keep)
            {
                Filter = keep;
                everyGroup = false;
                open = null;
                search.SetTextWithoutNotify(keep.Query);
                search.onValueChanged.Invoke(keep.Query); // for the field's ✕
                ToTop();
            }
            filters[2].any = "All " + noun;
            while (groupWords.Count < groups.Length)
            {
                int g = groupWords.Count;
                groupWords.Add(new ListWord(rt, "Group" + g, () => PickGroup(g)));
            }
            dirty = true;
        }

        /// <summary>The unit on show: its tile is lit, and its group is the one listed.</summary>
        public void SetCurrent(ListEntry e)
        {
            if (e == current) return;
            current = e;
            if (e != null && Filter.Group >= 0 && Filter.Group != e.group) Filter.ShowGroup(e.group);
            showCurrent = true;
            dirty = true;
        }

        private void Changed()
        {
            dirty = true;
            ToTop();
        }

        private void ToTop()
        {
            scroll.StopMovement();
            content.anchoredPosition = Vector2.zero;
        }

        private void PickGroup(int group)
        {
            everyGroup = group < 0;
            Filter.ShowGroup(group);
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
                if (on.Count > 2) return $"{on.Count} {(kinds[0] == Kind.Nation ? "nations" : kinds[0] == Kind.Rank ? "ranks" : "classes")}";
                return (kinds[0] == Kind.Rank ? "Rank " : "") + string.Join(", ", on);
            }
        }

        /// <summary>The values of a kind that some unit has.</summary>
        private List<int> Values(Kind kind)
        {
            int n = kind == Kind.Rank ? AircraftRanks.Count : kind == Kind.Tier ? AircraftTags.Tiers.Length : kind == Kind.Nation ? AircraftTags.Nations.Length : 2;
            int from = kind == Kind.Rebalanced || kind == Kind.Modded ? 1 : 0;
            return Enumerable.Range(from, n - from).Where(v => all.Any(e => ListFilter.Value(e, kind) == v)).ToList();
        }

        private static string NameOf(Kind kind, int value)
        {
            switch (kind)
            {
                case Kind.Rank: return value.ToString();
                case Kind.Tier: return AircraftTags.Tiers[value];
                case Kind.Nation: return AircraftTags.Nations[value];
                case Kind.Rebalanced: return "Rebalanced";
                default: return "Modded only";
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

        /// <summary>Filters, the choices of the open one, groups, and what was found while something is filtered.</summary>
        private float LayOutWords(int[] counts)
        {
            float x = WordX, y = WordsY, right = WordX + WordW;
            string order = "By " + orders[(int)Order];
            float sortW = sort.Say(order);
            sort.Place(right - sortW, y, sortW);
            foreach (FilterWord f in filters)
            {
                if (!f.kinds.Any(k => Values(k).Count > 0)) { f.word.Hide(); continue; }
                float w = f.word.Say(f.Text(Filter));
                if (x + w > (y == WordsY ? right - sortW : right)) { x = WordX; y += ChipH; }
                f.word.Place(x, y, w);
                x += w;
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
            var words = new List<(ListWord, string)>();
            int[] whole = ListPlan.GroupCounts(all, new ListFilter(), groups.Length);
            for (int i = 0; i < groupWords.Count; i++)
            {
                bool use = i < groups.Length && whole[i] > 0;
                if (!use) { groupWords[i].Hide(); continue; }
                used++;
                groupWords[i].none = counts[i] == 0;
                words.Add((groupWords[i], ListPlan.Plain(shortNames[i])));
            }
            if (used > 1)
            {
                words.Insert(0, (all_, "All"));
                y = Flow(words, y);
            }
            else
            {
                all_.Hide();
                foreach (ListWord w in groupWords) w.Hide();
            }

            int n = Filter.Group < 0 ? counts.Sum() : counts[Filter.Group];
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
            all_.Paint(Filter.Group < 0);
            for (int i = 0; i < groupWords.Count; i++) groupWords[i].Paint(Filter.Group == i);
            sort.Paint(false);
            clear.Paint(false);
        }

        // ---------- the tiles ----------

        /// <summary>Lays the list out when something changed, and draws it for this frame.</summary>
        /// <param name="live">What the tiles say may have changed: asks the page again.</param>
        public void Draw(bool live = false)
        {
            bool again = dirty;
            if (dirty) LayOut();
            foreach (Tile t in tiles)
            {
                if (!t.rt.gameObject.activeSelf) continue;
                if (again || live)
                {
                    data.Reset();
                    look(t.line.entry, t.line, data);
                    t.Set(data);
                }
                t.Paint(t.line.entry == current, Whole(t.y, t.y + t.h));
            }
            for (int i = 0; i < captionYs.Count; i++) H.Fade(captions[i].GetComponent<CanvasGroup>(), Whole(captionYs[i], captionYs[i] + CaptionH));
            PaintWords();
        }

        private void LayOut()
        {
            dirty = false;
            if (Filter.Group < 0 && !everyGroup && !Filter.Searching && all.Count > 0) Filter.ShowGroup((current ?? all[0]).group);
            Listed = ListPlan.Listed(all, Filter, Order);
            List<ListLine> lines = ListPlan.Lines(Listed, Filter, Order == ListOrder.Strength, current);
            float top = LayOutWords(ListPlan.GroupCounts(all, Filter, groups.Length));

            float y = 0f, currentTop = -1f, h = itemH;
            int column = 0, tile = 0;
            captionYs.Clear();
            foreach (ListLine line in lines)
            {
                if (line.entry == null)
                {
                    if (column > 0) y += h + gap;
                    if (y > 0f) y += 8f;
                    column = 0;
                    if (captionYs.Count >= captions.Count)
                    {
                        captions.Add(S.Label(content, "Caption", Fc.Text, Caption, S.Dim, 0, 0, ListW, CaptionH));
                        captions[captions.Count - 1].gameObject.AddComponent<CanvasGroup>();
                    }
                    TextMeshProUGUI c = captions[captionYs.Count];
                    c.gameObject.SetActive(true);
                    c.text = SectionName(line.section);
                    c.rectTransform.anchoredPosition = new Vector2(Pad - TilesX, -y);
                    captionYs.Add(y);
                    y += CaptionH;
                    continue;
                }
                if (tile >= tiles.Count) tiles.Add(new Tile(this));
                tiles[tile++].Place(line, column * (itemW + gap), y);
                if (line.entry == current) currentTop = y;
                if (++column < columns) continue;
                column = 0;
                y += h + gap;
            }
            y = column > 0 ? y + h : Mathf.Max(0f, y - gap);
            for (; tile < tiles.Count; tile++) tiles[tile].rt.gameObject.SetActive(false);
            for (int i = captionYs.Count; i < captions.Count; i++) captions[i].gameObject.SetActive(false);

            content.sizeDelta = new Vector2(TilesW, y);
            float shown = PanelFit.Height(y, PanelMost - top - Pad);
            MoveScroller(scroll, TilesX, top, TilesW, shown);
            rt.sizeDelta = new Vector2(PanelW, top + shown + (y > 0f ? Pad : 0f));
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(content.anchoredPosition.y, 0f, Mathf.Max(0f, y - shown)));
            if (showCurrent && currentTop >= 0f) Show(currentTop - CaptionH, currentTop + h); // with a caption right over it
            showCurrent = false;
        }

        private string SectionName(int section)
        {
            if (Filter.Group < 0) return ListPlan.Plain(groups[section]);
            if (byRank) return "Rank " + section;
            return section > 0 && section <= AircraftTags.Tiers.Length ? AircraftTags.Tiers[section - 1] : "Other";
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

        /// <summary>One unit: its outline, its name and a quiet line under that; or a line with the name and the quiet words at its end.</summary>
        private sealed class Tile
        {
            private const float Side = 10f, IconY = 14f, IconH = 72f, NameH = 40f, NoteH = 34f;
            public readonly RectTransform rt;
            public readonly float h;
            public ListLine line;
            public float y;
            private readonly CanvasGroup group;
            private readonly Plate plate;
            private readonly Image icon;
            private readonly TextMeshProUGUI name, note;
            private readonly Hit hit;
            private bool faint;

            public Tile(ListPanel list)
            {
                float w = list.itemW;
                h = list.itemH;
                rt = MenuKit.TL(list.content, "Tile", 0, 0, w, h);
                plate = rt.gameObject.AddComponent<Plate>();
                group = rt.gameObject.AddComponent<CanvasGroup>();
                hit = MenuKit.Hit(plate, () => list.pick(line.entry));
                if (!list.pictures)
                {
                    const float noteW = 180f;
                    name = H.Cut(rt, "Name", Fc.TextMedium, 32f, S.White, ListWord.Side, 0, w - 2f * ListWord.Side - noteW, h);
                    H.ShrinkToFit(name, 22f);
                    note = H.Cut(rt, "Note", Fc.Text, Caption, S.Dim, w - ListWord.Side - noteW, 0, noteW, h, TextAlignmentOptions.MidlineRight);
                    return;
                }
                icon = MenuKit.Box(rt, "Icon", Side, IconY, w - 2f * Side, IconH, S.Body);
                icon.preserveAspect = true;
                name = H.Cut(rt, "Name", Fc.TextMedium, 32f, S.White, Side, IconY + IconH + 6f, w - 2f * Side, NameH, TextAlignmentOptions.Center);
                H.ShrinkToFit(name, 21f);
                note = H.Cut(rt, "Note", Fc.Text, 26f, S.Dim, Side, IconY + IconH + 6f + NameH, w - 2f * Side, NoteH, TextAlignmentOptions.Center);
                H.ShrinkToFit(note, 20f);
            }

            public void Place(ListLine l, float x, float top)
            {
                line = l;
                y = top;
                rt.gameObject.SetActive(true);
                rt.anchoredPosition = new Vector2(x, -top);
            }

            public void Set(ListLook d)
            {
                if (icon != null)
                {
                    icon.sprite = d.icon;
                    icon.enabled = d.icon != null;
                }
                faint = d.faint;
                Ui.SetText(name, MissionsScreen.Esc(d.name));
                Ui.SetText(note, MissionsScreen.Esc(d.note));
            }

            public void Paint(bool on, bool whole)
            {
                H.Fade(group, whole);
                plate.SetPicked(on);
                plate.SetFill(hit.hover ? S.Hover : Color.clear);
                name.color = faint && !on ? S.Faint : S.White;
                note.color = faint && !on ? S.Faint : S.Dim;
                if (icon != null) icon.color = faint && !on ? S.Faint : on ? S.White : S.Body;
            }
        }
    }
}

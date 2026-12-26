using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The aircraft page's list: every aircraft the game's encyclopedia has, under the hangar's groups, one tile for each
    /// family of variants. The search also finds a mod or its author, and two filters keep only what the modpack
    /// rebalanced or added (ShowcaseFilter).
    /// </summary>
    internal static partial class EncyclopediaAircraft
    {
        private class Craft
        {
            public AircraftDefinition def;
            public int index; // in the game's browse list
            public AircraftTags tags;
            public AircraftFacts facts;
            public Family family;
        }

        private class Family
        {
            public int group;
            public readonly List<Craft> all = new List<Craft>(), listed = new List<Craft>();
        }

        private const float TileW = 147f, TileH = 76f, TileGap = 8f, HeadingH = 34f, FilterH = 38f, SearchH = 56f;
        // as in the hangar, a list that nearly fits is tightened until it does, at most to the second
        private static readonly RosterSizes NormalSizes = new RosterSizes(HeadingH, TileH, TileGap), TightSizes = new RosterSizes(28f, 66f, 6f);
        private static RosterSizes sizes = NormalSizes;
        private static int Cols => WideLayout.Columns(W * 0.27f, TileW, TileGap, 4);
        private static float ListW => Cols * (TileW + TileGap) - TileGap;

        private static readonly Dictionary<AircraftDefinition, Craft> crafts = new Dictionary<AircraftDefinition, Craft>();
        private static readonly List<Family> families = new List<Family>();
        private static readonly List<Craft> listed = new List<Craft>(); // in the list's order, for previous / next
        private static int rosterFor = -1; // the length of the game's list it was read from
        private static readonly ShowcaseFilter filter = new ShowcaseFilter();

        private static TMP_InputField search;
        private static ScrollRect tilesScroll;
        private static RectTransform tilesContent, listBox;
        private static TextMeshProUGUI noMatch;
        private static readonly List<Tile> tiles = new List<Tile>();
        private static AircraftDefinition scrolledTo;

        private class Heading { public RectTransform rt, rule; public CanvasGroup group; public TextMeshProUGUI count; }
        private static readonly Heading[] headings = new Heading[AircraftGroups.Count];
        private static readonly int[] shownIn = new int[AircraftGroups.Count];
        private static readonly GroupPlace[] places = new GroupPlace[AircraftGroups.Count];

        private static H.SBtn allBtn, rebalancedBtn, moddedBtn;
        private static readonly H.SBtn[] groupBtns = new H.SBtn[AircraftGroups.Count];
        private static readonly H.SBtn[] tierBtns = new H.SBtn[AircraftTags.Tiers.Length];
        private static readonly H.SBtn[] nationBtns = new H.SBtn[AircraftTags.Nations.Length];
        private static readonly RectTransform[] tierBars = new RectTransform[AircraftTags.Tiers.Length];

        private static Craft CraftOf(AircraftDefinition def)
        {
            if (crafts.TryGetValue(def, out Craft c)) return c;
            // shown by the game although the list leaves it out (a variant switched off in its mod's settings)
            c = new Craft { def = def, index = -1, tags = ModCompat.ModpackBalance.TagsOf(def.jsonKey), facts = ModCompat.ModpackBalance.FactsOf(def.jsonKey), family = new Family() };
            c.family.all.Add(c);
            return c;
        }

        /// <summary>Reads the game's list, without the variants their mods switch off, and sorts it into families.</summary>
        private static void ReadCrafts()
        {
            crafts.Clear();
            families.Clear();
            var named = new Dictionary<string, Family>();
            var names = new Dictionary<Family, string>();
            IReadOnlyList<UnitDefinition> list = EncyclopediaScreen.BrowseList;
            for (int i = 0; i < list.Count; i++)
            {
                if (!(list[i] is AircraftDefinition def) || !EncyclopediaScreen.Browsable(def) || crafts.ContainsKey(def)
                    || !ModCompat.VariantSwitches.Offered(def, null)) continue;
                string name = AircraftSorting.FamilyOf(def);
                if (name == null || !named.TryGetValue(name, out Family f))
                {
                    families.Add(f = new Family());
                    if (name != null) { named[name] = f; names[f] = name; }
                }
                var c = new Craft { def = def, index = i, family = f, tags = ModCompat.ModpackBalance.TagsOf(def.jsonKey), facts = ModCompat.ModpackBalance.FactsOf(def.jsonKey) };
                f.all.Add(c);
                crafts[def] = c;
            }
            foreach (Family f in families)
            {
                // the original first, then by price as the game sorts them
                int lead = names.TryGetValue(f, out string name) ? AircraftFamilies.Lead(name, f.all.ConvertAll(c => c.def.code)) : 0;
                Craft first = f.all[lead];
                f.all.RemoveAt(lead);
                f.all.Insert(0, first);
                f.group = (int)AircraftSorting.GroupOf(first.def);
            }
            rosterFor = list.Count;
            LayOutFilters();
        }

        // ---------- build ----------

        private static void BuildRoster(RectTransform t)
        {
            listBox = MenuKit.Box(t, "ListBack", Pad - 16f, BodyY - 12f, ListW + 32f, BodyB - BodyY + 14f, S.BoxBg).rectTransform;
            listBox.GetComponent<Image>().raycastTarget = true;
            search = H.SearchField(t, "Search", Pad, BodyY, ListW, SearchH, "Search aircraft, mod or author", 23f);
            search.onValueChanged.AddListener(s => { filter.query = (s ?? "").Trim(); ToTop(); });

            H.SBtn Make(string text, Action click) => H.MakeBtn(t, "Filter " + text, Pad, 0, FilterH, text, false, () => { click(); search.text = ""; ToTop(); }, 10f, 12.5f, 0.06f);
            allBtn = Make("ALL", filter.Clear);
            for (int i = 0; i < groupBtns.Length; i++)
            {
                int group = i;
                groupBtns[i] = Make(H.GroupName(i), () => filter.group = filter.group == group ? -1 : group);
            }
            for (int i = 0; i < tierBtns.Length; i++)
            {
                int tier = i;
                tierBtns[i] = Make(AircraftTags.TierLabels[i], () => filter.tags.ToggleTier(tier));
                tierBars[i] = H.MakeSignal(tierBtns[i].rt, AircraftTags.LitFor(i));
            }
            for (int i = 0; i < nationBtns.Length; i++)
            {
                int nation = i;
                nationBtns[i] = Make(AircraftTags.NationCodes[i], () => filter.tags.ToggleNation(nation));
            }
            rebalancedBtn = Make("REBALANCED", () => filter.rebalanced = !filter.rebalanced);
            moddedBtn = Make("MODDED ONLY", () => filter.modded = !filter.modded);

            tilesScroll = H.Scroller(t, "Tiles", Pad, BodyY, ListW + 14f, 100f, out tilesContent);
            for (int g = 0; g < headings.Length; g++)
            {
                RectTransform rt = MenuKit.TL(tilesContent, "Head" + g, 0, 0, ListW, HeadingH);
                TextMeshProUGUI name = S.Label(rt, "T", Fc.Wide, 13, S.Dim, 2, 4, 300, 26, 0.1f);
                name.text = H.GroupName(g);
                float x = 2f + S.Width(name) + 12f;
                headings[g] = new Heading
                {
                    rt = rt,
                    group = rt.gameObject.AddComponent<CanvasGroup>(),
                    count = S.Label(rt, "N", Fc.TextBold, 18, S.Body, x, 4, 40, 26),
                    rule = MenuKit.Box(rt, "Rule", x + 34f, 17f, 10f, 2f, S.Line).rectTransform
                };
            }
            noMatch = S.Label(t, "NoMatch", Fc.Text, 24, S.Dim, Pad, 480, ListW, 60, 0f, TextAlignmentOptions.Center);
            noMatch.text = "No aircraft match";
        }

        private static void ToTop()
        {
            tilesScroll.StopMovement();
            tilesContent.anchoredPosition = Vector2.zero;
        }

        /// <summary>Shows the filters that have aircraft, row under row, and gives the tiles what is left.</summary>
        private static void LayOutFilters()
        {
            float y = BodyY + SearchH + 8f;
            var all = crafts.Values;
            void Row(List<H.SBtn> row, RectTransform[] bars = null)
            {
                if (row.Count == 0) return;
                foreach (H.SBtn b in row) b.rt.anchoredPosition = new Vector2(Pad, -y);
                H.SpreadFilters(row, Pad, ListW, bars);
                y += FilterH + 8f;
            }
            List<H.SBtn> Used(H.SBtn[] buttons, Func<int, bool> any)
            {
                var used = new List<H.SBtn>();
                for (int i = 0; i < buttons.Length; i++)
                {
                    bool use = any(i);
                    buttons[i].rt.gameObject.SetActive(use);
                    if (use) used.Add(buttons[i]);
                }
                return used;
            }

            List<H.SBtn> groups = Used(groupBtns, g => families.Any(f => f.group == g));
            groups.Insert(0, allBtn);
            // short names first, so the first row holds more of them
            int first = groups.Count > 6 ? (groups.Count * 3 + 4) / 5 : groups.Count;
            Row(groups.GetRange(0, first));
            Row(groups.GetRange(first, groups.Count - first));
            Row(Used(tierBtns, i => all.Any(c => c.tags.Tier == i)), tierBars);
            List<H.SBtn> last = Used(nationBtns, i => all.Any(c => c.tags.Nation == i));
            last.AddRange(Used(new[] { rebalancedBtn }, _ => all.Any(c => c.facts.Rebalanced)));
            last.AddRange(Used(new[] { moddedBtn }, _ => all.Any(c => c.facts.Modded)));
            Row(last);

            y += 4f;
            float h = BodyB - y;
            MenuKit.Move(tilesScroll.viewport, Pad, y, ListW + 14f, h);
            MenuKit.Move((RectTransform)tilesScroll.verticalScrollbar.transform, Pad + ListW + 6f, y, 6f, h);
            // for the whole list, so that a filter doesn't change the tiles' size
            var inGroup = new int[AircraftGroups.Count];
            foreach (Family f in families) inGroup[f.group]++;
            sizes = RosterLayout.Fit(inGroup, Cols, NormalSizes, TightSizes, h);
        }

        // ---------- draw ----------

        private static void DrawRoster()
        {
            Array.Clear(shownIn, 0, shownIn.Length);
            foreach (Family f in families)
            {
                f.listed.Clear();
                foreach (Craft c in f.all)
                    if (filter.Passes(f.group, c.tags, c.facts, c.def.code, c.def.unitName)) f.listed.Add(c);
                if (f.listed.Count > 0) shownIn[f.group]++;
            }
            float height = RosterLayout.Place(shownIn, Cols, sizes, places);
            for (int g = 0; g < headings.Length; g++)
            {
                Heading h = headings[g];
                bool any = shownIn[g] > 0;
                if (h.rt.gameObject.activeSelf != any) h.rt.gameObject.SetActive(any);
                if (!any) continue;
                h.rt.anchoredPosition = new Vector2(places[g].column * (TileW + TileGap), -places[g].y);
                ShowIfWhole(h.group, places[g].y, places[g].y + sizes.head + sizes.tile); // not without its first row
                Ui.SetText(h.count, shownIn[g].ToString());
                h.rule.sizeDelta = new Vector2(Mathf.Max(0f, places[g].columns * (TileW + TileGap) - TileGap - h.rule.anchoredPosition.x), 2f);
            }

            listed.Clear();
            int n = 0;
            float currentY = -1f;
            for (int g = 0; g < AircraftGroups.Count; g++)
            {
                int at = 0;
                foreach (Family f in families)
                {
                    if (f.group != g || f.listed.Count == 0) continue;
                    listed.AddRange(f.listed);
                    if (n >= tiles.Count) tiles.Add(new Tile(n));
                    Tile t = tiles[n++];
                    GroupPlace p = places[g];
                    float y = p.y + sizes.head + at / p.columns * (sizes.tile + sizes.gap);
                    t.rt.anchoredPosition = new Vector2((p.column + at % p.columns) * (TileW + TileGap), -y);
                    at++;
                    t.SetHeight(sizes.tile);
                    ShowIfWhole(t.group, y, y + sizes.tile);
                    Craft face = f.listed.Find(c => c.def == current) ?? f.listed[0];
                    if (face.def == current) currentY = y;
                    t.Draw(face, face.def == current, f.listed.Count);
                }
            }
            for (int i = 0; i < tiles.Count; i++)
                if (tiles[i].rt.gameObject.activeSelf != i < n) tiles[i].rt.gameObject.SetActive(i < n);
            tilesContent.sizeDelta = new Vector2(ListW + 14f, height);
            if (noMatch.gameObject.activeSelf != (n == 0)) noMatch.gameObject.SetActive(n == 0);
            if (scrolledTo != current && currentY >= 0f) { scrolledTo = current; ShowTile(currentY); }
            DrawFilters();
        }

        /// <summary>Fades out what the list's edge would cut, so that it never rests on half a row.</summary>
        private static void ShowIfWhole(CanvasGroup g, float top, float bottom) =>
            H.Fade(g, RosterLayout.Whole(top, bottom, tilesContent.anchoredPosition.y, tilesScroll.viewport.sizeDelta.y));

        /// <summary>Scrolls just far enough to show the row at this height, with its group's heading.</summary>
        private static void ShowTile(float y)
        {
            float shownH = tilesScroll.viewport.sizeDelta.y, most = Mathf.Max(0f, tilesContent.sizeDelta.y - shownH), from = tilesContent.anchoredPosition.y;
            float to = Mathf.Clamp(Mathf.Clamp(from, y + sizes.tile - shownH, Mathf.Max(0f, y - sizes.head)), 0f, most);
            if (to == from) return;
            tilesScroll.StopMovement();
            tilesContent.anchoredPosition = new Vector2(0f, to);
        }

        /// <summary>Typing searches every aircraft, so the filters rest meanwhile.</summary>
        private static void DrawFilters()
        {
            bool awake = !filter.Searching;
            void Draw(H.SBtn b, bool on)
            {
                on &= awake;
                H.Paint(b, true);
                b.neon.SetGold(on);
                b.label.color = on ? S.Gold : b.hit.hover ? S.White : S.Body;
            }
            Draw(allBtn, !filter.Any);
            for (int i = 0; i < groupBtns.Length; i++) Draw(groupBtns[i], filter.group == i);
            for (int i = 0; i < tierBtns.Length; i++) Draw(tierBtns[i], filter.tags.HasTier(i));
            for (int i = 0; i < nationBtns.Length; i++) Draw(nationBtns[i], filter.tags.HasNation(i));
            Draw(rebalancedBtn, filter.rebalanced);
            Draw(moddedBtn, filter.modded);
        }

        /// <summary>One family, or an aircraft of its own: icon, code, nation, tier, and how many variants the list has.</summary>
        private class Tile
        {
            public readonly RectTransform rt;
            public readonly CanvasGroup group;
            private readonly Neon neon;
            private readonly Image icon, chip;
            private readonly TextMeshProUGUI code, nation, count;
            private readonly Image[] bars;
            private readonly Hit hit;
            private Craft craft;
            private float height;

            public Tile(int n)
            {
                Image bg = MenuKit.Box(tilesContent, "Tile" + n, 0, 0, TileW, TileH, Color.clear);
                rt = bg.rectTransform;
                group = rt.gameObject.AddComponent<CanvasGroup>();
                hit = MenuKit.Hit(bg, () => Pick(craft));
                neon = Neon.Add(rt, behind: true);
                icon = MenuKit.Box(rt, "Icon", 40, 4, TileW - 80, 34, S.Body);
                icon.preserveAspect = true;
                code = H.Cut(rt, "Code", Fc.TextMedium, 23, S.White, 10, 34, TileW - 44, 34);
                H.ShrinkToFit(code, 15f);
                nation = S.Label(rt, "Nation", Fc.Text, 15, S.Dim, TileW - 40, 40, 32, 24, 0f, TextAlignmentOptions.MidlineRight);
                chip = MenuKit.Box(rt, "Variants", 5, 5, 34, 22, S.Line);
                count = S.Label(chip.transform, "N", Fc.TextBold, 15, S.White, 0, 0, 34, 22, 0f, TextAlignmentOptions.Center);
                bars = H.MakeBars(rt);
                SetHeight(TileH);
            }

            /// <summary>The icon takes what the code and the tier under it leave.</summary>
            public void SetHeight(float h)
            {
                if (h == height) return;
                height = h;
                rt.sizeDelta = new Vector2(TileW, h);
                icon.rectTransform.sizeDelta = new Vector2(TileW - 80f, h - 42f);
                code.rectTransform.anchoredPosition = new Vector2(10f, 42f - h);
                nation.rectTransform.anchoredPosition = new Vector2(TileW - 40f, 36f - h);
                float each = (TileW - 20f - (bars.Length - 1) * 3f) / bars.Length;
                for (int i = 0; i < bars.Length; i++) MenuKit.Move(bars[i].rectTransform, 10f + i * (each + 3f), h - 9f, each, 4f);
            }

            public void Draw(Craft c, bool on, int variantsListed)
            {
                if (craft != c)
                {
                    craft = c;
                    icon.sprite = Ui.LineIcon(c.def.mapIcon, onlyOnBlack: true);
                    icon.enabled = icon.sprite != null;
                    code.text = c.def.code;
                    nation.text = c.tags.NationCode;
                }
                neon.SetFill(hit.hover && !on ? H.HoverFill : S.BoxBg);
                neon.SetGold(on);
                icon.color = on ? S.Gold : S.Body;
                H.LightBars(bars, c.tags.LitBars, on ? S.Gold : S.Dim);
                bool many = variantsListed > 1;
                if (chip.gameObject.activeSelf != many) chip.gameObject.SetActive(many);
                if (many) Ui.SetText(count, "×" + variantsListed);
            }
        }
    }
}

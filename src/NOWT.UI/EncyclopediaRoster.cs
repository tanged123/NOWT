using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using static NOWT.UI.Compact;
using static NOWT.UI.EncyclopediaKit;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The aircraft page's list: every aircraft the game's encyclopedia has, under the hangar's groups, one tile for each
    /// family of variants. The search also finds a mod or its author; the filters open beside the
    /// list, and two of them keep only what the modpack rebalanced or added (ShowcaseFilter).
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

        private const int Cols = 4;
        private const float TileW = (ListW - (Cols - 1) * TileGap) / Cols, TileH = 56f;
        // as in the hangar, a list that nearly fits is tightened until it does, at most to the second
        private static readonly RosterSizes NormalSizes = new RosterSizes(HeadingH, TileH, 6f), TightSizes = new RosterSizes(34f, 50f, 4f);
        private static RosterSizes sizes = NormalSizes;

        private static readonly Dictionary<AircraftDefinition, Craft> crafts = new Dictionary<AircraftDefinition, Craft>();
        private static readonly List<Family> families = new List<Family>();
        private static readonly List<Craft> listed = new List<Craft>(); // in the list's order, for previous / next
        private static int rosterFor = -1; // the length of the game's list it was read from
        private static readonly ShowcaseFilter filter = new ShowcaseFilter();

        private static ListPanel list;
        private static readonly List<Tile> tiles = new List<Tile>();
        private static AircraftDefinition scrolledTo;

        private static readonly Heading[] headings = new Heading[AircraftGroups.Count];
        private static readonly int[] shownIn = new int[AircraftGroups.Count];
        private static readonly float[] tops = new float[AircraftGroups.Count];

        private static H.SBtn allBtn, rebalancedBtn, moddedBtn;
        private static readonly H.SBtn[] groupBtns = new H.SBtn[AircraftGroups.Count];
        private static readonly H.SBtn[] tierBtns = new H.SBtn[AircraftTags.Tiers.Length];
        private static readonly H.SBtn[] nationBtns = new H.SBtn[AircraftTags.Nations.Length];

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
            IReadOnlyList<UnitDefinition> all = EncyclopediaScreen.BrowseList;
            for (int i = 0; i < all.Count; i++)
            {
                if (!(all[i] is AircraftDefinition def) || !EncyclopediaScreen.Browsable(def) || crafts.ContainsKey(def)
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
            rosterFor = all.Count;
            LayOutFilters();
        }

        // ---------- build ----------

        private static void BuildRoster(Transform t)
        {
            list = new ListPanel(t, "Search aircraft, mod or author", "No aircraft match");
            list.search.onValueChanged.AddListener(s => { filter.query = (s ?? "").Trim(); list.ToTop(); });

            H.SBtn Make(string text, Action click) => list.filters.Button(text, () => { click(); list.search.text = ""; list.ToTop(); });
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
            }
            for (int i = 0; i < nationBtns.Length; i++)
            {
                int nation = i;
                nationBtns[i] = Make(AircraftTags.NationCodes[i], () => filter.tags.ToggleNation(nation));
            }
            rebalancedBtn = Make("REBALANCED", () => filter.rebalanced = !filter.rebalanced);
            moddedBtn = Make("MODDED ONLY", () => filter.modded = !filter.modded);
            for (int g = 0; g < headings.Length; g++) headings[g] = new Heading(list.content, g, ListW);
        }

        /// <summary>Shows the filters that have aircraft, and finds the tile size that shows every aircraft without scrolling.</summary>
        private static void LayOutFilters()
        {
            var all = crafts.Values;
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
            List<H.SBtn> origin = Used(new[] { rebalancedBtn }, _ => all.Any(c => c.facts.Rebalanced));
            origin.AddRange(Used(new[] { moddedBtn }, _ => all.Any(c => c.facts.Modded)));
            list.filters.LayOut(groups, Used(tierBtns, i => all.Any(c => c.tags.Tier == i)), Used(nationBtns, i => all.Any(c => c.tags.Nation == i)), origin);

            // for the whole list, so that a filter doesn't change the tiles' size
            var inGroup = new int[AircraftGroups.Count];
            foreach (Family f in families) inGroup[f.group]++;
            sizes = RosterLayout.Fit(inGroup, Cols, NormalSizes, TightSizes, ListMost);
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
            float height = RosterLayout.Place(shownIn, Cols, sizes, tops);
            list.Fit(height);
            for (int g = 0; g < headings.Length; g++)
            {
                Heading h = headings[g];
                bool any = shownIn[g] > 0;
                if (h.rt.gameObject.activeSelf != any) h.rt.gameObject.SetActive(any);
                if (!any) continue;
                h.rt.anchoredPosition = new Vector2(0f, -tops[g]);
                H.Fade(h.group, list.Whole(tops[g], tops[g] + sizes.head + sizes.tile)); // not without its first row
                h.Set(H.GroupName(g), shownIn[g]);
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
                    float y = tops[g] + sizes.head + at / Cols * (sizes.tile + sizes.gap);
                    t.rt.anchoredPosition = new Vector2(at % Cols * (TileW + TileGap), -y);
                    at++;
                    t.SetHeight(sizes.tile);
                    H.Fade(t.group, list.Whole(y, y + sizes.tile)); // never half a row at the edge
                    Craft face = f.listed.Find(c => c.def == current) ?? f.listed[0];
                    if (face.def == current) currentY = y;
                    t.Draw(face, face.def == current, f.listed.Count);
                }
            }
            for (int i = 0; i < tiles.Count; i++)
                if (tiles[i].rt.gameObject.activeSelf != i < n) tiles[i].rt.gameObject.SetActive(i < n);
            if (scrolledTo != current && currentY >= 0f)
            {
                scrolledTo = current;
                list.Show(currentY - sizes.head, currentY + sizes.tile); // with its group's heading
            }
            DrawFilters();
        }

        /// <summary>Typing searches every aircraft, so the filters rest meanwhile.</summary>
        private static void DrawFilters()
        {
            bool awake = !filter.Searching;
            void Draw(H.SBtn b, bool on) => Filters.Paint(b, on && awake);
            list.filters.Paint(awake && filter.Any);
            if (!list.filters.Open) return;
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
            private readonly Image icon;
            private readonly TextMeshProUGUI code, nation;
            private readonly Image[] bars;
            private readonly Hit hit;
            private Craft craft;
            private int variants;
            private float height;

            public Tile(int n)
            {
                Image bg = MenuKit.Box(list.content, "Tile" + n, 0, 0, TileW, TileH, Color.clear);
                rt = bg.rectTransform;
                group = rt.gameObject.AddComponent<CanvasGroup>();
                hit = MenuKit.Hit(bg, () => Pick(craft));
                neon = Neon.Add(rt, behind: true);
                icon = MenuKit.Box(rt, "Icon", 6, 6, IconW, TileH - 12f, S.Body);
                icon.preserveAspect = true;
                code = H.Cut(rt, "Code", Fc.TextMedium, 29, S.White, TextX, 1, TileW - TextX - 6f, 34);
                H.ShrinkToFit(code, 21f);
                nation = S.Label(rt, "Nation", Fc.Text, Caption, S.Dim, TileW - 66f, 0, 60, 20, 0f, TextAlignmentOptions.MidlineRight);
                bars = H.MakeBars(rt);
                SetHeight(TileH);
            }

            private const float IconW = 38f, TextX = 50f;

            /// <summary>The code's line keeps its height; the tier and the nation stand under it.</summary>
            public void SetHeight(float h)
            {
                if (h == height) return;
                height = h;
                rt.sizeDelta = new Vector2(TileW, h);
                icon.rectTransform.sizeDelta = new Vector2(IconW, h - 12f);
                nation.rectTransform.anchoredPosition = new Vector2(TileW - 66f, 23f - h);
                for (int i = 0; i < bars.Length; i++) MenuKit.Move(bars[i].rectTransform, TextX + 2f + i * 11f, h - 15f, 8f, 4f);
            }

            public void Draw(Craft c, bool on, int variantsListed)
            {
                if (craft != c || variants != variantsListed)
                {
                    craft = c;
                    variants = variantsListed;
                    code.text = MissionsScreen.Esc(c.def.code) + (variants > 1 ? $"<size=76%><color=#8C9096> ×{variants}</color></size>" : "");
                    icon.sprite = Ui.LineIcon(c.def.mapIcon, onlyOnBlack: true);
                    icon.enabled = icon.sprite != null;
                    nation.text = c.tags.NationCode;
                }
                neon.SetFill(hit.hover && !on ? S.Hover : S.BoxBg);
                neon.SetGold(on);
                icon.color = on ? S.Gold : S.Body;
                H.LightBars(bars, c.tags.LitBars, on ? S.Gold : S.Dim);
            }
        }
    }
}

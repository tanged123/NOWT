using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The aircraft list of hangar step 1: tiles by the rank they need (AircraftRanks, RosterLayout), the rank standing at
    /// their left, and within a rank by role (AircraftGroups), then price. There is one tile for each family of variants
    /// (AircraftFamilies), and there are filters by role, rank and nation (AircraftTags). A family's tile shows one of its
    /// variants, its face; clicking it selects that one, and HangarVariants then offers the others. What the player can't
    /// have now is faint.
    /// </summary>
    internal static partial class HangarScreen
    {
        /// <summary>One aircraft the player may pick.</summary>
        private class Craft
        {
            public AircraftDefinition def;
            public AircraftTags tags;
            public int rank; // its place in the list (AircraftRanks.Group)
            public string note; // what sets it apart from its family
            public Family family;
        }

        /// <summary>Aircraft that share a tile: a family of variants, or a single aircraft.</summary>
        private class Family
        {
            public string name; // null for an aircraft without a family
            public int role; // an AircraftGroup
            public int rank; // the lowest of the listed ones
            public Craft lead;
            public readonly List<Craft> all = new List<Craft>();
            public readonly List<Craft> listed = new List<Craft>(); // the ones the search and the filters let through
        }

        // a list that nearly fits is tightened until it does (RosterLayout.Fit), at most to the second
        private static readonly RosterSizes NormalSizes = new RosterSizes(8f, TileH, TileGap), TightSizes = new RosterSizes(3f, 84f, 6f);
        private static RosterSizes sizes = NormalSizes;
        /// <summary>The ranks' column at the left of the tiles; its box, then a gap.</summary>
        private const float RailW = 70f, RailBoxW = 60f;
        private static float ListTileW => (S1LeftW - 16f - RailW - (TileCols - 1) * TileGap) / TileCols;
        private const float RowFade = 0.12f; // s

        private const float RosterRefresh = 1f; // s; settings of ours and of other mods can change while the hangar is open
        private static readonly List<Family> families = new List<Family>();
        private static readonly Dictionary<AircraftDefinition, Craft> crafts = new Dictionary<AircraftDefinition, Craft>();
        private static readonly Dictionary<string, AircraftDefinition> lastPick = new Dictionary<string, AircraftDefinition>(); // per family, for the session
        private static float nextRosterRead;
        private static int rosterButtons = -1;

        private static RectTransform tilesContent, rosterBack;
        private static ScrollRect tilesScroll;
        private static TextMeshProUGUI noMatch;
        private static readonly List<Tile> tiles = new List<Tile>();
        private static AircraftDefinition scrolledTo;

        private static readonly Rail[] rails = new Rail[AircraftRanks.Count];
        private static readonly int[] rankSize = new int[AircraftRanks.Count], rankShown = new int[AircraftRanks.Count];
        private static readonly float[] rankTop = new float[AircraftRanks.Count];
        private static readonly int[] roleSize = new int[AircraftGroups.Count];

        // the filters; kept for the session
        private static int filter = -1; // a role, or -1 for all
        private static readonly TagFilter tagFilter = new TagFilter();
        private static readonly SBtn[] groupBtns = new SBtn[AircraftGroups.Count + 1]; // the first is ALL
        private static readonly SBtn[] rankBtns = new SBtn[AircraftRanks.Count];
        private static readonly SBtn[] nationBtns = new SBtn[AircraftTags.Nations.Length];
        private static readonly int[] nationSize = new int[AircraftTags.Nations.Length];
        private static int filtersFor = -1; // which filter buttons the rows are laid out for, as bits
        private const float FilterGap = 8f, FilterPad = 12f, BarsW = 34f;

        private static void BuildRoster(RectTransform p)
        {
            BuildFilters(p);

            // behind the tiles and the ranks
            rosterBack = MenuKit.Box(p, "RosterBack", Pad - 10f, GridY - 8f, S1LeftW + 20f, 100f, S.BoxBg).rectTransform;

            // tiles, scrolling; the height is set as the saved loadouts under them grow and shrink
            // the bar sits 10 right of the last tile column (ending at the column's edge), level with the tiles
            tilesScroll = Scroller(p, "Roster", Pad - GlowM, GridY - GlowV, S1LeftW + 2 * GlowM, 100f, out tilesContent,
                Pad + S1LeftW - 6f, GridY, 100f);
            for (int i = 0; i < rails.Length; i++) rails[i] = new Rail(tilesContent, i);
            noMatch = S.Label(p, "NoMatch", Fc.Text, 28, S.Dim, Pad, GridY, S1LeftW, 80, 0f, TextAlignmentOptions.Center);
            noMatch.text = "No aircraft match";
        }

        private static void DrawRoster(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            ReadRoster(F<List<AircraftSelectionButton>>(inv, "listAircraftButtons"), player);
            Craft picked = CraftOf(selected);
            if (picked?.family.name != null) lastPick[picked.family.name] = selected;

            Array.Clear(rankShown, 0, rankShown.Length);
            foreach (Family f in families)
            {
                f.listed.Clear();
                foreach (Craft c in f.all) if (Listed(c)) f.listed.Add(c);
                if (f.listed.Count == 0) continue;
                f.rank = Lowest(f.listed).rank;
                rankShown[f.rank]++;
            }
            float bottom = RosterLayout.Place(rankShown, TileCols, sizes, rankTop);
            DrawFilters(player);

            foreach (Rail r in rails) r.Begin();
            Array.Clear(rankShown, 0, rankShown.Length); // from here: the tiles placed so far
            float selectedY = -1f, tileW = ListTileW;
            int n = 0;
            foreach (Family f in families)
            {
                if (f.listed.Count == 0) continue;
                if (n >= tiles.Count) tiles.Add(new Tile(tilesContent, "Tile" + n, true));
                Tile t = tiles[n++];
                int at = rankShown[f.rank]++;
                float y = rankTop[f.rank] + sizes.head + at / TileCols * (sizes.tile + sizes.gap);
                t.rt.anchoredPosition = new Vector2(GlowM + RailW + at % TileCols * (tileW + TileGap), -GlowV - y);
                t.SetSize(tileW, sizes.tile);
                bool whole = RosterLayout.Whole(GlowV + y, GlowV + y + sizes.tile, tilesContent.anchoredPosition.y, tilesScroll.viewport.sizeDelta.y);
                Fade(t.group, whole);
                if (whole) rails[f.rank].Cover(y, y + sizes.tile);
                Craft face = Face(f, selected, player);
                if (face.def == selected) selectedY = y;
                t.Draw(face, player, selected, f.all.Count > 1 ? f.listed.Count : 0);
            }
            for (int i = 0; i < rails.Length; i++) rails[i].Draw(player.PlayerRank);
            for (int i = 0; i < tiles.Count; i++)
                if (tiles[i].rt.gameObject.activeSelf != i < n) tiles[i].rt.gameObject.SetActive(i < n);

            tilesContent.sizeDelta = new Vector2(S1LeftW + 2 * GlowM, bottom + 2 * GlowV);
            bool none = n == 0 && families.Count > 0;
            if (noMatch.gameObject.activeSelf != none) noMatch.gameObject.SetActive(none);
            if (selected != scrolledTo && selectedY >= 0f) { scrolledTo = selected; ShowTile(selectedY); }
        }

        /// <summary>Reads the game's list, without the variants their mods switch off, and sorts it into families.</summary>
        private static void ReadRoster(List<AircraftSelectionButton> buttons, Player player)
        {
            int count = buttons?.Count ?? 0;
            if (count == rosterButtons && Time.unscaledTime < nextRosterRead) return;
            rosterButtons = count;
            nextRosterRead = Time.unscaledTime + RosterRefresh;

            families.Clear();
            crafts.Clear();
            var named = new Dictionary<string, Family>();
            for (int i = 0; i < count; i++)
            {
                AircraftDefinition def = buttons[i] != null ? buttons[i].definition : null;
                if (def == null || crafts.ContainsKey(def) || !ModCompat.VariantSwitches.Offered(def, player)) continue;
                string name = AircraftSorting.FamilyOf(def);
                if (name == null || !named.TryGetValue(name, out Family f))
                {
                    families.Add(f = new Family { name = name });
                    if (name != null) named[name] = f;
                }
                var c = new Craft { def = def, family = f, tags = ModCompat.ModpackBalance.TagsOf(def.jsonKey), note = AircraftFamilies.Note(def.code, def.unitName), rank = AircraftRanks.Group(def.aircraftParameters.rankRequired) };
                f.all.Add(c);
                crafts[def] = c;
            }

            Array.Clear(roleSize, 0, roleSize.Length);
            Array.Clear(rankSize, 0, rankSize.Length);
            Array.Clear(nationSize, 0, nationSize.Length);
            var tilesIn = new int[AircraftRanks.Count];
            foreach (Family f in families)
            {
                int lead = AircraftFamilies.Lead(f.name, f.all.ConvertAll(c => c.def.code));
                f.lead = f.all[lead];
                f.all.RemoveAt(lead);
                f.all.Insert(0, f.lead); // the original first, then by price as the game sorts them
                f.role = (int)AircraftSorting.GroupOf(f.lead.def);
                roleSize[f.role]++;
                tilesIn[Lowest(f.all).rank]++;
                foreach (Craft c in f.all)
                {
                    rankSize[c.rank]++;
                    if (c.tags.Nation >= 0) nationSize[c.tags.Nation]++;
                }
            }
            List<Family> byRole = families.OrderBy(f => f.role).ToList(); // keeps the game's order, by price, within a role
            families.Clear();
            families.AddRange(byRole);
            LayOutFilters();
            // for the whole list, so that a filter doesn't change the tiles' size; and with room for one saved loadout if
            // that can be had, so that selecting an aircraft that has one doesn't either
            sizes = RosterLayout.Fit(tilesIn, TileCols, NormalSizes, TightSizes, GridHeight(SavedHeight(1)), GridHeight(SavedHeight(0)));
        }

        /// <summary>
        /// Fades a tile in while it is whole, else out, so that a list that scrolls never rests on half a row. The
        /// encyclopedia's list does the same, with its headings too.
        /// </summary>
        internal static void Fade(CanvasGroup g, bool whole)
        {
            g.alpha = Mathf.MoveTowards(g.alpha, whole ? 1f : 0f, Time.unscaledDeltaTime / RowFade);
            g.blocksRaycasts = whole;
        }

        private static Craft CraftOf(AircraftDefinition def) => def != null && crafts.TryGetValue(def, out Craft c) ? c : null;

        /// <summary>The one of a family's variants that decides its rank, the original if it can.</summary>
        private static Craft Lowest(List<Craft> of) => of[AircraftRanks.Lowest(of.ConvertAll(c => c.rank))];

        /// <summary>The variant a family's tile shows: the selected one, the last one picked, one the player owns, or the one it is listed by.</summary>
        private static Craft Face(Family f, AircraftDefinition selected, Player player)
        {
            if (f.listed.Count == 1) return f.listed[0];
            AircraftDefinition last = null;
            if (f.name != null) lastPick.TryGetValue(f.name, out last);
            Craft owned = null, picked = null;
            foreach (Craft c in f.listed)
            {
                if (c.def == selected) return c;
                if (c.def == last) picked = c;
                if (owned == null && player.OwnsAirframe(c.def, includeReserved: true)) owned = c;
            }
            return picked ?? owned ?? Lowest(f.listed);
        }

        /// <summary>In the list now: fits the search, or with none typed the chosen filters.</summary>
        private static bool Listed(Craft c) =>
            query.Length > 0 ? Matches(c.def) : (filter < 0 || c.family.role == filter) && tagFilter.Passes(c.tags, c.rank);

        /// <summary>Search: the typed text anywhere in the aircraft's code (F-4E) or name, any case.</summary>
        private static bool Matches(AircraftDefinition d)
        {
            return (d.code != null && d.code.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                || (d.unitName != null && d.unitName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>Scrolls just far enough to show the whole row at this height.</summary>
        private static void ShowTile(float y)
        {
            float shown = tilesScroll.viewport.sizeDelta.y, most = Mathf.Max(0f, tilesContent.sizeDelta.y - shown);
            float from = tilesContent.anchoredPosition.y;
            float to = Mathf.Clamp(Mathf.Clamp(from, y + sizes.tile + 2 * GlowV - shown, Mathf.Max(0f, y)), 0f, most);
            if (to == from) return;
            tilesScroll.StopMovement();
            tilesContent.anchoredPosition = new Vector2(tilesContent.anchoredPosition.x, to);
        }

        // ---------- ranks ----------

        /// <summary>
        /// A rank at the left of its tiles: its number, white once reached, gold for the player's own, faint with a padlock
        /// before. It is as tall as its rows that show, so it stays in view while the list scrolls.
        /// </summary>
        private class Rail
        {
            private readonly RectTransform rt;
            private readonly Image edge;
            private readonly TextMeshProUGUI word, number;
            private readonly GameObject padlock;
            private readonly int rank;
            private float top, bottom;

            public Rail(Transform parent, int rank)
            {
                this.rank = rank;
                rt = MenuKit.Box(parent, "Rank" + rank, 0, 0, RailBoxW, TileH, S.BoxBg).rectTransform;
                edge = MenuKit.Box(rt, "Edge", 0, 0, 4f, TileH, S.Line);
                word = S.Label(rt, "Word", Fc.Wide, 11, S.Dim, 4, 6, RailBoxW - 4f, 16, 0f, TextAlignmentOptions.Center);
                word.text = "RANK";
                number = S.Label(rt, "Number", Fc.Wide, 30, S.White, 4, 22, RailBoxW - 4f, 36, 0f, TextAlignmentOptions.Center);
                number.text = rank.ToString();
                padlock = MakePadlock(rt, (RailBoxW + 4f - 18f) * 0.5f, 57f);
            }

            public void Begin() { top = float.MaxValue; bottom = float.MinValue; }

            /// <summary>One of its tiles that shows, from top to bottom.</summary>
            public void Cover(float from, float to) { top = Mathf.Min(top, from); bottom = Mathf.Max(bottom, to); }

            public void Draw(int playerRank)
            {
                bool any = bottom > top;
                if (rt.gameObject.activeSelf != any) rt.gameObject.SetActive(any);
                if (!any) return;
                MenuKit.Move(rt, GlowM, GlowV + top, RailBoxW, bottom - top);
                edge.rectTransform.sizeDelta = new Vector2(4f, bottom - top);
                bool reached = playerRank >= rank, own = AircraftRanks.Group(playerRank) == rank;
                edge.color = own ? S.Gold : reached ? S.Body : S.Line;
                number.color = own ? S.Gold : reached ? S.White : S.Faint;
                word.color = reached ? S.Body : S.Faint;
                if (padlock.activeSelf == reached) padlock.SetActive(!reached);
            }
        }

        /// <summary>A padlock, its body and shackle drawn from bars: 18 wide, 24 high.</summary>
        private static GameObject MakePadlock(Transform parent, float x, float y)
        {
            RectTransform lk = MenuKit.TL(parent, "Lock", x, y, 18, 24);
            MenuKit.Box(lk, "Body", 0, 10, 18, 14, S.Dim);
            MenuKit.Box(lk, "L", 3, 2, 3, 9, S.Dim);
            MenuKit.Box(lk, "R", 12, 2, 3, 9, S.Dim);
            MenuKit.Box(lk, "Top", 3, 0, 12, 3, S.Dim);
            return lk.gameObject;
        }

        internal static string GroupName(int g) => ((AircraftGroup)g).ToString().ToUpperInvariant();

        // ---------- filters ----------

        /// <summary>ALL and one button per role; under them the ranks and, if a mod gives them, the nations.</summary>
        private static void BuildFilters(RectTransform p)
        {
            SBtn Make(string text, float y, Action click) => MakeBtn(p, "Filter " + text, Pad, y, FilterH, text, false, () =>
            {
                click();
                search.text = "";
                tilesScroll.verticalNormalizedPosition = 1f;
            }, 10f, 14f, 0.06f);

            groupBtns[0] = Make("ALL", FilterY, () => { filter = -1; tagFilter.Clear(); });
            for (int g = 0; g < AircraftGroups.Count; g++)
            {
                int group = g;
                groupBtns[g + 1] = Make(GroupName(g), FilterY, () => filter = group);
            }
            float y2 = FilterY + FilterH + FilterGap;
            for (int i = 0; i < rankBtns.Length; i++)
            {
                int rank = i;
                rankBtns[i] = Make("RANK " + rank, y2, () => tagFilter.ToggleRank(rank));
            }
            if (!Tagged) return;
            for (int i = 0; i < nationBtns.Length; i++)
            {
                int nation = i;
                nationBtns[i] = Make(AircraftTags.NationCodes[i], y2, () => tagFilter.ToggleNation(nation));
            }
        }

        /// <summary>Shows the filters that have aircraft and spreads them over the column.</summary>
        private static void LayOutFilters()
        {
            int bits = 0;
            void Has(int size) => bits = bits << 1 | (size > 0 ? 1 : 0);
            foreach (int size in roleSize) Has(size);
            foreach (int size in rankSize) Has(size);
            foreach (int size in nationSize) Has(size);
            if (bits == filtersFor) return;
            filtersFor = bits;

            SpreadFilters(Shown(groupBtns, i => i == 0 || roleSize[i - 1] > 0), Pad, S1LeftW, null);
            List<SBtn> ranks = Shown(rankBtns, i => rankSize[i] > 0);
            List<SBtn> nations = Tagged ? Shown(nationBtns, i => nationSize[i] > 0) : new List<SBtn>();
            if (nations.Count == 0) { SpreadFilters(ranks, Pad, S1LeftW, null); return; }
            // both share the row so that every button has the same margin round its text
            const float between = 24f;
            float room = S1LeftW - between, ranksText = TextAndGaps(ranks), text = ranksText + TextAndGaps(nations);
            float ranksW = ranksText + (room - text) * ranks.Count / (ranks.Count + nations.Count);
            SpreadFilters(ranks, Pad, ranksW, null);
            SpreadFilters(nations, Pad + ranksW + between, room - ranksW, null);
        }

        /// <summary>The width a row of filters needs without any margin inside its buttons.</summary>
        private static float TextAndGaps(List<SBtn> row)
        {
            float sum = FilterGap * (row.Count - 1);
            foreach (SBtn b in row) { b.label.fontSize = 14f; sum += S.Width(b.label); }
            return sum;
        }

        private static List<SBtn> Shown(SBtn[] buttons, Func<int, bool> any)
        {
            var shown = new List<SBtn>();
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i].rt.gameObject.SetActive(any(i));
                if (any(i)) shown.Add(buttons[i]);
            }
            return shown;
        }

        /// <summary>
        /// Lays buttons side by side over a width, each as wide as its text and an equal margin. When that gets tight the
        /// tier bars go first, then the text gets smaller.
        /// </summary>
        internal static void SpreadFilters(List<SBtn> row, float x, float width, RectTransform[] bars, float most = 14f, float least = 11f)
        {
            if (row.Count == 0) return;
            float room = width - FilterGap * (row.Count - 1), text = 0f, size = most;
            float Measure()
            {
                float sum = 0f;
                foreach (SBtn b in row) { b.label.fontSize = size; sum += S.Width(b.label); }
                return sum;
            }
            text = Measure();
            bool withBars = bars != null && text + row.Count * (BarsW + FilterPad) <= room;
            while (!withBars && size > least && text + row.Count * FilterPad > room) { size -= 1f; text = Measure(); }
            if (bars != null) foreach (RectTransform b in bars) b.gameObject.SetActive(withBars);

            float extra = withBars ? BarsW : 0f, pad = (room - text) / row.Count - extra;
            foreach (SBtn b in row)
            {
                float w = S.Width(b.label) + pad + extra;
                b.rt.anchoredPosition = new Vector2(x, b.rt.anchoredPosition.y);
                float h = b.rt.sizeDelta.y;
                b.rt.sizeDelta = new Vector2(w, h);
                b.label.rectTransform.sizeDelta = new Vector2(w - extra, h);
                if (withBars) ((RectTransform)b.rt.Find(SignalName)).anchoredPosition = new Vector2(w - extra - pad * 0.5f + 6f, 0f);
                x += w + FilterGap;
            }
        }

        /// <summary>Typing searches every aircraft, so the filters rest meanwhile.</summary>
        private static void DrawFilters(Player player)
        {
            bool resting = query.Length > 0;
            void Draw(SBtn b, bool on, bool faint = false)
            {
                Paint(b, true);
                b.neon.SetGold(on);
                b.label.color = on ? S.Gold : b.hit.hover ? S.White : faint ? S.Dim : S.Body;
            }
            Draw(groupBtns[0], !resting && filter < 0 && !tagFilter.Any);
            for (int g = 0; g < AircraftGroups.Count; g++) Draw(groupBtns[g + 1], !resting && filter == g);
            for (int i = 0; i < rankBtns.Length; i++) Draw(rankBtns[i], !resting && tagFilter.HasRank(i), faint: player.PlayerRank < i);
            if (!Tagged) return;
            for (int i = 0; i < nationBtns.Length; i++) Draw(nationBtns[i], !resting && tagFilter.HasNation(i));
        }

        // ---------- a tile ----------

        /// <summary>
        /// One aircraft: in the list with its icon, nation and, for a family, the number of variants; in the variants' strip
        /// (HangarVariants) with a note instead of the icon.
        /// </summary>
        private class Tile
        {
            public readonly RectTransform rt;
            public readonly CanvasGroup group;
            private readonly Image icon, ownedChip, supplyChip, familyChip;
            private readonly Neon neon;
            private readonly GameObject lockIcon;
            private readonly TextMeshProUGUI code, note, nation, owned, supply, variants;
            private readonly Image[] bars;
            private readonly Hit hit;
            private AircraftDefinition def;
            private float width, height;

            public Tile(Transform parent, string name, bool inList)
            {
                Image bg = MenuKit.Box(parent, name, 0, 0, TileW, TileH, Color.clear);
                rt = bg.rectTransform;
                group = rt.gameObject.AddComponent<CanvasGroup>();
                hit = MenuKit.Hit(bg, () =>
                {
                    var inv = F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu");
                    if (inv != null && def != null) inv.SetSelectedType(def);
                });
                neon = Neon.Add(rt, behind: true);
                neon.SetFill(S.BoxBg);

                code = Cut(rt, "Code", Fc.TextMedium, 28, S.White, 16, 2, 10, 46);
                if (inList)
                {
                    icon = MenuKit.Box(rt, "Icon", 40, Tagged ? 5 : 9, TileW - 80, 46, S.Body);
                    icon.preserveAspect = true;
                    familyChip = Chip(rt, "Variants", S.Line, S.White, out variants);
                    familyChip.rectTransform.anchoredPosition = new Vector2(8f, -8f);
                    if (Tagged) nation = S.Label(rt, "Nation", Fc.Text, 18, S.Dim, TileW - 56, TileH - 41, 42, 24, 0f, TextAlignmentOptions.MidlineRight);
                }
                else note = Cut(rt, "Note", Fc.Text, 20, S.Dim, 16, 44, 10, 26);
                if (Tagged) bars = MakeBars(rt);

                ownedChip = Chip(rt, "Owned", S.Gold, S.Black, out owned);
                supplyChip = Chip(rt, "Supply", S.Blue, S.Blue, out supply);

                if (!inList) lockIcon = MakePadlock(rt, TileW - 30, 10); // in the list the rank beside the tiles has it
                SetSize(TileW, TileH);
            }

            private static Image Chip(Transform parent, string name, Color fill, Color textColor, out TextMeshProUGUI text)
            {
                Image chip = MenuKit.Box(parent, name, 0, 8, 28, 28, fill);
                text = S.Label(chip.transform, "N", Fc.TextBold, 20, textColor, 0, 0, 10, 10, 0f, TextAlignmentOptions.Center);
                Ui.Fill(text.rectTransform);
                return chip;
            }

            /// <summary>Sets a chip's text, as wide as it needs, or hides it (null). Returns the width it takes.</summary>
            private static float SetChip(Image chip, TextMeshProUGUI label, string text)
            {
                if (chip.gameObject.activeSelf != (text != null)) chip.gameObject.SetActive(text != null);
                if (text == null) return 0f;
                Ui.SetText(label, text);
                float w = Mathf.Max(28f, S.Width(label) + 14f);
                chip.rectTransform.sizeDelta = new Vector2(w, 28f);
                return w;
            }

            public void SetSize(float w, float h)
            {
                if (w == width && h == height) return;
                width = w;
                height = h;
                rt.sizeDelta = new Vector2(w, h);
                if (icon != null) // in the list: the icon takes what the code under it leaves
                {
                    icon.rectTransform.sizeDelta = new Vector2(w - 80f, h - 50f);
                    code.rectTransform.anchoredPosition = new Vector2(16f, -(h - (Tagged ? 53f : 45f)));
                    if (nation != null) nation.rectTransform.anchoredPosition = new Vector2(w - 56f, -(h - 41f));
                }
                code.rectTransform.sizeDelta = new Vector2(note != null ? w - 80f : nation != null ? w - 58f : w - 24f, 46f);
                if (note != null) note.rectTransform.sizeDelta = new Vector2(w - 28f, 26f);
                if (lockIcon != null) ((RectTransform)lockIcon.transform).anchoredPosition = new Vector2(w - 30f, -10f);
                if (bars == null) return;
                float each = (w - 28f - (bars.Length - 1) * 4f) / bars.Length;
                for (int i = 0; i < bars.Length; i++) MenuKit.Move(bars[i].rectTransform, 14f + i * (each + 4f), h - 13f, each, 5f);
            }

            /// <param name="familySize">How many of the family the list has, 0 for an aircraft without variants.</param>
            /// <param name="filteredOut">The search or the filters leave this one out: shown faintly.</param>
            public void Draw(Craft c, Player player, AircraftDefinition selected, int familySize = 0, bool filteredOut = false)
            {
                if (def != c.def)
                {
                    def = c.def;
                    if (icon != null) icon.sprite = Ui.LineIcon(def.mapIcon, onlyOnBlack: true); // a few map icons sit on black
                    code.text = def.code;
                }
                bool sel = def == selected, reserved = player.PossessesReservedAirframe(def);
                int rank = def.aircraftParameters.rankRequired;
                bool atBase = menu.CanFlyAircraft(def), rankLocked = player.PlayerRank < rank;
                int stock = player.HQ != null ? player.HQ.GetUnitSupply(def) : 0;
                int have = player.OwnedAirframeTypeCount(def, includeReserved: true);
                bool reach = AircraftRanks.InReach(atBase, have > 0, player.PlayerRank, rank, player.Allocation, def.value);
                bool bright = sel || (!filteredOut && reach);

                neon.SetFill(hit.hover && !sel ? S.Hover : S.BoxBg);
                neon.SetGold(sel);
                code.color = bright ? S.White : S.Faint;
                if (note != null) { Ui.SetText(note, c.note); note.color = bright ? S.Dim : S.Faint; }
                if (nation != null) { Ui.SetText(nation, c.tags.NationCode); nation.color = bright ? S.Dim : S.Faint; }
                if (bars != null) LightBars(bars, c.tags.LitBars, sel ? S.Gold : bright ? S.Dim : S.Faint);

                // the stock, or before its rank what it costs: that is the other way to get it
                bool price = rankLocked && note == null && have == 0, lit = price ? reach : stock > 0;
                float w = SetChip(supplyChip, supply, price ? AircraftRanks.Price(def.value) : rankLocked && note != null ? null : stock.ToString());
                supplyChip.rectTransform.anchoredPosition = new Vector2(width - 8f - w, -8f);
                supplyChip.color = lit ? MenuKit.A(S.Blue, 0.22f) : MenuKit.A(S.White, 0.08f);
                supply.color = lit ? S.Blue : S.Dim;
                if (lockIcon != null && lockIcon.activeSelf != rankLocked) lockIcon.SetActive(rankLocked);

                string mine = reserved ? "R" : have > 0 ? have.ToString() : null;
                if (note != null) // next to the supply, or the padlock in its place
                {
                    float right = width - 8f - (rankLocked ? 28f : w) - 6f;
                    ownedChip.rectTransform.anchoredPosition = new Vector2(right - SetChip(ownedChip, owned, mine), -8f);
                    return;
                }
                float left = 8f, family = SetChip(familyChip, variants, familySize > 0 ? "×" + familySize : null);
                if (family > 0f) left += family + 4f;
                ownedChip.rectTransform.anchoredPosition = new Vector2(left, -8f);
                float taken = SetChip(ownedChip, owned, mine);
                icon.color = sel ? S.Gold : bright ? S.Body : S.Faint;
                // both chips on the left: the icon moves over
                icon.rectTransform.anchoredPosition = new Vector2(family > 0f && taken > 0f ? 58f : 40f, icon.rectTransform.anchoredPosition.y);
            }
        }
    }
}

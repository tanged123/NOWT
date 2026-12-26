using System;
using System.Collections.Generic;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The aircraft list of hangar step 1: tiles under their groups' headings (AircraftGroups, RosterLayout), one for each
    /// family of variants (AircraftFamilies), and the filters over it by group, tier and nation (AircraftTags). A family's
    /// tile shows one of its variants, its face; clicking it selects that one, and HangarVariants then offers the others.
    /// </summary>
    internal static partial class HangarScreen
    {
        /// <summary>One aircraft the player may pick.</summary>
        private class Craft
        {
            public AircraftDefinition def;
            public AircraftTags tags;
            public string note; // what sets it apart from its family
            public Family family;
        }

        /// <summary>Aircraft that share a tile: a family of variants, or a single aircraft.</summary>
        private class Family
        {
            public string name; // null for an aircraft without a family
            public int group;
            public Craft lead;
            public readonly List<Craft> all = new List<Craft>();
            public readonly List<Craft> listed = new List<Craft>(); // the ones the search and the filters let through
        }

        // a list that nearly fits is tightened until it does (RosterLayout.Fit), at most to the second
        private static readonly RosterSizes NormalSizes = new RosterSizes(HeadH, TileH, TileGap), TightSizes = new RosterSizes(30f, 84f, 6f);
        private static RosterSizes sizes = NormalSizes;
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

        // the groups: the headings and the filter over the list
        private static readonly RectTransform[] heads = new RectTransform[AircraftGroups.Count];
        private static readonly RectTransform[] headRules = new RectTransform[AircraftGroups.Count];
        private static readonly CanvasGroup[] headGroups = new CanvasGroup[AircraftGroups.Count];
        private static readonly TextMeshProUGUI[] headCounts = new TextMeshProUGUI[AircraftGroups.Count];
        private static readonly int[] groupSize = new int[AircraftGroups.Count], groupShown = new int[AircraftGroups.Count];
        private static readonly GroupPlace[] groupPlace = new GroupPlace[AircraftGroups.Count];

        // the filters; kept for the session
        private static int filter = -1; // a group, or -1 for all
        private static readonly TagFilter tagFilter = new TagFilter();
        private static readonly SBtn[] groupBtns = new SBtn[AircraftGroups.Count + 1]; // the first is ALL
        private static readonly SBtn[] tierBtns = new SBtn[AircraftTags.Tiers.Length];
        private static readonly SBtn[] nationBtns = new SBtn[AircraftTags.Nations.Length];
        private static readonly int[] tierSize = new int[AircraftTags.Tiers.Length], nationSize = new int[AircraftTags.Nations.Length];
        private static readonly RectTransform[] tierBars = new RectTransform[AircraftTags.Tiers.Length];
        private static int filtersFor = -1; // which filter buttons the rows are laid out for, as bits
        private const float FilterGap = 8f, FilterPad = 12f, BarsW = 34f;

        private static void BuildRoster(RectTransform p)
        {
            BuildFilters(p);

            // behind the group headings, which have no box of their own
            rosterBack = MenuKit.Box(p, "RosterBack", Pad - 10f, GridY - 8f, S1LeftW + 20f, 100f, S.BoxBg).rectTransform;

            // tiles, scrolling; the height is set as the saved loadouts under them grow and shrink
            // the bar sits 10 right of the last tile column (ending at the column's edge), level with the tiles
            tilesScroll = Scroller(p, "Roster", Pad - GlowM, GridY - GlowV, S1LeftW + 2 * GlowM, 100f, out tilesContent,
                Pad + S1LeftW - 6f, GridY, 100f);
            for (int g = 0; g < AircraftGroups.Count; g++) MakeHead(g);
            noMatch = S.Label(p, "NoMatch", Fc.Text, 28, S.Dim, Pad, GridY, S1LeftW, 80, 0f, TextAlignmentOptions.Center);
            noMatch.text = "No aircraft match";
        }

        private static void DrawRoster(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            ReadRoster(F<List<AircraftSelectionButton>>(inv, "listAircraftButtons"), player);
            Craft picked = CraftOf(selected);
            if (picked?.family.name != null) lastPick[picked.family.name] = selected;

            Array.Clear(groupShown, 0, groupShown.Length);
            foreach (Family f in families)
            {
                f.listed.Clear();
                foreach (Craft c in f.all) if (Listed(c)) f.listed.Add(c);
                if (f.listed.Count > 0) groupShown[f.group]++;
            }
            float bottom = RosterLayout.Place(groupShown, TileCols, sizes, groupPlace);
            DrawHeads();
            DrawFilters();

            Array.Clear(groupShown, 0, groupShown.Length); // from here: the tiles placed so far
            float selectedY = -1f;
            int n = 0;
            foreach (Family f in families)
            {
                if (f.listed.Count == 0) continue;
                if (n >= tiles.Count) tiles.Add(new Tile(tilesContent, "Tile" + n, true));
                Tile t = tiles[n++];
                GroupPlace place = groupPlace[f.group];
                int at = groupShown[f.group]++;
                float y = place.y + sizes.head + at / place.columns * (sizes.tile + sizes.gap);
                t.rt.anchoredPosition = new Vector2(GlowM + (place.column + at % place.columns) * (TileW + TileGap), -GlowV - y);
                t.SetSize(TileW, sizes.tile);
                ShowIfWhole(t.group, y, y + sizes.tile);
                Craft face = Face(f, selected, player);
                if (face.def == selected) selectedY = y;
                t.Draw(face, player, selected, f.all.Count > 1 ? f.listed.Count : 0);
            }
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
                var c = new Craft { def = def, family = f, tags = ModCompat.ModpackBalance.TagsOf(def.jsonKey), note = AircraftFamilies.Note(def.code, def.unitName) };
                f.all.Add(c);
                crafts[def] = c;
            }

            Array.Clear(groupSize, 0, groupSize.Length);
            Array.Clear(tierSize, 0, tierSize.Length);
            Array.Clear(nationSize, 0, nationSize.Length);
            foreach (Family f in families)
            {
                int lead = AircraftFamilies.Lead(f.name, f.all.ConvertAll(c => c.def.code));
                f.lead = f.all[lead];
                f.all.RemoveAt(lead);
                f.all.Insert(0, f.lead); // the original first, then by price as the game sorts them
                f.group = (int)AircraftSorting.GroupOf(f.lead.def);
                groupSize[f.group]++;
                foreach (Craft c in f.all)
                {
                    if (c.tags.Tier >= 0) tierSize[c.tags.Tier]++;
                    if (c.tags.Nation >= 0) nationSize[c.tags.Nation]++;
                }
            }
            LayOutFilters();
            // for the whole list, so that a filter doesn't change the tiles' size; and with room for one saved loadout if
            // that can be had, so that selecting an aircraft that has one doesn't either
            sizes = RosterLayout.Fit(groupSize, TileCols, NormalSizes, TightSizes, GridHeight(SavedHeight(1)), GridHeight(SavedHeight(0)));
        }

        /// <summary>
        /// Fades out what the list's edge would cut, so that a list that scrolls never rests on half a row. The heights are
        /// from the first heading's top.
        /// </summary>
        private static void ShowIfWhole(CanvasGroup g, float top, float bottom)
        {
            Fade(g, RosterLayout.Whole(GlowV + top, GlowV + bottom, tilesContent.anchoredPosition.y, tilesScroll.viewport.sizeDelta.y));
        }

        /// <summary>Fades a tile or heading in while it is whole, else out. The encyclopedia's list does the same.</summary>
        internal static void Fade(CanvasGroup g, bool whole)
        {
            g.alpha = Mathf.MoveTowards(g.alpha, whole ? 1f : 0f, Time.unscaledDeltaTime / RowFade);
            g.blocksRaycasts = whole;
        }

        private static Craft CraftOf(AircraftDefinition def) => def != null && crafts.TryGetValue(def, out Craft c) ? c : null;

        /// <summary>The variant a family's tile shows: the selected one, the last one picked, one the player owns, or the original.</summary>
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
            return picked ?? owned ?? f.listed[0]; // the original is the first, unless it is filtered out
        }

        /// <summary>In the list now: fits the search, or with none typed the chosen filters.</summary>
        private static bool Listed(Craft c) =>
            query.Length > 0 ? Matches(c.def) : (filter < 0 || c.family.group == filter) && tagFilter.Passes(c.tags);

        /// <summary>Search: the typed text anywhere in the aircraft's code (F-4E) or name, any case.</summary>
        private static bool Matches(AircraftDefinition d)
        {
            return (d.code != null && d.code.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                || (d.unitName != null && d.unitName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>Scrolls just far enough to show the whole row at this height (and its group's heading).</summary>
        private static void ShowTile(float y)
        {
            float shown = tilesScroll.viewport.sizeDelta.y, most = Mathf.Max(0f, tilesContent.sizeDelta.y - shown);
            float from = tilesContent.anchoredPosition.y;
            float to = Mathf.Clamp(Mathf.Clamp(from, y + sizes.tile + 2 * GlowV - shown, Mathf.Max(0f, y - sizes.head)), 0f, most);
            if (to == from) return;
            tilesScroll.StopMovement();
            tilesContent.anchoredPosition = new Vector2(tilesContent.anchoredPosition.x, to);
        }

        // ---------- headings ----------

        /// <summary>A group's heading in the list: its name, how many tiles it shows, and a rule to its last column.</summary>
        private static void MakeHead(int g)
        {
            RectTransform rt = MenuKit.TL(tilesContent, "Head" + g, 0, 0, S1LeftW, HeadH);
            var name = Lbl(rt, GroupName(g), 2, 5);
            float x = 2f + S.Width(name) + 14f;
            headCounts[g] = S.Label(rt, "N", Fc.TextBold, 20, S.Body, x, 5, 40, 24);
            headRules[g] = MenuKit.Box(rt, "Rule", x + 38f, 17f, 10f, 2f, S.Line).rectTransform;
            heads[g] = rt;
            headGroups[g] = rt.gameObject.AddComponent<CanvasGroup>();
        }

        private static void DrawHeads()
        {
            for (int g = 0; g < heads.Length; g++)
            {
                bool any = groupShown[g] > 0;
                if (heads[g].gameObject.activeSelf != any) heads[g].gameObject.SetActive(any);
                if (!any) continue;
                GroupPlace place = groupPlace[g];
                heads[g].anchoredPosition = new Vector2(GlowM + place.column * (TileW + TileGap), -GlowV - place.y);
                ShowIfWhole(headGroups[g], place.y, place.y + sizes.head + sizes.tile); // not without its first row
                Ui.SetText(headCounts[g], groupShown[g].ToString());
                float w = place.columns * (TileW + TileGap) - TileGap;
                headRules[g].sizeDelta = new Vector2(Mathf.Max(0f, w - headRules[g].anchoredPosition.x), 2f);
            }
        }

        internal static string GroupName(int g) => ((AircraftGroup)g).ToString().ToUpperInvariant();

        // ---------- filters ----------

        /// <summary>ALL and one button per group; under them, if a mod gives them, the tiers and the nations.</summary>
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
            if (!Tagged) return;
            float y2 = FilterY + FilterH + FilterGap;
            for (int i = 0; i < tierBtns.Length; i++)
            {
                int tier = i;
                tierBtns[i] = Make(AircraftTags.TierLabels[i], y2, () => tagFilter.ToggleTier(tier));
                tierBars[i] = MakeSignal(tierBtns[i].rt, AircraftTags.LitFor(i));
            }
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
            foreach (int size in groupSize) Has(size);
            foreach (int size in tierSize) Has(size);
            foreach (int size in nationSize) Has(size);
            if (bits == filtersFor) return;
            filtersFor = bits;

            SpreadFilters(Shown(groupBtns, i => i == 0 || groupSize[i - 1] > 0), Pad, S1LeftW, null);
            if (!Tagged) return;
            const float share = 0.73f, between = 24f; // the tiers' part of the row
            SpreadFilters(Shown(tierBtns, i => tierSize[i] > 0), Pad, S1LeftW * share - between, tierBars);
            SpreadFilters(Shown(nationBtns, i => nationSize[i] > 0), Pad + S1LeftW * share, S1LeftW * (1f - share), null);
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
        internal static void SpreadFilters(List<SBtn> row, float x, float width, RectTransform[] bars)
        {
            if (row.Count == 0) return;
            float room = width - FilterGap * (row.Count - 1), text = 0f, size = 14f;
            float Measure()
            {
                float sum = 0f;
                foreach (SBtn b in row) { b.label.fontSize = size; sum += S.Width(b.label); }
                return sum;
            }
            text = Measure();
            bool withBars = bars != null && text + row.Count * (BarsW + FilterPad) <= room;
            while (!withBars && size > 11f && text + row.Count * FilterPad > room) { size -= 1f; text = Measure(); }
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
        private static void DrawFilters()
        {
            bool resting = query.Length > 0;
            void Draw(SBtn b, bool on)
            {
                Paint(b, true);
                b.neon.SetGold(on);
                b.label.color = on ? S.Gold : b.hit.hover ? S.White : S.Body;
            }
            Draw(groupBtns[0], !resting && filter < 0 && !tagFilter.Any);
            for (int g = 0; g < AircraftGroups.Count; g++) Draw(groupBtns[g + 1], !resting && filter == g);
            if (!Tagged) return;
            for (int i = 0; i < tierBtns.Length; i++) Draw(tierBtns[i], !resting && tagFilter.HasTier(i));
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
                    if (Tagged) nation = S.Label(rt, "Nation", Fc.Text, 18, S.Dim, TileW - 48, TileH - 41, 34, 24, 0f, TextAlignmentOptions.MidlineRight);
                }
                else note = Cut(rt, "Note", Fc.Text, 20, S.Dim, 16, 44, 10, 26);
                if (Tagged) bars = MakeBars(rt);

                ownedChip = Chip(rt, "Owned", S.Gold, S.Black, out owned);
                supplyChip = Chip(rt, "Supply", S.Blue, S.Blue, out supply);

                // padlock (rank lock): body and shackle drawn from bars
                RectTransform lk = MenuKit.TL(rt, "Lock", TileW - 30, 10, 18, 24);
                MenuKit.Box(lk, "Body", 0, 10, 18, 14, S.Dim);
                MenuKit.Box(lk, "L", 3, 2, 3, 9, S.Dim);
                MenuKit.Box(lk, "R", 12, 2, 3, 9, S.Dim);
                MenuKit.Box(lk, "Top", 3, 0, 12, 3, S.Dim);
                lockIcon = lk.gameObject;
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
                    if (nation != null) nation.rectTransform.anchoredPosition = new Vector2(w - 48f, -(h - 41f));
                }
                code.rectTransform.sizeDelta = new Vector2(note != null ? w - 80f : nation != null ? w - 62f : w - 24f, 46f);
                if (note != null) note.rectTransform.sizeDelta = new Vector2(w - 28f, 26f);
                ((RectTransform)lockIcon.transform).anchoredPosition = new Vector2(w - 30f, -10f);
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
                bool bright = sel || (!filteredOut && menu.CanFlyAircraft(def));
                bool rankLocked = player.PlayerRank < def.aircraftParameters.rankRequired;
                int stock = player.HQ != null ? player.HQ.GetUnitSupply(def) : 0;
                int have = player.OwnedAirframeTypeCount(def, includeReserved: true);

                neon.SetFill(hit.hover && !sel ? HoverFill : S.BoxBg);
                neon.SetGold(sel);
                code.color = bright ? S.White : S.Faint;
                if (note != null) { Ui.SetText(note, c.note); note.color = bright ? S.Dim : S.Faint; }
                if (nation != null) { Ui.SetText(nation, c.tags.NationCode); nation.color = bright ? S.Dim : S.Faint; }
                if (bars != null) LightBars(bars, c.tags.LitBars, sel ? S.Gold : bright ? S.Dim : S.Faint);

                float w = SetChip(supplyChip, supply, rankLocked ? null : stock.ToString());
                supplyChip.rectTransform.anchoredPosition = new Vector2(width - 8f - w, -8f);
                supplyChip.color = stock > 0 ? MenuKit.A(S.Blue, 0.22f) : MenuKit.A(S.White, 0.08f);
                supply.color = stock > 0 ? S.Blue : S.Dim;
                if (lockIcon.activeSelf != rankLocked) lockIcon.SetActive(rankLocked);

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

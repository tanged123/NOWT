using System;
using System.Collections.Generic;
using NuclearOption.Social;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Hangar step 1, Aircraft: on the left the search, the group filter and the roster tiles under their groups'
    /// headings (AircraftGroups), down to the saved loadouts, which take only the height they need; the aircraft shows on the right, over a strip with the name,
    /// the description (fixed size, scrolls), the figures and Requisition / Purchase / Sell.
    /// </summary>
    internal static partial class HangarScreen
    {
        // the roster keeps its share of the screen, so a wider one gets more tiles in a row
        private static int TileCols => WideLayout.Columns(W * 0.355f, TileW, TileGap, 6);
        private static float S1LeftW => TileCols * TileW + (TileCols - 1) * TileGap + 16f;
        private static float S1RightX => Pad + S1LeftW + Gap;
        private static float S1RightW => W - Pad - S1RightX;
        private const float TileW = 177f, TileH = 96f, TileGap = 10f, HeadH = 40f, FilterY = BodyY + 68f + 14f, FilterH = 48f, GridY = FilterY + FilterH + 14f;
        private const float GlowM = 22f, GlowV = 10f; // the roster's clip reaches this far round the tiles so their glow shows (less than a row gap up and down, or the next row peeks in)
        // the information box is a low strip along the bottom, so the aircraft has the height above it: name and
        // description on the left, figures and buttons on the right
        private const float S1Bottom = BodyY + BodyH, InfoH = 364f, InfoY = S1Bottom - InfoH;
        private const float NameY = InfoY + 12f, AboutY = NameY + 80f, AboutH = S1Bottom - 20f - AboutY;
        private const float StatY = InfoY + 28f, BuyY = S1Bottom - 20f - BtnH;
        /// <summary>The figures' and buttons' side: five figures wide, and with room for the buttons' full labels on a wider screen.</summary>
        private static float FiguresW => 1060f + Mathf.Min(ExtraW, 300f);
        private static bool ShortLabels => FiguresW < 1360f;
        private static float FiguresX => W - Pad - FiguresW;
        private static float AboutW => S1RightW - FiguresW - 48f;

        private static TMP_InputField search;
        private static string query = "";
        private static RectTransform tilesContent, rosterBack;
        private static ScrollRect tilesScroll;
        private static TextMeshProUGUI noMatch;
        private static readonly List<Tile> tiles = new List<Tile>();
        private static TextMeshProUGUI acName, about, playerLine;
        private static RectTransform aboutContent;
        private static ScrollRect aboutScroll;
        private static readonly TextMeshProUGUI[] statVals = new TextMeshProUGUI[5];
        private static TextMeshProUGUI pwLabel;
        private static SBtn requestBtn, buyBtn, sellBtn, backBtn, toLoadoutBtn;

        // the groups: which one each aircraft is in, the headings and the filter over the list
        private static readonly Dictionary<AircraftDefinition, AircraftGroup> groupOf = new Dictionary<AircraftDefinition, AircraftGroup>();
        private static Dictionary<string, AircraftGroup> ownGroups;
        private static string ownGroupsText;
        private static readonly RectTransform[] heads = new RectTransform[AircraftGroups.Count];
        private static readonly TextMeshProUGUI[] headCounts = new TextMeshProUGUI[AircraftGroups.Count];
        private static readonly SBtn[] filters = new SBtn[AircraftGroups.Count + 1]; // the first is ALL
        private static readonly int[] groupSize = new int[AircraftGroups.Count], groupShown = new int[AircraftGroups.Count];
        private static readonly float[] groupY = new float[AircraftGroups.Count];
        private static int filter = -1; // a group, or -1 for all; kept for the session
        private static AircraftDefinition scrolledTo;

        private class Tile
        {
            public RectTransform rt;
            public Image bg, icon, ownedChip, supplyChip;
            public Neon neon;
            public GameObject lockIcon;
            public TextMeshProUGUI code, owned, supply;
            public Hit hit;
            public AircraftDefinition def;
        }

        private static void BuildAircraftStep(RectTransform p)
        {
            // search
            Image field = MenuKit.Box(p, "Search", Pad, BodyY, S1LeftW, 68, Color.clear);
            field.raycastTarget = true;
            Neon.Add(field.transform, behind: true).SetFill(S.BoxBg);
            RectTransform area = Ui.Rect("Text Area", field.transform);
            Ui.Fill(area, 24, 4, 24, 4);
            area.gameObject.AddComponent<RectMask2D>();
            var ph = S.Label(area, "Placeholder", Fc.Text, 28, S.Dim, 0, 0, 10, 10);
            Ui.Fill(ph.rectTransform);
            ph.text = "Search aircraft";
            var txt = S.Label(area, "Text", Fc.Text, 28, S.White, 0, 0, 10, 10);
            Ui.Fill(txt.rectTransform);
            search = field.gameObject.AddComponent<TMP_InputField>();
            search.textViewport = area;
            search.textComponent = txt;
            search.placeholder = ph;
            search.fontAsset = S.FontFor(Fc.Text);
            search.pointSize = 28;
            search.caretColor = S.Gold;
            search.selectionColor = MenuKit.A(S.Gold, 0.35f);
            search.lineType = TMP_InputField.LineType.SingleLine;
            search.onValueChanged.AddListener(s =>
            {
                query = (s ?? "").Trim();
                if (tilesScroll != null) tilesScroll.verticalNormalizedPosition = 1f;
            });

            BuildFilters(p);

            // behind the group headings, which have no box of their own
            rosterBack = MenuKit.Box(p, "RosterBack", Pad - 10f, GridY - 8f, S1LeftW + 20f, 100f, S.BoxBg).rectTransform;

            // tiles, scrolling; the height is set as the saved loadouts under them grow and shrink
            // the bar sits 10 right of the last tile column (ending at the column's edge), level with the tiles
            tilesScroll = Scroller(p, "Roster", Pad - GlowM, GridY - GlowV, S1LeftW + 2 * GlowM, 100f, out tilesContent,
                Pad + S1LeftW - 6f, GridY, 100f);
            for (int g = 0; g < AircraftGroups.Count; g++) heads[g] = MakeHead(g);
            noMatch = S.Label(p, "NoMatch", Fc.Text, 28, S.Dim, Pad, GridY, S1LeftW, 80, 0f, TextAlignmentOptions.Center);
            noMatch.text = "No aircraft match";
            BuildSavedList(p);

            // right: name, description, figures, buttons (open above them: the game's own hangar view)
            RectTransform view = SBox(p, "AboutBox", S1RightX - 16f, InfoY, S1RightW + 32f, InfoH);
            NeonOf(view).SetFill(OverView);
            acName = S.Label(p, "Name", Fc.Wide, 52, S.White, S1RightX, NameY, AboutW, 68, 0.06f);
            acName.enableAutoSizing = true;
            acName.fontSizeMin = 26f;
            acName.fontSizeMax = 52f;
            aboutScroll = Scroller(p, "About", S1RightX, AboutY, AboutW, AboutH, out aboutContent);
            about = S.Label(aboutContent, "Text", Fc.Text, 28, S.Body, 0, 0, AboutW - 24, 10, 0f, TextAlignmentOptions.TopLeft);
            about.enableWordWrapping = true;
            about.lineSpacing = -8f;

            string[] labels = { "VALUE", "PAYLOAD", "P/W", "RCS", "OWNED" };
            for (int i = 0; i < 5; i++)
            {
                var l = Lbl(p, labels[i], FiguresX + i * 206, StatY, 196);
                if (i == 2) pwLabel = l;
                statVals[i] = Cut(p, "Stat" + i, Fc.TextMedium, 30, S.White, FiguresX + i * 206, StatY + 26f, 196, 48);
            }

            var inv = (Func<AircraftInventoryMenu>)(() => F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu"));
            requestBtn = MakeBtn(p, "Requisition", FiguresX, BuyY, BtnH, "REQUISITION", false, () => Press(F<Button>(inv(), "requestButton")));
            buyBtn = MakeBtn(p, "Purchase", FiguresX, BuyY, BtnH, "PURCHASE", false, () => Press(F<Button>(inv(), "buyButton")));
            sellBtn = MakeBtn(p, "Sell", FiguresX, BuyY, BtnH, "SELL", false, () => Press(F<Button>(inv(), "sellButton")));

            // footer
            backBtn = MakeBtn(p, "Back", Pad, FootY, BtnH, "‹ BACK", false, () => menu.ReturnToMap());
            playerLine = S.Label(p, "Player", Fc.Wide, 20, S.Dim, Pad + backBtn.rt.sizeDelta.x + Gap, FootY, 760, BtnH, 0.14f);
            toLoadoutBtn = MakeBtn(p, "ToLoadout", 0, FootY, BtnH, "NEXT: LOADOUT", true, () => GoTo(1), shape: Shape.Next);
            toLoadoutBtn.rt.anchoredPosition = new Vector2(W - Pad - toLoadoutBtn.rt.sizeDelta.x, -FootY);
        }

        private static void DrawAircraft(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            float gridH = DrawSavedList(selected) - 20f - GridY;
            rosterBack.sizeDelta = new Vector2(S1LeftW + 20f, gridH + 16f);
            tilesScroll.viewport.sizeDelta = new Vector2(S1LeftW + 2 * GlowM, gridH + 2 * GlowV);
            ((RectTransform)tilesScroll.verticalScrollbar.transform).sizeDelta = new Vector2(6f, gridH);
            DrawTiles(inv, player, selected);

            // name: the code big, the rest of the name small in gold ("CI-22  CRICKET")
            string code = selected != null ? selected.code ?? "" : "";
            string full = Txt(menu, "aircraftName");
            if (string.IsNullOrEmpty(full) && selected != null) full = selected.unitName ?? "";
            string sub = full ?? "";
            if (code.Length > 0 && sub.StartsWith(code, StringComparison.OrdinalIgnoreCase)) sub = sub.Substring(code.Length).Trim(' ', '-');
            Ui.SetText(acName, code.Length == 0 ? full : sub.Length == 0 ? code
                : $"{code}<size=46%><cspace=0.34em><color=#F2C14E>   {sub.ToUpperInvariant()}</color></cspace></size>");

            string text = Txt(menu, "info");
            if (about.text != text)
            {
                about.text = text;
                float h = Mathf.Ceil(MenuKit.Height(about, text, AboutW - 24f)) + 4f;
                about.rectTransform.sizeDelta = new Vector2(AboutW - 24f, h);
                aboutContent.sizeDelta = new Vector2(AboutW, h);
                aboutScroll.verticalNormalizedPosition = 1f;
            }

            Ui.SetText(statVals[0], Txt(menu, "loadoutValue"));
            Ui.SetText(statVals[1], Txt(menu, "loadoutWeight"));
            string pw = Txt(menu, "TWRLabel").ToUpperInvariant();
            Ui.SetText(pwLabel, pw.Length > 0 ? pw : "P/W");
            Ui.SetText(statVals[2], Txt(menu, "TWR"));
            Ui.SetText(statVals[3], Txt(menu, "RCS"));

            // requisition / purchase / sell, side by side, each as wide as its text
            bool reserved = false;
            int owned = 0;
            if (selected != null)
            {
                owned = player.OwnedAirframeTypeCount(selected, includeReserved: true);
                reserved = player.PossessesReservedAirframe(selected);
                bool rankLow = player.PlayerRank < selected.aircraftParameters.rankRequired;
                Relabel(requestBtn, rankLow ? $"{(ShortLabels ? "NEEDS" : "REQUISITION ·")} RANK {selected.aircraftParameters.rankRequired}" : "REQUISITION");
                Relabel(buyBtn, (ShortLabels ? "BUY " : "PURCHASE ") + UnitConverter.ValueReading(selected.value));
                Relabel(sellBtn, reserved ? "RETURN" : owned > 0 ? "SELL +" + UnitConverter.ValueReading(selected.value) : "SELL");
            }
            Ui.SetText(statVals[4], reserved ? "Requisitioned" : owned.ToString());
            float x = FiguresX;
            foreach (SBtn b in new[] { requestBtn, buyBtn, sellBtn })
            {
                b.rt.anchoredPosition = new Vector2(x, -BuyY);
                x += b.rt.sizeDelta.x + 16f;
            }
            Paint(requestBtn, F<Button>(inv, "requestButton")?.interactable ?? false);
            Paint(buyBtn, F<Button>(inv, "buyButton")?.interactable ?? false);
            Paint(sellBtn, F<Button>(inv, "sellButton")?.interactable ?? false);

            // footer
            string who = Txt(menu, "playerName");
            if (string.IsNullOrEmpty(who)) { try { who = player.GetDisplayName(PlayerNameContext.Other); } catch { who = ""; } }
            Ui.SetText(playerLine, $"{who.ToUpperInvariant()} · RANK {player.PlayerRank}");
            Paint(backBtn, true);
            Paint(toLoadoutBtn, selected != null);
        }

        // ---------- roster ----------

        private static void DrawTiles(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            var buttons = F<List<AircraftSelectionButton>>(inv, "listAircraftButtons");
            int n = buttons?.Count ?? 0;
            float bottom = LayOutGroups(buttons, n);
            Array.Clear(groupShown, 0, groupShown.Length);
            float selectedY = -1f;
            for (int i = 0; i < n; i++)
            {
                if (i >= tiles.Count) tiles.Add(MakeTile(i));
                Tile t = tiles[i];
                AircraftDefinition def = buttons[i] != null ? buttons[i].definition : null;
                bool show = def != null && Listed(def);
                if (t.rt.gameObject.activeSelf != show) t.rt.gameObject.SetActive(show);
                if (!show) continue;
                int group = (int)GroupOf(def), at = groupShown[group]++;
                float y = groupY[group] + HeadH + (at / TileCols) * (TileH + TileGap);
                t.rt.anchoredPosition = new Vector2(GlowM + (at % TileCols) * (TileW + TileGap), -GlowV - y);
                if (def == selected) selectedY = y;
                if (t.def != def)
                {
                    t.def = def;
                    t.icon.sprite = Ui.LineIcon(def.mapIcon, onlyOnBlack: true); // a few map icons sit on black
                    t.code.text = def.code;
                }
                bool sel = def == selected;
                bool here = menu.CanFlyAircraft(def);
                bool rankLocked = player.PlayerRank < def.aircraftParameters.rankRequired;
                int supply = player.HQ != null ? player.HQ.GetUnitSupply(def) : 0;
                int owned = player.OwnedAirframeTypeCount(def, includeReserved: true);
                bool reserved = player.PossessesReservedAirframe(def);

                t.neon.SetFill(t.hit.hover && !sel ? HoverFill : S.BoxBg);
                t.neon.SetGold(sel);
                t.icon.color = sel ? S.Gold : here ? S.Body : S.Faint;
                t.code.color = here || sel ? S.White : S.Faint;

                bool showSupply = !rankLocked;
                if (t.supplyChip.gameObject.activeSelf != showSupply) t.supplyChip.gameObject.SetActive(showSupply);
                if (showSupply)
                {
                    Ui.SetText(t.supply, supply.ToString());
                    t.supplyChip.color = supply > 0 ? MenuKit.A(S.Blue, 0.22f) : MenuKit.A(S.White, 0.08f);
                    t.supply.color = supply > 0 ? S.Blue : S.Dim;
                    float w = S.Width(t.supply) + 14f;
                    t.supplyChip.rectTransform.sizeDelta = new Vector2(Mathf.Max(28f, w), 28f);
                    t.supplyChip.rectTransform.anchoredPosition = new Vector2(TileW - 8f - Mathf.Max(28f, w), -8f);
                }
                if (t.lockIcon.activeSelf != rankLocked) t.lockIcon.SetActive(rankLocked);
                bool showOwned = owned > 0 || reserved;
                if (t.ownedChip.gameObject.activeSelf != showOwned) t.ownedChip.gameObject.SetActive(showOwned);
                if (showOwned)
                {
                    Ui.SetText(t.owned, reserved ? "R" : owned.ToString());
                    t.ownedChip.rectTransform.sizeDelta = new Vector2(Mathf.Max(28f, S.Width(t.owned) + 14f), 28f);
                }
            }
            for (int i = n; i < tiles.Count; i++)
                if (tiles[i].rt.gameObject.activeSelf) tiles[i].rt.gameObject.SetActive(false);
            tilesContent.sizeDelta = new Vector2(S1LeftW + 2 * GlowM, bottom + 2 * GlowV);
            bool none = bottom <= 0f && n > 0;
            if (noMatch.gameObject.activeSelf != none) noMatch.gameObject.SetActive(none);
            if (selected != scrolledTo && selectedY >= 0f) { scrolledTo = selected; ShowTile(selectedY); }
        }

        /// <summary>
        /// Counts the groups' aircraft and stacks the ones with any to show; sets the headings and the filter over
        /// the list. Returns the height it all takes, 0 with nothing to show.
        /// </summary>
        private static float LayOutGroups(List<AircraftSelectionButton> buttons, int n)
        {
            string own = Plugin.Cfg.AircraftGroups.Value;
            if (ownGroups == null || own != ownGroupsText)
            {
                ownGroupsText = own;
                var bad = new List<string>();
                ownGroups = AircraftGroups.Parse(own, bad);
                groupOf.Clear();
                foreach (string b in bad) Plugin.Log.LogWarning($"Aircraft Groups: can't read \"{b}\"; write it as \"KR-44 = Attack\".");
            }

            Array.Clear(groupSize, 0, groupSize.Length);
            Array.Clear(groupShown, 0, groupShown.Length);
            for (int i = 0; i < n; i++)
            {
                AircraftDefinition def = buttons[i] != null ? buttons[i].definition : null;
                if (def == null) continue;
                int g = (int)GroupOf(def);
                groupSize[g]++;
                if (Listed(def)) groupShown[g]++;
            }

            float y = 0f;
            for (int g = 0; g < heads.Length; g++)
            {
                bool any = groupShown[g] > 0;
                if (heads[g].gameObject.activeSelf != any) heads[g].gameObject.SetActive(any);
                if (any)
                {
                    groupY[g] = y;
                    heads[g].anchoredPosition = new Vector2(GlowM, -GlowV - y);
                    Ui.SetText(headCounts[g], groupShown[g].ToString());
                    y += HeadH + (groupShown[g] + TileCols - 1) / TileCols * (TileH + TileGap);
                }
            }

            // typing searches every group, so the filter rests meanwhile
            for (int f = 0; f < filters.Length; f++)
            {
                bool on = query.Length == 0 && filter == f - 1, any = f == 0 || groupSize[f - 1] > 0;
                Paint(filters[f], any);
                if (any)
                {
                    filters[f].neon.SetGold(on);
                    filters[f].label.color = on ? S.Gold : filters[f].hit.hover ? S.White : S.Body;
                }
            }
            return Mathf.Max(0f, y - TileGap);
        }

        /// <summary>Scrolls just far enough to show the whole row at this height (and its group's heading).</summary>
        private static void ShowTile(float y)
        {
            float view = tilesScroll.viewport.sizeDelta.y, most = Mathf.Max(0f, tilesContent.sizeDelta.y - view);
            float from = tilesContent.anchoredPosition.y;
            float to = Mathf.Clamp(Mathf.Clamp(from, y + TileH + 2 * GlowV - view, Mathf.Max(0f, y - HeadH)), 0f, most);
            if (to == from) return;
            tilesScroll.StopMovement();
            tilesContent.anchoredPosition = new Vector2(tilesContent.anchoredPosition.x, to);
        }

        private static AircraftGroup GroupOf(AircraftDefinition def)
        {
            if (groupOf.TryGetValue(def, out AircraftGroup g)) return g;
            var t = new AircraftTraits
            {
                antiSurface = def.roleIdentity.antiSurface,
                antiAir = def.roleIdentity.antiAir,
                mass = def.mass,
                maxSpeed = def.aircraftParameters != null ? def.aircraftParameters.maxSpeed : 0f
            };
            GameObject prefab = def.unitPrefab;
            if (prefab != null)
            {
                t.helicopter = prefab.GetComponentInChildren<AutopilotHelo>(true) != null;
                t.cargo = prefab.GetComponentInChildren<AutopilotTiltwing>(true) != null || prefab.GetComponentInChildren<CargoRamp>(true) != null;
            }
            return groupOf[def] = AircraftGroups.Of(def.code, def.unitName, t, ownGroups);
        }

        /// <summary>In the list now: fits the search, or with none typed the chosen group.</summary>
        private static bool Listed(AircraftDefinition def) => query.Length > 0 ? Matches(def) : filter < 0 || (int)GroupOf(def) == filter;

        /// <summary>ALL and one button per group, side by side across the column.</summary>
        private static void BuildFilters(RectTransform p)
        {
            const float gap = 8f;
            float text = 0f;
            for (int f = 0; f < filters.Length; f++)
            {
                int group = f - 1;
                filters[f] = MakeBtn(p, "Filter" + f, Pad, FilterY, FilterH, f == 0 ? "ALL" : ((AircraftGroup)group).ToString().ToUpperInvariant(), false, () =>
                {
                    filter = group;
                    search.text = "";
                    tilesScroll.verticalNormalizedPosition = 1f;
                }, 10f, 14f, 0.06f);
                text += S.Width(filters[f].label);
            }
            float pad = (S1LeftW - gap * (filters.Length - 1) - text) / filters.Length, x = Pad;
            foreach (SBtn b in filters)
            {
                float w = S.Width(b.label) + pad;
                MenuKit.Move(b.rt, x, FilterY, w, FilterH);
                b.label.rectTransform.sizeDelta = new Vector2(w, FilterH);
                x += w + gap;
            }
        }

        /// <summary>A group's heading in the list: its name, how many it shows, and a rule to the edge.</summary>
        private static RectTransform MakeHead(int g)
        {
            RectTransform rt = MenuKit.TL(tilesContent, "Head" + g, 0, 0, S1LeftW, HeadH);
            var name = Lbl(rt, ((AircraftGroup)g).ToString().ToUpperInvariant(), 2, 5);
            float x = 2f + S.Width(name) + 14f;
            headCounts[g] = S.Label(rt, "N", Fc.TextBold, 20, S.Body, x, 5, 40, 24);
            MenuKit.Box(rt, "Rule", x + 44f, 17f, S1LeftW - 16f - x - 44f, 2f, S.Line);
            return rt;
        }

        /// <summary>Search: the typed text anywhere in the aircraft's code (F-4E) or name, any case.</summary>
        private static bool Matches(AircraftDefinition d)
        {
            if (query.Length == 0) return true;
            return (d.code != null && d.code.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                || (d.unitName != null && d.unitName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static Tile MakeTile(int i)
        {
            var t = new Tile();
            t.bg = MenuKit.Box(tilesContent, "Tile" + i, 0, 0, TileW, TileH, Color.clear);
            t.rt = t.bg.rectTransform;
            t.hit = MenuKit.Hit(t.bg, () =>
            {
                var inv = F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu");
                if (inv != null && t.def != null) inv.SetSelectedType(t.def);
            });
            t.neon = Neon.Add(t.rt, behind: true);
            t.neon.SetFill(S.BoxBg);
            t.icon = MenuKit.Box(t.rt, "Icon", 40, 9, TileW - 80, 46, S.Body);
            t.icon.preserveAspect = true;
            t.code = Cut(t.rt, "Code", Fc.TextMedium, 28, S.White, 16, TileH - 45, TileW - 24, 46);

            t.ownedChip = MenuKit.Box(t.rt, "Owned", 8, 8, 28, 28, S.Gold);
            t.owned = S.Label(t.ownedChip.transform, "N", Fc.TextBold, 20, S.Black, 0, 0, 10, 10, 0f, TextAlignmentOptions.Center);
            Ui.Fill(t.owned.rectTransform);
            t.supplyChip = MenuKit.Box(t.rt, "Supply", TileW - 36, 8, 28, 28, S.Blue);
            t.supply = S.Label(t.supplyChip.transform, "N", Fc.TextBold, 20, S.Blue, 0, 0, 10, 10, 0f, TextAlignmentOptions.Center);
            Ui.Fill(t.supply.rectTransform);

            // padlock (rank lock): body and shackle drawn from bars
            RectTransform lk = MenuKit.TL(t.rt, "Lock", TileW - 30, 10, 18, 24);
            MenuKit.Box(lk, "Body", 0, 10, 18, 14, S.Dim);
            MenuKit.Box(lk, "L", 3, 2, 3, 9, S.Dim);
            MenuKit.Box(lk, "R", 12, 2, 3, 9, S.Dim);
            MenuKit.Box(lk, "Top", 3, 0, 12, 3, S.Dim);
            t.lockIcon = lk.gameObject;
            return t;
        }
    }
}

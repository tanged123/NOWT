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
    /// Hangar step 1, Aircraft: search and the roster tiles on the left; on the right the flat display, the name,
    /// the description (fixed size, scrolls), the figures and Requisition / Purchase / Sell.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float S1LeftW = 760f, S1RightX = Pad + S1LeftW + Gap, S1RightW = W - Pad - S1RightX;
        private const float TileW = 177f, TileH = 128f, TileGap = 12f, GridY = BodyY + 68f + 20f, GridH = 3 * TileH + 2 * TileGap; // three rows, then it scrolls; saved loadouts below
        private const float GlowM = 22f, GlowV = 10f; // the roster's clip reaches this far round the tiles so their glow shows (less than a row gap up and down, or the next row peeks in)
        // the right column stacks up from the bottom of the body; the display takes what's left at the top
        private const float S1Bottom = BodyY + BodyH, AboutH = 190f, AboutY = S1Bottom - 416f, NameY = S1Bottom - 504f;
        private const float StatY = S1Bottom - 202f, BuyY = S1Bottom - 100f;

        private static TMP_InputField search;
        private static string query = "";
        private static RectTransform tilesContent;
        private static ScrollRect tilesScroll;
        private static TextMeshProUGUI noMatch;
        private static readonly List<Tile> tiles = new List<Tile>();
        private static TextMeshProUGUI acName, about, playerLine;
        private static RectTransform aboutContent;
        private static ScrollRect aboutScroll;
        private static readonly TextMeshProUGUI[] statVals = new TextMeshProUGUI[5];
        private static TextMeshProUGUI pwLabel;
        private static SBtn requestBtn, buyBtn, sellBtn, backBtn, toLoadoutBtn;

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

            // tiles, scrolling
            // the bar sits 10 right of the last tile column (ending at the column's edge), level with the tiles
            tilesScroll = Scroller(p, "Roster", Pad - GlowM, GridY - GlowV, S1LeftW + 2 * GlowM, GridH + 2 * GlowV, out tilesContent,
                Pad + 4 * TileW + 3 * TileGap + 10f, GridY, GridH);
            noMatch = S.Label(p, "NoMatch", Fc.Text, 28, S.Dim, Pad, GridY, S1LeftW, 80, 0f, TextAlignmentOptions.Center);
            noMatch.text = "No aircraft match";
            BuildSavedList(p);

            // right: name, description, figures, buttons (open above them: the game's own hangar view)
            acName = S.Label(p, "Name", Fc.Wide, 52, S.White, S1RightX, NameY, S1RightW, 68, 0.06f);
            acName.enableAutoSizing = true;
            acName.fontSizeMin = 26f;
            acName.fontSizeMax = 52f;
            aboutScroll = Scroller(p, "About", S1RightX, AboutY, S1RightW, AboutH, out aboutContent);
            about = S.Label(aboutContent, "Text", Fc.Text, 28, S.Body, 0, 0, S1RightW - 24, 10, 0f, TextAlignmentOptions.TopLeft);
            about.enableWordWrapping = true;
            about.lineSpacing = -8f;

            string[] labels = { "VALUE", "PAYLOAD", "P/W", "RCS", "OWNED" };
            for (int i = 0; i < 5; i++)
            {
                var l = Lbl(p, labels[i], S1RightX + i * 206, StatY, 196);
                if (i == 2) pwLabel = l;
                statVals[i] = Cut(p, "Stat" + i, Fc.TextMedium, 30, S.White, S1RightX + i * 206, StatY + 26f, 196, 48);
            }

            var inv = (Func<AircraftInventoryMenu>)(() => F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu"));
            requestBtn = MakeBtn(p, "Requisition", S1RightX, BuyY, BtnH, "REQUISITION", false, () => Press(F<Button>(inv(), "requestButton")));
            buyBtn = MakeBtn(p, "Purchase", S1RightX, BuyY, BtnH, "PURCHASE", false, () => Press(F<Button>(inv(), "buyButton")));
            sellBtn = MakeBtn(p, "Sell", S1RightX, BuyY, BtnH, "SELL", false, () => Press(F<Button>(inv(), "sellButton")));

            // footer
            backBtn = MakeBtn(p, "Back", Pad, FootY, BtnH, "‹ BACK", false, () => menu.ReturnToMap());
            playerLine = S.Label(p, "Player", Fc.Wide, 20, S.Dim, Pad + backBtn.rt.sizeDelta.x + Gap, FootY, 760, BtnH, 0.14f);
            toLoadoutBtn = MakeBtn(p, "ToLoadout", 0, FootY, BtnH, "NEXT: LOADOUT", true, () => GoTo(1), shape: Shape.Next);
            toLoadoutBtn.rt.anchoredPosition = new Vector2(W - Pad - toLoadoutBtn.rt.sizeDelta.x, -FootY);
        }

        private static void DrawAircraft(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            DrawTiles(inv, player, selected);
            DrawSavedList(selected);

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
                float h = Mathf.Ceil(MenuKit.Height(about, text, S1RightW - 24f)) + 4f;
                about.rectTransform.sizeDelta = new Vector2(S1RightW - 24f, h);
                aboutContent.sizeDelta = new Vector2(S1RightW, h);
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
                Relabel(requestBtn, rankLow ? $"REQUISITION · RANK {selected.aircraftParameters.rankRequired}" : "REQUISITION");
                Relabel(buyBtn, "PURCHASE " + UnitConverter.ValueReading(selected.value));
                Relabel(sellBtn, reserved ? "RETURN" : owned > 0 ? "SELL +" + UnitConverter.ValueReading(selected.value) : "SELL");
            }
            Ui.SetText(statVals[4], reserved ? "Requisitioned" : owned.ToString());
            float x = S1RightX;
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
            int n = buttons?.Count ?? 0, shown = 0;
            for (int i = 0; i < n; i++)
            {
                if (i >= tiles.Count) tiles.Add(MakeTile(i));
                Tile t = tiles[i];
                AircraftDefinition def = buttons[i] != null ? buttons[i].definition : null;
                bool show = def != null && Matches(def);
                if (t.rt.gameObject.activeSelf != show) t.rt.gameObject.SetActive(show);
                if (!show) continue;
                t.rt.anchoredPosition = new Vector2(GlowM + (shown % 4) * (TileW + TileGap), -GlowV - (shown / 4) * (TileH + TileGap));
                shown++;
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
            int rows = Mathf.CeilToInt(shown / 4f);
            tilesContent.sizeDelta = new Vector2(S1LeftW + 2 * GlowM, Mathf.Max(0f, rows * (TileH + TileGap) - TileGap) + 2 * GlowV);
            bool none = shown == 0 && n > 0;
            if (noMatch.gameObject.activeSelf != none) noMatch.gameObject.SetActive(none);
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
            t.icon = MenuKit.Box(t.rt, "Icon", 40, 22, TileW - 80, 54, S.Body);
            t.icon.preserveAspect = true;
            t.code = Cut(t.rt, "Code", Fc.TextMedium, 28, S.White, 16, TileH - 52, TileW - 24, 46);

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

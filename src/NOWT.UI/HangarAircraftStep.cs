using System;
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
    /// Hangar step 1, Aircraft: on the left the search, the filters and the roster (HangarRoster), down to the saved
    /// loadouts, which take only the height they need. The aircraft shows on the right, over its family's variants
    /// (HangarVariants) and a strip with the name, tier and nation, the description (fixed size, scrolls), the figures
    /// and Requisition / Purchase / Sell.
    /// </summary>
    internal static partial class HangarScreen
    {
        // the roster keeps its share of the screen, so a wider one gets more tiles in a row
        private static int TileCols => WideLayout.Columns(W * 0.355f, TileW, TileGap, 6);
        private static float S1LeftW => TileCols * TileW + (TileCols - 1) * TileGap + 16f;
        private static float S1RightX => Pad + S1LeftW + Gap;
        private static float S1RightW => W - Pad - S1RightX;
        private const float TileW = 177f, TileH = 96f, TileGap = 10f, FilterY = BodyY + 68f + 14f, FilterH = 48f;
        /// <summary>Whether a mod gives tiers and nations.</summary>
        private static bool Tagged => ModCompat.ModpackBalance.HasTags;
        private const float GridY = FilterY + 2f * FilterH + 8f + 14f;
        /// <summary>The height left for the tiles over a saved loadouts box this tall.</summary>
        private static float GridHeight(float savedH) => BodyY + BodyH - savedH - 20f - GridY;
        private const float GlowM = 22f, GlowV = 10f; // the roster's clip reaches this far round the tiles so their glow shows
        // the information box is a low strip along the bottom, so the aircraft has the height above it: name and
        // description on the left, figures and buttons on the right
        private const float S1Bottom = BodyY + BodyH, InfoH = 364f, InfoY = S1Bottom - InfoH;
        private const float NameY = InfoY + 12f, TagsY = NameY + 74f;
        private static float AboutY => Tagged ? TagsY + 38f : NameY + 80f;
        private static float AboutH => S1Bottom - 20f - AboutY;
        private const float StatY = InfoY + 28f, BuyY = S1Bottom - 20f - BtnH;
        /// <summary>The figures' and buttons' side: five figures wide, and with room for the buttons' full labels on a wider screen.</summary>
        private static float FiguresW => 1060f + Mathf.Min(ExtraW, 300f);
        private static bool ShortLabels => FiguresW < 1360f;
        private static float FiguresX => W - Pad - FiguresW;
        private static float AboutW => S1RightW - FiguresW - 48f;

        private static TMP_InputField search;
        private static string query = "";
        private static TextMeshProUGUI acName, about, playerLine, flyNowReason;
        private static RectTransform aboutContent;
        private static ScrollRect aboutScroll;
        private static readonly TextMeshProUGUI[] statVals = new TextMeshProUGUI[5];
        private static TextMeshProUGUI pwLabel;
        private static SBtn requestBtn, buyBtn, sellBtn, backBtn, toLoadoutBtn, flyNowBtn;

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

            BuildRoster(p);
            BuildSavedList(p);

            // right: name, description, figures, buttons (open above them: the game's own hangar view)
            RectTransform view = SBox(p, "AboutBox", S1RightX - 16f, InfoY, S1RightW + 32f, InfoH);
            NeonOf(view).SetFill(OverView);
            acName = S.Label(p, "Name", Fc.Wide, 52, S.White, S1RightX, NameY, AboutW, 68, 0.06f);
            acName.enableAutoSizing = true;
            acName.fontSizeMin = 26f;
            acName.fontSizeMax = 52f;
            BuildTagLine(p);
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

            BuildVariants(p);

            var inv = (Func<AircraftInventoryMenu>)(() => F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu"));
            requestBtn = MakeBtn(p, "Requisition", FiguresX, BuyY, BtnH, "REQUISITION", false, () => Press(F<Button>(inv(), "requestButton")));
            buyBtn = MakeBtn(p, "Purchase", FiguresX, BuyY, BtnH, "PURCHASE", false, () => Press(F<Button>(inv(), "buyButton")));
            sellBtn = MakeBtn(p, "Sell", FiguresX, BuyY, BtnH, "SELL", false, () => Press(F<Button>(inv(), "sellButton")));

            // footer
            backBtn = MakeBtn(p, "Back", Pad, FootY, BtnH, "‹ BACK", false, () => menu.ReturnToMap());
            playerLine = S.Label(p, "Player", Fc.Wide, 20, S.Dim, Pad + backBtn.rt.sizeDelta.x + Gap, FootY, 760, BtnH, 0.14f);
            toLoadoutBtn = MakeBtn(p, "ToLoadout", 0, FootY, BtnH, "NEXT: LOADOUT", true, () => GoTo(1), shape: Shape.Next);
            toLoadoutBtn.rt.anchoredPosition = new Vector2(W - Pad - toLoadoutBtn.rt.sizeDelta.x, -FootY);
            // the aircraft already carries its default or a loadout picked from the list, so it can go from here
            flyNowBtn = MakeBtn(p, "FlyNow", 0, FootY, BtnH, "FLY NOW", false, () => Press(F<Button>(menu, "flyButton")));
            flyNowBtn.rt.anchoredPosition = new Vector2(toLoadoutBtn.rt.anchoredPosition.x - Gap - flyNowBtn.rt.sizeDelta.x, -FootY);
            float reasonX = playerLine.rectTransform.anchoredPosition.x + playerLine.rectTransform.sizeDelta.x;
            flyNowReason = Cut(p, "FlyNowReason", Fc.Text, 26, S.Red, reasonX, FootY, flyNowBtn.rt.anchoredPosition.x - Gap - reasonX, BtnH, TextAlignmentOptions.MidlineRight);
        }

        private static void DrawAircraft(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            float gridH = GridHeight(BodyY + BodyH - DrawSavedList(selected));
            rosterBack.sizeDelta = new Vector2(S1LeftW + 20f, gridH + 16f);
            tilesScroll.viewport.sizeDelta = new Vector2(S1LeftW + 2 * GlowM, gridH + 2 * GlowV);
            ((RectTransform)tilesScroll.verticalScrollbar.transform).sizeDelta = new Vector2(6f, gridH);
            DrawRoster(inv, player, selected);
            DrawVariants(player, selected);
            DrawTagLine(selected);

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
            DrawFly(flyNowBtn, flyNowReason, player, selected, "");
        }
    }
}

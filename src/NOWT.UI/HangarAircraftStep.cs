using System;
using NuclearOption.Social;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using C = NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Hangar step 1, Aircraft: a narrow list at the left (HangarRoster) and one bar under the aircraft. The bar has the
    /// name, tier, nation and figures, the loadouts to start from (HangarSavedLoadouts) and Requisition / Purchase / Sell.
    /// Over them it has the description while ABOUT is on: it grows upwards. The aircraft has the rest of the screen.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float BarBottom = NextY - C.Edge, BarMost = 2020f, NameH = 72f, StatW = 158f, AboutBtnW = 132f, AboutMost = 400f;
        private static float BarRoomX => C.Edge + ListPanel.PanelW + C.Edge;
        private static float BarW => Mathf.Min(BarMost, W - C.Edge - BarRoomX);
        private static float BarX => BarRoomX + (W - C.Edge - BarRoomX - BarW) / 2f;
        private static float BarInner => BarW - 2f * C.Pad;
        private static float barTop = BarBottom; // the aircraft stands over it

        private static RectTransform infoBar, infoLine, infoBuy;
        private static TextMeshProUGUI acName, about, loadoutNote;
        private static RectTransform aboutContent;
        private static ScrollRect aboutScroll;
        private static bool aboutOpen; // for the session
        private static float aboutH;
        private static readonly TextMeshProUGUI[] statVals = new TextMeshProUGUI[5];
        private static TextMeshProUGUI pwLabel;
        private static SBtn requestBtn, buyBtn, sellBtn, aboutBtn, toLoadoutBtn, flyNowBtn;
        private static C.KeyStrip aircraftKeys;
        private static Reason flyNowReason;

        private static void BuildAircraftStep(RectTransform p)
        {
            BuildRoster(p);

            infoBar = C.Panel(p, "Info", BarX, BarBottom - 200f, BarW, 200f);
            aboutScroll = C.Scroller(infoBar, "About", C.Pad, C.Pad, BarInner, 10f, out aboutContent);
            about = S.Label(aboutContent, "Text", Fc.Text, C.Reading, S.Body, 0, 0, BarInner, 10, 0f, TextAlignmentOptions.TopLeft);
            about.enableWordWrapping = true;
            about.lineSpacing = -8f;

            // the name and its figures
            infoLine = MenuKit.TL(infoBar, "Line", C.Pad, 0, BarInner, NameH);
            float x = BarInner - AboutBtnW;
            aboutBtn = PanelBtn(infoLine, "About", x, 12f, "ABOUT", false, () => aboutOpen = !aboutOpen, AboutBtnW, C.ChipH);
            x -= C.Pad + 5f * StatW;
            acName = Cut(infoLine, "Name", Fc.Wide, 40, S.White, 0, 0, x - C.Pad, NameH);
            ShrinkToFit(acName, 20f);
            string[] labels = { "VALUE", "PAYLOAD", "P/W", "RCS", "OWNED" };
            for (int i = 0; i < 5; i++)
            {
                TextMeshProUGUI l = Caption(infoLine, labels[i], x + i * StatW, 8, StatW - 12f);
                if (i == 2) pwLabel = l;
                statVals[i] = Cut(infoLine, "Stat" + i, Fc.TextMedium, 34, S.White, x + i * StatW, 30, StatW - 22f, 42);
                ShrinkToFit(statVals[i], 22f);
            }

            BuildSavedList(infoBar);

            infoBuy = MenuKit.TL(infoBar, "Buy", C.Pad, 0, BarInner, C.ButtonH);
            loadoutNote = Cut(infoBuy, "Note", Fc.Text, 28, S.Dim, 0, 0, 100, C.ButtonH);
            var inv = (Func<AircraftInventoryMenu>)(() => F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu"));
            requestBtn = PanelBtn(infoBuy, "Requisition", 0, 0, "REQUISITION", false, () => Press(F<Button>(inv(), "requestButton")));
            buyBtn = PanelBtn(infoBuy, "Purchase", 0, 0, "PURCHASE", false, () => Press(F<Button>(inv(), "buyButton")));
            sellBtn = PanelBtn(infoBuy, "Sell", 0, 0, "SELL", false, () => Press(F<Button>(inv(), "sellButton")));

            aircraftKeys = new C.KeyStrip(p, "‹ BACK", () => menu.ReturnToMap(), 400f, ("H", "HIDE PANELS"));
            toLoadoutBtn = CornerBtn(p, "ToLoadout", "NEXT: LOADOUT", NextH, () => GoTo(1));
            // the aircraft already carries its default or a loadout picked from the bar, so it can go from here
            flyNowBtn = MakeBtn(p, "FlyNow", 0, NextY, NextH, "FLY NOW", false, () => Press(F<Button>(menu, "flyButton")), size: 23f, spacing: 0.06f);
            flyNowBtn.rt.anchoredPosition = new Vector2(toLoadoutBtn.rt.anchoredPosition.x - C.Gap - flyNowBtn.rt.sizeDelta.x, -NextY);
            flyNowReason = new Reason(p, flyNowBtn);
        }

        private static void DrawAircraft(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            DrawRoster(inv, player, selected);
            DrawInfoText(selected);

            // from the bar's top edge down; the bar grows upwards
            float y = 0f;
            bool reading = aboutOpen && about.text.Length > 0;
            if (aboutScroll.viewport.gameObject.activeSelf != reading) aboutScroll.viewport.gameObject.SetActive(reading);
            if (reading)
            {
                C.MoveScroller(aboutScroll, C.Pad, C.Pad, BarInner, aboutH);
                y = C.Pad + aboutH;
            }
            else if (aboutScroll.verticalScrollbar.gameObject.activeSelf) aboutScroll.verticalScrollbar.gameObject.SetActive(false);
            infoLine.anchoredPosition = new Vector2(C.Pad, -y);
            y += NameH + 6f;
            y += DrawSavedList(selected, y);
            infoBuy.anchoredPosition = new Vector2(C.Pad, -y);
            y += C.ButtonH + 16f;
            barTop = BarBottom - y;
            MenuKit.Move(infoBar, BarX, barTop, BarW, y);

            Ui.SetText(statVals[0], Txt(menu, "loadoutValue"));
            Ui.SetText(statVals[1], Txt(menu, "loadoutWeight"));
            string pw = Txt(menu, "TWRLabel").ToUpperInvariant();
            Ui.SetText(pwLabel, pw.Length > 0 ? pw : "P/W");
            Ui.SetText(statVals[2], Txt(menu, "TWR"));
            Ui.SetText(statVals[3], Txt(menu, "RCS"));
            DrawBuying(inv, player, selected);

            string who = Txt(menu, "playerName");
            if (string.IsNullOrEmpty(who)) { try { who = player.GetDisplayName(PlayerNameContext.Other); } catch { who = ""; } }
            Ui.SetText(aircraftKeys.info, $"{MissionsScreen.Esc(who).ToUpperInvariant()} · RANK {player.PlayerRank}");
            aircraftKeys.Paint();
            Paint(toLoadoutBtn, selected != null);
            DrawFly(flyNowBtn, flyNowReason, player, selected, "Requisition or purchase it first");
        }

        /// <summary>The code big, then the rest of the name, the tier and the nation small in gold; and the description.</summary>
        private static void DrawInfoText(AircraftDefinition selected)
        {
            string code = selected != null ? selected.code ?? "" : "";
            string full = Txt(menu, "aircraftName");
            if (string.IsNullOrEmpty(full) && selected != null) full = selected.unitName ?? "";
            string small = AircraftFamilies.WithoutCode(code, full ?? "").ToUpperInvariant();
            if (code.Length == 0) { code = full; small = ""; }
            AircraftTags tags = CraftOf(selected)?.tags ?? default;
            if (tags.Tier >= 0) small += (small.Length > 0 ? " · " : "") + AircraftTags.TierLabels[tags.Tier];
            if (tags.Nation >= 0) small += (small.Length > 0 ? " · " : "") + AircraftTags.Nations[tags.Nation].ToUpperInvariant();
            Ui.SetText(acName, small.Length == 0 ? code : $"{code}<size=48%><cspace=0.04em><color=#F2C14E>   {small}</color></cspace></size>");

            string text = Txt(menu, "info");
            Paint(aboutBtn, text.Length > 0);
            aboutBtn.neon.SetGold(aboutOpen && text.Length > 0);
            if (about.text == text) return;
            about.text = text;
            float h = text.Length > 0 ? Mathf.Ceil(MenuKit.Height(about, text, BarInner)) + 4f : 0f;
            aboutH = PanelFit.Height(h, AboutMost);
            about.rectTransform.sizeDelta = new Vector2(BarInner, h);
            aboutContent.sizeDelta = new Vector2(BarInner, h);
            aboutScroll.StopMovement();
            aboutContent.anchoredPosition = Vector2.zero;
        }

        /// <summary>Requisition, purchase and, for one the player has, sell: at the right, each as wide as its text.</summary>
        private static void DrawBuying(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            bool reserved = false;
            int owned = 0;
            if (selected != null)
            {
                owned = player.OwnedAirframeTypeCount(selected, includeReserved: true);
                reserved = player.PossessesReservedAirframe(selected);
                bool rankLow = player.PlayerRank < selected.aircraftParameters.rankRequired;
                Relabel(requestBtn, rankLow ? $"REQUISITION · RANK {selected.aircraftParameters.rankRequired}" : "REQUISITION");
                Relabel(buyBtn, "PURCHASE " + UnitConverter.ValueReading(selected.value));
                Relabel(sellBtn, reserved ? "RETURN" : "SELL +" + UnitConverter.ValueReading(selected.value));
            }
            Ui.SetText(statVals[4], reserved ? "Requisitioned" : owned.ToString());
            Button sell = F<Button>(inv, "sellButton");
            bool sells = owned > 0 || (sell != null && sell.interactable);
            if (sellBtn.rt.gameObject.activeSelf != sells) sellBtn.rt.gameObject.SetActive(sells);
            float x = BarInner;
            foreach (SBtn b in new[] { sellBtn, buyBtn, requestBtn })
            {
                if (b == sellBtn && !sells) continue;
                x -= b.rt.sizeDelta.x;
                b.rt.anchoredPosition = new Vector2(x, 0f);
                x -= C.Gap;
            }
            loadoutNote.rectTransform.sizeDelta = new Vector2(x - C.Gap, C.ButtonH);
            Paint(requestBtn, F<Button>(inv, "requestButton")?.interactable ?? false);
            Paint(buyBtn, F<Button>(inv, "buyButton")?.interactable ?? false);
            if (sells) Paint(sellBtn, sell != null && sell.interactable);
        }
    }
}

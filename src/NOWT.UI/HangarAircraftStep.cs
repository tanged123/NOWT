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
    /// Hangar step 1, Aircraft: the list at the left (HangarRoster), and at the right what there is to know about the
    /// picked one: its name, its versions (VersionPicks), the loadouts to start from (HangarSavedLoadouts), its figures,
    /// what it is, and Buy, Sell and Request. The aircraft has the room between them.
    /// </summary>
    internal static partial class HangarScreen
    {
        internal const float InfoW = 720f;
        private const float InfoIn = InfoW - 2f * C.Pad, AboutShort = 141f, NameH = 76f, SubH = 44f;
        private static float InfoX => W - C.Edge - InfoW;

        private static RectTransform infoPanel, infoBuy;
        private static TextMeshProUGUI acName, acSub, about, loadoutNote, loadoutsHead, versionsHead, versionNote;
        private static VersionPicks versions;
        private static RectTransform aboutContent;
        private static ScrollRect aboutScroll;
        private static bool aboutOpen; // for the session
        private static float aboutH;
        private static readonly string[] FactNames = { "Price", "With this loadout", "Payload", "Thrust to weight", "Radar signature", "Needs", "In stock", "You own" };
        private static readonly TextMeshProUGUI[] factNames = new TextMeshProUGUI[FactNames.Length], factVals = new TextMeshProUGUI[FactNames.Length];
        private static SBtn requestBtn, buyBtn, sellBtn, toLoadoutBtn, flyNowBtn;
        private static ListWord moreBtn;
        private static C.KeyStrip aircraftKeys;
        private static Reason flyNowReason;

        private static void BuildAircraftStep(RectTransform p)
        {
            BuildRoster(p);

            infoPanel = C.Panel(p, "Info", InfoX, C.PanelY, InfoW, 200f);
            acName = Cut(infoPanel, "Name", Fc.TextMedium, 64f, S.White, C.Pad, C.Pad - 8f, InfoIn, NameH);
            ShrinkToFit(acName, 34f);
            acSub = Cut(infoPanel, "Sub", Fc.Text, C.Reading, S.Body, C.Pad, C.Pad + NameH - 8f, InfoIn, SubH);
            ShrinkToFit(acSub, 24f);
            versionsHead = S.Label(infoPanel, "VersionsHead", Fc.TextMedium, C.Title, S.White, C.Pad, 0, InfoIn, C.HeadingH);
            versionsHead.text = "Versions";
            versions = new VersionPicks(infoPanel, PickCraft);
            versionNote = Cut(infoPanel, "VersionNote", Fc.Text, C.Caption, S.Dim, C.Pad, 0, InfoIn, VersionNoteH);
            aboutScroll = C.Scroller(infoPanel, "About", C.Pad, C.Pad, InfoIn, 10f, out aboutContent);
            about = S.Label(aboutContent, "Text", Fc.Text, 30f, S.Body, 0, 0, InfoIn, 10, 0f, TextAlignmentOptions.TopLeft);
            about.enableWordWrapping = true;
            moreBtn = new ListWord(infoPanel, "More", () => aboutOpen = !aboutOpen);

            for (int i = 0; i < FactNames.Length; i++)
            {
                factNames[i] = S.Label(infoPanel, "K" + i, Fc.Text, 32f, S.Dim, C.Pad, 0, 330, FactLine);
                factNames[i].text = FactNames[i];
                factVals[i] = Cut(infoPanel, "V" + i, Fc.TextMedium, 32f, S.White, C.Pad + 330f, 0, InfoIn - 330f, FactLine, TextAlignmentOptions.MidlineRight);
                ShrinkToFit(factVals[i], 22f);
            }

            loadoutsHead = S.Label(infoPanel, "LoadoutsHead", Fc.TextMedium, C.Title, S.White, C.Pad, 0, InfoIn, C.HeadingH);
            loadoutsHead.text = "Quick loadouts";
            BuildSavedList(infoPanel);
            loadoutNote = S.Label(infoPanel, "Note", Fc.Text, C.Caption, S.Dim, C.Pad, 0, InfoIn, NoteH, 0f, TextAlignmentOptions.TopLeft);
            loadoutNote.enableWordWrapping = true;
            loadoutNote.overflowMode = TextOverflowModes.Ellipsis;

            infoBuy = MenuKit.TL(infoPanel, "Buy", C.Pad, 0, InfoIn, C.ButtonH);
            var inv = (Func<AircraftInventoryMenu>)(() => F<AircraftInventoryMenu>(menu, "aircraftInventoryMenu"));
            buyBtn = PanelBtn(infoBuy, "Buy", 0, 0, "Buy", false, () => Press(F<Button>(inv(), "buyButton")));
            sellBtn = PanelBtn(infoBuy, "Sell", 0, 0, "Sell", false, () => Press(F<Button>(inv(), "sellButton")));
            requestBtn = PanelBtn(infoBuy, "Request", 0, 0, "Request", false, () => Press(F<Button>(inv(), "requestButton")));

            aircraftKeys = new C.KeyStrip(p, "Back", () => menu.ReturnToMap(), 300f, ("H", "Hide panels"));
            toLoadoutBtn = CornerBtn(p, "ToLoadout", "NEXT: LOADOUT", NextH, () => GoTo(1));
            // the aircraft already carries its default or a loadout picked from the list, so it can go from here
            flyNowBtn = MakeBtn(p, "FlyNow", 0, NextY, NextH, "Fly now", false, () => Press(F<Button>(menu, "flyButton")), padding: 48f, loose: true);
            flyNowBtn.rt.anchoredPosition = new Vector2(toLoadoutBtn.rt.anchoredPosition.x - C.Gap - flyNowBtn.rt.sizeDelta.x, -NextY);
            flyNowReason = new Reason(p, flyNowBtn);
        }

        private const float FactLine = 54f, NoteH = 88f, VersionNoteH = 48f;

        private static void DrawAircraft(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            DrawRoster(inv, player, selected);
            DrawInfoText(selected);

            // from the top down: the versions, the loadouts, the figures, the text about it, the buttons
            float y = DrawVersions(selected, C.Pad + NameH + SubH) + C.Gap;
            loadoutsHead.rectTransform.anchoredPosition = new Vector2(C.Pad, -y);
            y += C.HeadingH + 4f;

            // the loadouts get the room the rest leaves, and the opened text all but one of theirs
            bool any = about.text.Length > 0, longer = any && aboutH > AboutShort + 4f;
            float aboutShown = any ? Mathf.Min(aboutH, AboutShort) : 0f;
            float rest = NoteH + FactNames.Length * FactLine + (any ? 14f : 0f) + (longer ? C.ChipH : 14f) + C.Gap + C.ButtonH + C.Pad;
            float room = PanelMostH - y - rest - aboutShown;
            if (longer && aboutOpen)
            {
                float more = Mathf.Clamp(room - LoadStep, 0f, aboutH - aboutShown);
                aboutShown += more;
                room -= more;
            }
            y += DrawSavedList(selected, y, room);
            loadoutNote.rectTransform.anchoredPosition = new Vector2(C.Pad, -y);
            y += NoteH;
            DrawFacts(player, selected, ref y);

            if (aboutScroll.viewport.gameObject.activeSelf != any) aboutScroll.viewport.gameObject.SetActive(any);
            if (any)
            {
                C.MoveScroller(aboutScroll, C.Pad, y + 14f, InfoIn, aboutShown);
                y += 14f + aboutShown;
            }
            else if (aboutScroll.verticalScrollbar.gameObject.activeSelf) aboutScroll.verticalScrollbar.gameObject.SetActive(false);
            if (longer)
            {
                moreBtn.Place(C.Pad - ListWord.Side, y, moreBtn.Say(aboutOpen ? "Less" : "More"));
                moreBtn.Paint(false);
                y += C.ChipH;
            }
            else
            {
                moreBtn.Hide();
                y += 14f;
            }
            y += C.Gap;
            infoBuy.anchoredPosition = new Vector2(C.Pad, -y);
            infoPanel.sizeDelta = new Vector2(InfoW, y + C.ButtonH + C.Pad);
            DrawBuying(inv, player, selected);

            string who = Txt(menu, "playerName");
            if (string.IsNullOrEmpty(who)) { try { who = player.GetDisplayName(PlayerNameContext.Other); } catch { who = ""; } }
            Ui.SetText(aircraftKeys.info, $"{MissionsScreen.Esc(who)}, rank {player.PlayerRank}");
            aircraftKeys.Paint();
            Paint(toLoadoutBtn, selected != null);
            DrawFly(flyNowBtn, flyNowReason, player, selected, "Buy or request it first");
        }

        /// <summary>The versions of a family, and what sets the picked one apart where its name doesn't say. Returns where they end.</summary>
        private static float DrawVersions(AircraftDefinition selected, float y)
        {
            System.Collections.Generic.List<ListEntry> family = list.Versions;
            bool several = family.Count > 1;
            versionsHead.gameObject.SetActive(several);
            float end = versions.Place(family, C.Pad, y + C.Gap + C.HeadingH + 4f, InfoIn);
            versions.Paint(CraftOf(selected), VersionLook);
            // the line keeps its room for all of the family, so that picking another version moves nothing
            bool notes = several && family.Exists(e => VersionNote(((Craft)e).def).Length > 0);
            versionNote.gameObject.SetActive(notes);
            if (!several) return y;
            versionsHead.rectTransform.anchoredPosition = new Vector2(C.Pad, -(y + C.Gap));
            if (!notes) return end;
            Ui.SetText(versionNote, MissionsScreen.Esc(VersionNote(selected)));
            versionNote.rectTransform.anchoredPosition = new Vector2(C.Pad, -end - 6f);
            return end + 6f + VersionNoteH;
        }

        /// <summary>A few words on a version, unless they are only the rest of its name, which stands over it already.</summary>
        private static string VersionNote(AircraftDefinition def)
        {
            string note = AircraftFamilies.Note(def.code, def.unitName);
            return note == AircraftFamilies.WithoutCode(def.code, def.unitName) ? "" : note;
        }

        private static void DrawFacts(Player player, AircraftDefinition selected, ref float y)
        {
            int rank = selected != null ? selected.aircraftParameters.rankRequired : 0, owned = 0;
            bool reserved = false;
            if (selected != null)
            {
                owned = player.OwnedAirframeTypeCount(selected, includeReserved: true);
                reserved = player.PossessesReservedAirframe(selected);
            }
            string[] values =
            {
                selected != null ? UnitConverter.ValueReading(selected.value) : "", Txt(menu, "loadoutValue"), Txt(menu, "loadoutWeight"),
                Txt(menu, "TWR"), Txt(menu, "RCS"), "Rank " + rank, selected != null ? InStock(selected).ToString() : "", reserved ? "Requested" : owned.ToString()
            };
            // the game says thrust or power to weight, as the aircraft has jets or rotors
            string ratio = Txt(menu, "TWRLabel");
            Ui.SetText(factNames[3], ratio.IndexOf("P", StringComparison.OrdinalIgnoreCase) >= 0 ? "Power to weight" : FactNames[3]);
            for (int i = 0; i < values.Length; i++, y += FactLine)
            {
                Ui.SetText(factVals[i], values[i]);
                factNames[i].rectTransform.anchoredPosition = new Vector2(C.Pad, -y);
                factVals[i].rectTransform.anchoredPosition = new Vector2(C.Pad + 330f, -y);
            }
            factVals[5].color = player.PlayerRank < rank ? S.Red : S.White;
        }

        /// <summary>The code big, then the rest of the name, the nation and the class; and the description.</summary>
        private static void DrawInfoText(AircraftDefinition selected)
        {
            string code = selected != null ? selected.code ?? "" : "";
            string full = Txt(menu, "aircraftName");
            if (string.IsNullOrEmpty(full) && selected != null) full = selected.unitName ?? "";
            string rest = AircraftFamilies.WithoutCode(code, full ?? "");
            if (code.Length == 0) { code = full; rest = ""; }
            AircraftTags tags = CraftOf(selected)?.tags ?? default;
            var parts = new System.Collections.Generic.List<string>();
            if (rest.Length > 0) parts.Add(rest);
            if (tags.Nation >= 0) parts.Add(AircraftTags.Nations[tags.Nation]);
            if (tags.Tier >= 0) parts.Add(AircraftTags.Tiers[tags.Tier]);
            Ui.SetText(acName, MissionsScreen.Esc(code));
            Ui.SetText(acSub, MissionsScreen.Esc(string.Join(", ", parts)));

            string text = Txt(menu, "info");
            if (about.text == text) return;
            about.text = text;
            aboutH = text.Length > 0 ? Mathf.Ceil(MenuKit.Height(about, text, InfoIn)) : 0f;
            about.rectTransform.sizeDelta = new Vector2(InfoIn, aboutH);
            aboutContent.sizeDelta = new Vector2(InfoIn, aboutH);
            aboutScroll.StopMovement();
            aboutContent.anchoredPosition = Vector2.zero;
        }

        /// <summary>Buy, Sell for one the player has, and Request, side by side. The price is among the figures.</summary>
        private static void DrawBuying(AircraftInventoryMenu inv, Player player, AircraftDefinition selected)
        {
            bool reserved = selected != null && player.PossessesReservedAirframe(selected);
            int owned = selected != null ? player.OwnedAirframeTypeCount(selected, includeReserved: true) : 0;
            Relabel(sellBtn, reserved ? "Return" : "Sell");
            Button sell = F<Button>(inv, "sellButton");
            bool sells = owned > 0 || (sell != null && sell.interactable);
            if (sellBtn.rt.gameObject.activeSelf != sells) sellBtn.rt.gameObject.SetActive(sells);
            float x = 0f;
            foreach (SBtn b in new[] { buyBtn, sellBtn, requestBtn })
            {
                if (b == sellBtn && !sells) continue;
                b.rt.anchoredPosition = new Vector2(x, 0f);
                x += b.rt.sizeDelta.x + C.TileGap;
            }
            Paint(requestBtn, F<Button>(inv, "requestButton")?.interactable ?? false);
            Paint(buyBtn, F<Button>(inv, "buyButton")?.interactable ?? false);
            if (sells) Paint(sellBtn, sell != null && sell.interactable);
        }
    }
}

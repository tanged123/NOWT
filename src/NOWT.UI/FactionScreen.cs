using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Select faction (NOWT Screens canvas, board "FactionSelect"): drawn over the game's LeaderboardMenu while it
    /// is open in Join mode. The mission's world stays clear behind the cards.
    /// One cut neon card per faction (emblem, name, score; gold on hover, a click joins), the hint line, and the
    /// footer: ‹ QUIT MISSION on the left, SETTINGS and SPECTATE on the right. Every action goes through the
    /// game's own menu (its buttons and JoinFactionCallback). The scoreboard (Leaderboard mode) is PauseScreen's.
    /// </summary>
    internal static class FactionScreen
    {
        internal static LeaderboardMenu menu;

        private const float H = S.RefH, Pad = 48f, HeadH = 120f, BtnH = 80f;
        private static float W => S.RefW;
        private const float CardW = 840f, CardH = 760f, CardGap = 80f, CardCut = 80f, CardPad = 32f;
        private const float FootY = H - 40f - BtnH, HintY = FootY - 52f - 24f;
        private static readonly Color CardFill = new Color32(0x16, 0x18, 0x1B, 255);
        private static readonly Color EmblemFill = new Color32(0x10, 0x12, 0x14, 255);

        private static GameObject root;
        private static RectTransform frame, cardsRoot;
        private static bool failed;
        private static TextMeshProUGUI mission;
        private static HangarScreen.SBtn quitBtn, settingsBtn, spectateBtn;

        private class Card
        {
            public FactionHQ hq;
            public RectTransform rt;
            public Neon neon;
            public Image emblem;
            public TextMeshProUGUI name, score;
            public Hit hit;
        }
        private static readonly List<Card> cards = new List<Card>();
        private static readonly List<FactionHQ> shownHqs = new List<FactionHQ>();

        public static void LateUpdate()
        {
            if (failed) return;
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Faction screen error, using the game's own from now on: {e}");
                if (root != null) root.SetActive(false);
                LeaderboardVeil.Want(LeaderboardVeil.Join, null);
            }
        }

        internal static MenuMode Mode => menu == null ? MenuMode.Leaderboard : Traverse.Create(menu).Field("currentMode").GetValue<MenuMode>();

        /// <summary>The game's own quit confirm (host with other players) shows in its menu: let it be seen.</summary>
        private static bool QuitConfirmOpen()
        {
            var q = menu.GetComponentInChildren<QuitMissionButton>(true);
            if (q == null) return false;
            var panel = Traverse.Create(q).Field("confirmLeavePanel").GetValue<GameObject>();
            return panel != null && panel.activeInHierarchy;
        }

        internal static bool GameCanvasOn()
        {
            Canvas c = menu.GetComponentInParent<Canvas>();
            return c == null || (c.rootCanvas.enabled && c.rootCanvas.gameObject.activeInHierarchy);
        }

        private static void Tick()
        {
            // only when the game would show its own picker: the main menu's 3D world runs a mission with the picker
            // open behind it, its menu canvas switched off
            bool show = Plugin.AllowedHere() && menu != null && LeaderboardMenu.IsOpen() && Mode == MenuMode.Join
                && !MainMenuWorld.InWorld && !MainMenuWorld.WantsCurtain && GameCanvasOn()
                && !menu.SettingsMenuOpen && !QuitConfirmOpen();
            if (!show)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                // under NOWT's settings screen the game's menu stays invisible: nothing covers it there
                bool underSettings = menu != null && LeaderboardMenu.IsOpen() && Mode == MenuMode.Join && menu.SettingsMenuOpen && SettingsScreen.IsOpen;
                LeaderboardVeil.Want(LeaderboardVeil.Join, underSettings ? menu : null);
                return;
            }
            if (root == null) Build();
            if (!root.activeSelf) root.SetActive(true);
            LeaderboardVeil.Want(LeaderboardVeil.Join, menu);
            Refresh();
            Paint();
        }

        // ---------- build ----------

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.FactionSelect", 100, S.Scale);
            Transform t = root.transform;

            MenuKit.Clicks(t); // the world stays clear behind the cards
            frame = Ui.Place(Ui.Rect("Frame", t), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, H));

            MenuKit.Strips(frame, HeadH - 12f, HintY - 16f);

            // header: SELECT FACTION on the left, the mission in the middle
            S.Label(frame, "Title", Fc.Wide, 18, S.Gold, Pad, 0, 600, HeadH, 0.1f).text = "SELECT FACTION";
            HangarScreen.Lbl(frame, "MISSION", W / 2 - 600, 30, 1200, TextAlignmentOptions.Center);
            mission = S.Label(frame, "Mission", Fc.Wide, 22, S.White, W / 2 - 600, 58, 1200, 36, 0.06f, TextAlignmentOptions.Center);
            mission.overflowMode = TextOverflowModes.Ellipsis;

            cardsRoot = MenuKit.TL(frame, "Cards", 0, 0, W, H);

            var hint = HangarScreen.Lbl(frame, "CLICK A FACTION TO JOIN IT", 0, HintY, W, TextAlignmentOptions.Center);
            hint.color = S.Dim;

            // footer
            quitBtn = HangarScreen.MakeBtn(frame, "Quit", Pad, FootY, BtnH, "‹ QUIT MISSION", false, QuitMission, shape: HangarScreen.Shape.Back);
            spectateBtn = HangarScreen.MakeBtn(frame, "Spectate", 0, FootY, BtnH, "SPECTATE", false,
                () => HangarScreen.Press(F<Button>("primaryActionButton")));
            settingsBtn = HangarScreen.MakeBtn(frame, "Settings", 0, FootY, BtnH, "SETTINGS", false,
                () => HangarScreen.Press(F<Button>("settingsButton")));
            float x = W - Pad - spectateBtn.rt.sizeDelta.x;
            MenuKit.Move(spectateBtn.rt, x, FootY, spectateBtn.rt.sizeDelta.x, BtnH);
            x -= 32f + settingsBtn.rt.sizeDelta.x;
            MenuKit.Move(settingsBtn.rt, x, FootY, settingsBtn.rt.sizeDelta.x, BtnH);

            Plugin.Log.LogInfo("Faction screen built.");
        }

        private static T F<T>(string field) where T : class => menu == null ? null : Traverse.Create(menu).Field(field).GetValue() as T;

        private static void QuitMission()
        {
            var q = menu.GetComponentInChildren<QuitMissionButton>(true);
            HangarScreen.Press(q != null ? q.GetComponent<Button>() : null);
        }

        /// <summary>One card per faction the game lists, rebuilt when that list changes.</summary>
        private static void Refresh()
        {
            Ui.SetText(mission, (Txt("mainTitleText") ?? "").ToUpperInvariant());

            var hqs = new List<FactionHQ>();
            var list = F<LeaderboardFactionList>("factionList");
            if (list != null)
                foreach (LeaderboardFactionItem item in list.Displays)
                    if (item != null && item.HQ != null) hqs.Add(item.HQ);
            bool same = hqs.Count == shownHqs.Count;
            for (int i = 0; same && i < hqs.Count; i++) same = hqs[i] == shownHqs[i];
            if (!same)
            {
                shownHqs.Clear();
                shownHqs.AddRange(hqs);
                foreach (Card c in cards) UnityEngine.Object.Destroy(c.rt.gameObject);
                cards.Clear();
                float total = hqs.Count * CardW + Mathf.Max(0, hqs.Count - 1) * CardGap;
                float x0 = (W - total) / 2f, y = HeadH + (HintY - 8f - HeadH - CardH) / 2f;
                for (int i = 0; i < hqs.Count; i++)
                    cards.Add(MakeCard(hqs[i], x0 + i * (CardW + CardGap), y, i == 0 && hqs.Count > 1, i == hqs.Count - 1));
            }
        }

        private static string Txt(string field) => F<TMP_Text>(field)?.text;

        /// <summary>A card cut at 45° on its outer bottom corner: bottom-left for the first, bottom-right for the last.</summary>
        private static Card MakeCard(FactionHQ hq, float x, float y, bool cutLeft, bool cutRight)
        {
            var c = new Card { hq = hq };
            Image bg = MenuKit.Box(cardsRoot, "Card", x, y, CardW, CardH, Color.clear);
            c.rt = bg.rectTransform;
            c.neon = Neon.Add(c.rt, false, true);
            c.neon.SetFill(CardFill);
            c.neon.SetCuts(cutRight ? CardCut : 0f, cutRight ? CardCut : 0f, cutLeft ? CardCut : 0f, cutLeft ? CardCut : 0f);

            float iw = CardW - 2 * CardPad;
            Image eb = MenuKit.Box(c.rt, "EmblemBox", CardPad, CardPad, iw, 472, Color.clear);
            Neon en = Neon.Add(eb.transform, false, true);
            en.SetFill(EmblemFill);
            en.SetTube(Neon.Green, Neon.GreenCore, 0.4f);
            c.emblem = MenuKit.Box(eb.transform, "Emblem", 24, 24, iw - 48, 472 - 48, Color.white);
            c.emblem.preserveAspect = true;
            c.emblem.raycastTarget = false;
            c.emblem.sprite = hq.faction != null ? hq.faction.factionColorLogo : null;
            c.emblem.enabled = c.emblem.sprite != null;

            float ny = CardPad + 472 + 36;
            c.name = S.Label(c.rt, "Name", Fc.Wide, 28, S.White, CardPad, ny, iw, 40, 0.06f);
            c.name.overflowMode = TextOverflowModes.Ellipsis;
            c.name.text = (hq.faction != null ? hq.faction.factionExtendedName : hq.name ?? "").ToUpperInvariant();
            ny += 40 + 28;
            Image rule = MenuKit.Box(c.rt, "Rule", CardPad, ny, iw, 2, Neon.Line);
            rule.color = Neon.Faint(0.45f);
            ny += 2 + 24;
            float sx = CardPad + (cutLeft ? CardCut : 0f);
            var lbl = HangarScreen.Lbl(c.rt, "SCORE", sx, ny + 8, 140);
            c.score = S.Label(c.rt, "Score", Fc.Text, 36, S.White, sx + 140, ny, 300, 44);
            c.score.fontStyle = FontStyles.Bold;

            c.hit = MenuKit.Hit(bg, () => Join(c));
            return c;
        }

        private static void Join(Card c)
        {
            if (menu == null || c.hq == null || c.hq.preventJoin) return;
            menu.JoinFactionCallback(c.hq);
        }

        private static void Paint()
        {
            foreach (Card c in cards)
            {
                if (c.hq == null) continue;
                bool open = !c.hq.preventJoin;
                bool hot = open && c.hit.hover;
                if (open) c.neon.SetGold(hot);
                else c.neon.SetTube(Neon.Dark, Neon.Dark, 0f);
                c.name.color = hot ? S.Gold : open ? S.White : S.Faint;
                Ui.SetText(c.score, $"{c.hq.factionScore:F1}");
            }
            HangarScreen.Paint(quitBtn, true);
            HangarScreen.Paint(settingsBtn, true);
            HangarScreen.Paint(spectateBtn, true);
        }
    }

    [HarmonyPatch(typeof(LeaderboardMenu), nameof(LeaderboardMenu.Open))]
    internal static class FactionMenuPatch
    {
        private static void Postfix(LeaderboardMenu __instance) => FactionScreen.menu = __instance;
    }
}

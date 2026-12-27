using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Picking a side: drawn over the game's LeaderboardMenu while it is open in Join mode, in the sizes of
    /// <see cref="Compact"/>. The mission's world has the screen; the sides stand in a row at the bottom, one card each
    /// (emblem, name, score; gold on hover, a click joins), under a line that says so. The mission is in the strip at the
    /// top, QUIT MISSION in the bottom left corner, SETTINGS and SPECTATE in the right one. Every action goes through the
    /// game's own menu (its buttons and JoinFactionCallback). The scoreboard (Leaderboard mode) is PauseScreen's.
    /// </summary>
    internal static class FactionScreen
    {
        internal static LeaderboardMenu menu;

        private const float EmblemW = 264f, EmblemH = 176f, TextX = Pad + EmblemW + 28f, TextW = 500f;
        private const float CardW = TextX + TextW + Pad, CardH = EmblemH + 2f * Pad, CardCut = 40f;
        private const float CardsY = FootY - Edge - CardH, SayH = 52f, SayY = CardsY - Gap - SayH;

        private static GameObject root;
        private static RectTransform cardsRoot;
        private static bool failed;
        private static TextMeshProUGUI mission;
        private static KeyStrip keys;
        private static H.SBtn settingsBtn, spectateBtn;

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
            root = MenuKit.Canvas("NOWT.FactionSelect", 100, Scale);
            Transform t = root.transform;
            MenuKit.Clicks(t); // the world stays clear round the cards

            Head(t, "MISSION", "", out mission);
            H.ShrinkToFit(mission, 14f);

            cardsRoot = MenuKit.TL(t, "Cards", 0, 0, ScreenW, ScreenH);
            BuildSay(t);

            keys = new KeyStrip(t, "‹ QUIT MISSION", QuitMission);
            spectateBtn = GoButton(t, "Spectate", "SPECTATE", false, () => H.Press(F<Button>("primaryActionButton")));
            settingsBtn = GoButton(t, "Settings", "SETTINGS", false, () => H.Press(F<Button>("settingsButton")));
            PlaceGo(spectateBtn, settingsBtn);

            Plugin.Log.LogInfo("Faction screen built.");
        }

        /// <summary>What to do here, on a small box in the middle over the cards.</summary>
        private static void BuildSay(Transform t)
        {
            RectTransform box = H.SBox(t, "Say", 0, SayY, 10f, SayH);
            TextMeshProUGUI what = S.Label(box, "What", Fc.Wide, Label, S.Gold, Pad, 0, 10f, SayH, 0.04f);
            what.text = "SELECT FACTION";
            float x = Pad + S.Width(what) + 24f;
            TextMeshProUGUI how = S.Label(box, "How", Fc.Text, 28f, S.Body, x, 0, 10f, SayH);
            how.text = "Click one to join it";
            float w = x + S.Width(how) + Pad;
            MenuKit.Move(box, (ScreenW - w) / 2f, SayY, w, SayH);
        }

        private static T F<T>(string field) where T : class => menu == null ? null : Traverse.Create(menu).Field(field).GetValue() as T;

        private static void QuitMission()
        {
            var q = menu.GetComponentInChildren<QuitMissionButton>(true);
            H.Press(q != null ? q.GetComponent<Button>() : null);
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
                float x0 = (ScreenW - hqs.Count * (CardW + Gap) + Gap) / 2f;
                for (int i = 0; i < hqs.Count; i++)
                    cards.Add(MakeCard(hqs[i], x0 + i * (CardW + Gap), i == 0 && hqs.Count > 1, i == hqs.Count - 1));
            }
        }

        private static string Txt(string field) => F<TMP_Text>(field)?.text;

        /// <summary>A card cut at 45° on its outer bottom corner: bottom-left for the first, bottom-right for the last.</summary>
        private static Card MakeCard(FactionHQ hq, float x, bool cutLeft, bool cutRight)
        {
            var c = new Card { hq = hq };
            Image bg = MenuKit.Box(cardsRoot, "Card", x, CardsY, CardW, CardH, Color.clear);
            c.rt = bg.rectTransform;
            c.neon = Neon.Add(c.rt, false, true);
            c.neon.SetFill(S.BoxBg);
            c.neon.SetCuts(cutRight ? CardCut : 0f, cutRight ? CardCut : 0f, cutLeft ? CardCut : 0f, cutLeft ? CardCut : 0f);

            Image eb = MenuKit.Box(c.rt, "EmblemBox", Pad, Pad, EmblemW, EmblemH, Color.clear);
            c.emblem = MenuKit.Box(eb.transform, "Emblem", 0, 0, EmblemW, EmblemH, Color.white);
            c.emblem.preserveAspect = true;
            c.emblem.raycastTarget = false;
            c.emblem.sprite = hq.faction != null ? hq.faction.factionColorLogo : null;
            c.emblem.enabled = c.emblem.sprite != null;

            c.name = S.Label(c.rt, "Name", Fc.Wide, 28f, S.White, TextX, 44f, TextW, 44f, 0.04f);
            H.ShrinkToFit(c.name, 16f);
            c.name.text = (hq.faction != null ? hq.faction.factionExtendedName : hq.name ?? "").ToUpperInvariant();
            TextMeshProUGUI lbl = Caps(c.rt, "SCORE", TextX, 116f, 200f);
            c.score = S.Label(c.rt, "Score", Fc.TextBold, 36f, S.White, TextX + S.Width(lbl) + 20f, 114f, 240f, 44f);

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
            keys.Paint();
            H.Paint(settingsBtn, true);
            H.Paint(spectateBtn, true);
        }
    }

    [HarmonyPatch(typeof(LeaderboardMenu), nameof(LeaderboardMenu.Open))]
    internal static class FactionMenuPatch
    {
        private static void Postfix(LeaderboardMenu __instance) => FactionScreen.menu = __instance;
    }
}

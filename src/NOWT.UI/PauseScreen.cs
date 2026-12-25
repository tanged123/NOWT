using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using Player = NuclearOption.Networking.Player;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Pause menu (NOWT Screens canvas, boards "PauseMenu" and "PauseMenuMulti"): drawn over the game's
    /// LeaderboardMenu while it is open in Leaderboard mode. RESUME and the menu list on the left, one scoreboard per
    /// faction on the right, QUIT MISSION in the footer. The game's menu stays open underneath, invisible: every
    /// action presses its own button, and the rows, votes and right-click options are read from it. Esc stays the
    /// game's. Join mode is FactionScreen's.
    /// </summary>
    internal static class PauseScreen
    {
        private const float H = S.RefH, Pad = 48f, HeadH = 120f, BtnH = 80f;
        private static float W => S.RefW;
        private const float FootY = H - 40f - BtnH;
        private const float NavW = 520f, NavH = 616f, ItemH = 88f;
        private const float BoardX = Pad + NavW + 80f, BoardGap = 32f;
        private static float BoardW => (W - Pad - BoardX - BoardGap) / 2f;
        private const float BoardHeadH = 178f, ColsH = 60f, RowH = 58f;
        private const float BoardMinH = NavH, BoardMaxH = FootY - HeadH - 48f;
        private static float RankR => BoardW * 0.78f - 32f;
        private static float ScoreR => BoardW - 32f;

        private static readonly Color Label = new Color32(0xA6, 0xAA, 0xB0, 255);
        private static readonly Color DescC = new Color32(0xD0, 0xD3, 0xD7, 255);
        private static readonly Color ColsFill = new Color32(0x1E, 0x21, 0x25, 255);
        private static readonly Color MeFill = new Color32(0x24, 0x23, 0x1C, 255);
        private static readonly Color RowLine = new Color32(0x25, 0x28, 0x2C, 255);
        private static readonly Color HotFill = new Color32(0x22, 0x25, 0x29, 255);
        private static readonly Color EmblemFill = new Color32(0x10, 0x12, 0x14, 255);
        private static readonly Color Good = new Color32(0x7B, 0xD8, 0x8F, 255);
        private static readonly Color Bad = new Color32(0xF0, 0x8A, 0x5D, 255);

        private static LeaderboardMenu Menu => FactionScreen.menu;

        private static GameObject root;
        private static RectTransform frame;
        private static bool failed, wasOpen;
        private static TextMeshProUGUI title, kind, mission, time, desc;
        private static HangarScreen.SBtn resumeBtn, quitBtn;

        // the list on the left
        private class Item
        {
            public Func<string> text;
            public string desc;
            public Func<bool> shown;
            public Action click;
            public Image bg, line;
            public TextMeshProUGUI label;
            public Hit hit;
        }
        private static readonly List<Item> items = new List<Item>();
        private static RectTransform listBox, descBox;
        private static Item selected;
        private static int layoutKey = -1;

        // the scoreboards
        private class Row
        {
            public Image bg;
            public TextMeshProUGUI name, rank, score;
            public HangarScreen.SBtn yes, no;
            public Hit hit;
            public LeaderboardPlayerEntry entry;
        }
        private class Board
        {
            public RectTransform rt, content, viewport;
            public ScrollRect scroll;
            public Image emblem, cols;
            public TextMeshProUGUI name, score, empty;
            public readonly List<Row> rows = new List<Row>();
            public int shownRows = -1;
            public FactionHQ hq;
        }
        private static readonly Board[] boards = new Board[2];
        private static float boardsH = -1f;
        private static RectTransform rmbHint;

        // the host's quit confirm
        private static GameObject ask;
        private static TextMeshProUGUI askText;
        private static HangarScreen.SBtn askCancel, askEnd;

        // a player's options (right click)
        private class Opt
        {
            public string field;
            public string text;     // null: the game button's own label field
            public string textField;
            public Image bg;
            public TextMeshProUGUI label;
            public Hit hit;
        }
        private static readonly List<Opt> opts = new List<Opt>();
        private static RectTransform optBox;
        private static Player optPlayer;
        private static Vector2 optAt;
        private static float optOpened;

        private static readonly AccessTools.FieldRef<LeaderboardPlayerEntry, TextMeshProUGUI>
            EntryName = AccessTools.FieldRefAccess<LeaderboardPlayerEntry, TextMeshProUGUI>("textName"),
            EntryRank = AccessTools.FieldRefAccess<LeaderboardPlayerEntry, TextMeshProUGUI>("textRank"),
            EntryScore = AccessTools.FieldRefAccess<LeaderboardPlayerEntry, TextMeshProUGUI>("textScore");
        private static readonly AccessTools.FieldRef<LeaderboardPlayerEntry, bool>
            EntryVoted = AccessTools.FieldRefAccess<LeaderboardPlayerEntry, bool>("previousIsVoteKicked");
        private static readonly AccessTools.FieldRef<LeaderboardPlayerEntry, GameObject>
            EntryVote = AccessTools.FieldRefAccess<LeaderboardPlayerEntry, GameObject>("voteButtonsParent");
        private static readonly AccessTools.FieldRef<LeaderboardPlayerEntry, Button>
            EntryYes = AccessTools.FieldRefAccess<LeaderboardPlayerEntry, Button>("voteYesButton"),
            EntryNo = AccessTools.FieldRefAccess<LeaderboardPlayerEntry, Button>("voteNoButton");
        private static readonly AccessTools.FieldRef<LeaderboardFactionItem, LeaderBoardRightClickMenu>
            ItemOptions = AccessTools.FieldRefAccess<LeaderboardFactionItem, LeaderBoardRightClickMenu>("rightClickMenu");

        public static void LateUpdate()
        {
            if (failed) return;
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Pause menu error, using the game's own from now on: {e}");
                if (root != null) root.SetActive(false);
                LeaderboardVeil.Want(LeaderboardVeil.Pause, null);
            }
        }

        private static void Tick()
        {
            LeaderboardMenu m = Menu;
            bool open = m != null && LeaderboardMenu.IsOpen() && FactionScreen.Mode == MenuMode.Leaderboard;
            bool show = open && Plugin.AllowedHere() && !MainMenuWorld.InWorld && !MainMenuWorld.WantsCurtain
                && FactionScreen.GameCanvasOn() && !m.SettingsMenuOpen && !TestRangeScreen.IsOpen;
            if (!show)
            {
                if (root != null && root.activeSelf)
                {
                    root.SetActive(false);
                    optPlayer = null;
                    selected = null;
                }
                // the menu closed on an open quit question: don't ask again next time
                if (!open && wasOpen && m != null)
                {
                    GameObject p = Q<GameObject>("confirmLeavePanel");
                    if (p != null && p.activeSelf) p.SetActive(false);
                }
                if (!open) wasOpen = false;
                // under NOWT's settings screen the game's menu stays invisible: nothing covers it there
                LeaderboardVeil.Want(LeaderboardVeil.Pause, open && (m.SettingsMenuOpen && SettingsScreen.IsOpen || TestRangeScreen.IsOpen) ? m : null);
                return;
            }
            wasOpen = true;
            if (root == null) Build();
            if (!root.activeSelf) root.SetActive(true);
            LeaderboardVeil.Want(LeaderboardVeil.Pause, m);
            RefreshHead();
            RefreshList();
            RefreshBoards();
            RefreshOptions();
            RefreshAsk();
        }

        // ---------- the game's menu ----------

        private static T F<T>(string field) where T : class => Traverse.Create(Menu).Field(field).GetValue() as T;

        private static bool On(GameObject g) => g != null && g.activeSelf;

        private static void PressField(string field) => HangarScreen.Press(F<Button>(field));

        private static QuitMissionButton Quit => Menu.GetComponentInChildren<QuitMissionButton>(true);

        private static T Q<T>(string field) where T : class
        {
            QuitMissionButton q = Quit;
            return q == null ? null : Traverse.Create(q).Field(field).GetValue() as T;
        }

        private static void PressQuit()
        {
            QuitMissionButton q = Quit;
            HangarScreen.Press(q != null ? q.GetComponent<Button>() : null);
        }

        private static void PressRestart()
        {
            var g = F<GameObject>("restartButton");
            if (g != null) HangarScreen.Press(g.GetComponentInChildren<Button>(true));
        }

        // ---------- build ----------

        private static TextMeshProUGUI Small(Transform p, string text, float x, float y, float w, TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft)
        {
            var l = S.Label(p, "Lbl " + text, Fc.Wide, 18, Label, x, y, w, 26, 0.18f, a);
            l.text = text;
            return l;
        }

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.PauseMenu", 100, S.Scale);
            Transform t = root.transform;

            MenuKit.Clicks(t); // the mission stays clear behind the boxes
            frame = Ui.Place(Ui.Rect("Frame", t), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, H));

            MenuKit.Strips(frame, HeadH - 12f, FootY - 24f);

            // header
            title = S.Label(frame, "Title", Fc.Wide, 18, S.Gold, Pad, 0, 600, HeadH, 0.1f);
            kind = Small(frame, "MISSION", W / 2 - 600, 28, 1200, TextAlignmentOptions.Center);
            mission = S.Label(frame, "Mission", Fc.Wide, 22, S.White, W / 2 - 600, 58, 1200, 36, 0.14f, TextAlignmentOptions.Center);
            mission.overflowMode = TextOverflowModes.Ellipsis;
            Small(frame, "MISSION TIME", W - Pad - 500, 26, 500, TextAlignmentOptions.MidlineRight);
            time = S.Label(frame, "Time", Fc.TextBold, 32, S.White, W - Pad - 500, 54, 500, 40, 0f, TextAlignmentOptions.MidlineRight);

            BuildList();
            for (int i = 0; i < 2; i++) boards[i] = MakeBoard(BoardX + i * (BoardW + BoardGap));

            // footer
            quitBtn = HangarScreen.MakeBtn(frame, "Quit", Pad, FootY, BtnH, "‹ QUIT MISSION", false, PressQuit, shape: HangarScreen.Shape.Back);
            S.KeyHint(frame, 0, FootY + 14, "ESC", "RESUME", out RectTransform esc);
            float x = W - Pad - esc.sizeDelta.x;
            esc.anchoredPosition = new Vector2(x, esc.anchoredPosition.y);
            S.KeyHint(frame, 0, FootY + 14, "RMB", "PLAYER OPTIONS", out rmbHint);
            rmbHint.anchoredPosition = new Vector2(x - 40f - rmbHint.sizeDelta.x, rmbHint.anchoredPosition.y);

            BuildOptions();
            BuildAsk(t);
            Plugin.Log.LogInfo("Pause menu built.");
        }

        private static void BuildList()
        {
            float y = HeadH + (FootY - HeadH - NavH) / 2f;
            resumeBtn = HangarScreen.MakeBtn(frame, "Resume", Pad, y, BtnH, "RESUME ›", true,
                () => PressField("primaryActionButton"), NavW, shape: HangarScreen.Shape.Next);
            resumeBtn.label.alignment = TextAlignmentOptions.MidlineLeft;

            Image box = MenuKit.Box(frame, "List", Pad, y + BtnH + 32, NavW, 10, Color.clear);
            listBox = box.rectTransform;
            Neon n = Neon.Add(listBox, false, true);
            n.SetFill(S.BoxBg);

            AddItem(() => "TEST RANGE", "Dogfights, aces and targets", () => TestRange.Active, TestRangeScreen.Open);
            AddItem(() => "SETTINGS", "Graphics, audio, controls and mods", () => true, () => PressField("settingsButton"));
            AddItem(() => "HIDE UI", "Clear the screen for screenshots", () => On(F<GameObject>("hideUIParent")), () => PressField("hideUIButton"));
            AddItem(() =>
                {
                    string s = F<TMP_Text>("hideHUDButtonLabel")?.text;
                    return string.IsNullOrEmpty(s) ? "HIDE HUD" : s.ToUpperInvariant();
                },
                "Turn the game's 3D HUD off or on", () => On(F<GameObject>("hideUIParent")), () => PressField("hideHUDButton"));
            AddItem(() => "SELECT FACTION", "Stop spectating and join a side",
                () => { var b = F<Button>("openJoinMenuButton"); return b != null && b.gameObject.activeSelf; }, () => PressField("openJoinMenuButton"));
            AddItem(() => "RESTART MISSION", "Start this mission again from the beginning", () => On(F<GameObject>("restartButton")), PressRestart);

            descBox = MenuKit.Box(frame, "DescBox", Pad, 0, NavW, 68, S.BoxBg).rectTransform;
            desc = S.Label(descBox, "Desc", Fc.Text, 30, DescC, 40, 12, NavW - 40, 44);
        }

        private static void AddItem(Func<string> text, string desc, Func<bool> shown, Action click)
        {
            var it = new Item { text = text, desc = desc, shown = shown, click = click };
            it.bg = MenuKit.Box(listBox, "Item", 2, 0, NavW - 4, ItemH, Color.clear);
            it.label = S.Label(it.bg.transform, "Label", Fc.Wide, 22, S.White, 38, 0, NavW - 60, ItemH, 0.14f);
            it.line = MenuKit.Box(it.bg.transform, "Line", 0, ItemH - 2, NavW - 4, 2, S.Line);
            it.hit = MenuKit.Hit(it.bg, () => it.click());
            items.Add(it);
        }

        private static Board MakeBoard(float x)
        {
            var b = new Board();
            Image bg = MenuKit.Box(frame, "Board", x, HeadH, BoardW, BoardMinH, Color.clear);
            b.rt = bg.rectTransform;
            Neon.Add(b.rt, false, true).SetFill(S.BoxBg);

            Image eb = MenuKit.Box(b.rt, "EmblemBox", 32, 34, 112, 112, Color.clear);
            Neon.Add(eb.transform, false, true).SetFill(EmblemFill);
            b.emblem = MenuKit.Box(eb.transform, "Emblem", 10, 10, 92, 92, Color.white);
            b.emblem.preserveAspect = true;
            b.name = S.Label(b.rt, "Name", Fc.Wide, 24, S.White, 176, 34, BoardW - 176 - 230, 112, 0.14f);
            b.name.enableWordWrapping = true;
            Small(b.rt, "SCORE", ScoreR - 220, 46, 220, TextAlignmentOptions.MidlineRight);
            b.score = S.Label(b.rt, "Score", Fc.TextBold, 48, S.White, ScoreR - 220, 76, 220, 56, 0f, TextAlignmentOptions.MidlineRight);

            b.cols = MenuKit.Box(b.rt, "Columns", 2, BoardHeadH, BoardW - 4, ColsH, ColsFill);
            MenuKit.Box(b.cols.transform, "Top", 0, 0, BoardW - 4, 2, S.Line);
            MenuKit.Box(b.cols.transform, "Bottom", 0, ColsH - 2, BoardW - 4, 2, S.Line);
            Small(b.cols.transform, "PLAYER", 30, 17, 300);
            Small(b.cols.transform, "RANK", RankR - 2 - 200, 17, 200, TextAlignmentOptions.MidlineRight);
            Small(b.cols.transform, "SCORE", ScoreR - 2 - 200, 17, 200, TextAlignmentOptions.MidlineRight);

            b.scroll = HangarScreen.Scroller(b.rt, "Rows", 2, BoardHeadH + ColsH, BoardW - 4, 100, out b.content, barX: BoardW - 12);
            b.scroll.scrollSensitivity = RowH;
            b.viewport = b.scroll.viewport;
            b.empty = Small(b.rt, "NO PLAYERS", 0, 0, BoardW, TextAlignmentOptions.Center);
            return b;
        }

        private static Row MakeRow(Board b, int i)
        {
            var r = new Row();
            r.bg = MenuKit.Box(b.content, "Row", 0, i * RowH, BoardW - 4, RowH, Color.clear);
            MenuKit.Box(r.bg.transform, "Line", 0, RowH - 2, BoardW - 4, 2, RowLine);
            r.name = S.Label(r.bg.transform, "Name", Fc.Text, 30, S.White, 30, 0, BoardW * 0.62f, RowH - 2);
            r.name.overflowMode = TextOverflowModes.Ellipsis;
            r.name.richText = true;
            r.rank = S.Label(r.bg.transform, "Rank", Fc.Text, 30, S.White, RankR - 2 - 120, 0, 120, RowH - 2, 0f, TextAlignmentOptions.MidlineRight);
            r.score = S.Label(r.bg.transform, "Score", Fc.Text, 30, S.White, ScoreR - 2 - 180, 0, 180, RowH - 2, 0f, TextAlignmentOptions.MidlineRight);
            r.hit = MenuKit.Hit(r.bg, () => { });
            r.hit.rightClick = e => OpenOptions(b, r, e.position);

            // a running vote kick on this player: the game's yes / no
            r.yes = HangarScreen.MakeBtn(r.bg.transform, "VoteYes", 0, 8, RowH - 18, "KICK", false,
                () => { if (r.entry != null) HangarScreen.Press(EntryYes(r.entry)); }, 110, 14f);
            r.no = HangarScreen.MakeBtn(r.bg.transform, "VoteNo", 0, 8, RowH - 18, "KEEP", false,
                () => { if (r.entry != null) HangarScreen.Press(EntryNo(r.entry)); }, 110, 14f);
            float right = RankR - 90f;
            MenuKit.Move(r.no.rt, right - 110, 8, 110, RowH - 18);
            MenuKit.Move(r.yes.rt, right - 230, 8, 110, RowH - 18);
            r.yes.rt.gameObject.SetActive(false);
            r.no.rt.gameObject.SetActive(false);
            return r;
        }

        private static void BuildOptions()
        {
            Image box = MenuKit.Box(frame, "PlayerOptions", 0, 0, 360, 10, Color.clear);
            box.raycastTarget = true;
            optBox = box.rectTransform;
            Neon.Add(optBox, false, true).SetFill(S.BoxBg);
            AddOpt("showProfileButton", "STEAM PROFILE", null);
            AddOpt("muteButton", null, "muteButtonText");
            AddOpt("blockButton", null, "blockButtonText");
            AddOpt("kickButton", null, "kickButtonText");
            AddOpt("banButton", "BAN", null);
            optBox.gameObject.SetActive(false);
        }

        private static void AddOpt(string field, string text, string textField)
        {
            var o = new Opt { field = field, text = text, textField = textField };
            o.bg = MenuKit.Box(optBox, "Option", 2, 0, 356, 68, Color.clear);
            o.label = S.Label(o.bg.transform, "Label", Fc.Wide, 18, S.White, 26, 0, 320, 68, 0.1f);
            o.hit = MenuKit.Hit(o.bg, () => PickOption(o));
            opts.Add(o);
        }

        private static void BuildAsk(Transform t)
        {
            Image clicks = MenuKit.Clicks(t); // over the menu: only the question can be clicked
            ask = clicks.gameObject;
            const float w = 920f, h = 400f;
            RectTransform box = Ui.Place(Ui.Rect("Box", clicks.transform), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h));
            Neon.Add(box, false, true).SetFill(S.BoxBg);
            S.Label(box, "Title", Fc.Wide, 24, S.Gold, 48, 48, w - 96, 34, 0.14f).text = "END THE GAME?";
            askText = S.Label(box, "Text", Fc.Text, 34, S.White, 48, 108, w - 96, 130, 0f, TextAlignmentOptions.TopLeft);
            askText.enableWordWrapping = true;
            askEnd = HangarScreen.MakeBtn(box, "End", 0, 0, BtnH, "END GAME", false, () => HangarScreen.Press(Q<Button>("confirmLeaveButton")));
            askCancel = HangarScreen.MakeBtn(box, "Cancel", 0, 0, BtnH, "CANCEL", false, () => Q<GameObject>("confirmLeavePanel")?.SetActive(false));
            float x = w - 48 - askEnd.rt.sizeDelta.x;
            MenuKit.Move(askEnd.rt, x, h - 48 - BtnH, askEnd.rt.sizeDelta.x, BtnH);
            x -= 32 + askCancel.rt.sizeDelta.x;
            MenuKit.Move(askCancel.rt, x, h - 48 - BtnH, askCancel.rt.sizeDelta.x, BtnH);
            ask.SetActive(false);
        }

        // ---------- every frame ----------

        private static void RefreshHead()
        {
            bool multi = GameManager.gameState == GameState.Multiplayer;
            Ui.SetText(title, multi ? "MENU" : "PAUSED"); // a multiplayer mission runs on
            string name = F<TMP_Text>("mainTitleText")?.text ?? "";
            Ui.SetText(mission, name.ToUpperInvariant());
            Ui.SetText(time, F<TMP_Text>("secondaryTitleText")?.text ?? "");

            bool won = On(F<GameObject>("missionSucceededPanel")), lost = On(F<GameObject>("missionFailedPanel"));
            Ui.SetText(kind, won ? "MISSION SUCCEEDED" : lost ? "MISSION FAILED"
                : multi && name != MissionManager.CurrentMission?.Name ? "SERVER" : "MISSION");
            kind.color = won ? Good : lost ? Bad : Label;

            string q = Q<TMP_Text>("buttonText")?.text; // "return to editor" when the mission runs from the editor
            HangarScreen.Relabel(quitBtn, "‹ " + (string.IsNullOrEmpty(q) ? "QUIT MISSION" : q.ToUpperInvariant()));
            HangarScreen.Paint(quitBtn, true);
            HangarScreen.Paint(resumeBtn, true);
            if (rmbHint.gameObject.activeSelf != multi) rmbHint.gameObject.SetActive(multi);
        }

        private static void RefreshList()
        {
            int key = 0;
            for (int i = 0; i < items.Count; i++) if (items[i].shown()) key |= 1 << i;
            if (key != layoutKey)
            {
                layoutKey = key;
                float y = 0f;
                Item last = null;
                for (int i = 0; i < items.Count; i++)
                {
                    Item it = items[i];
                    bool on = (key & (1 << i)) != 0;
                    it.bg.gameObject.SetActive(on);
                    if (!on) continue;
                    it.bg.rectTransform.anchoredPosition = new Vector2(2, -y);
                    it.line.enabled = true;
                    y += ItemH;
                    last = it;
                }
                if (last != null) last.line.enabled = false;
                listBox.sizeDelta = new Vector2(NavW, y);
                descBox.anchoredPosition = new Vector2(Pad, listBox.anchoredPosition.y - y - 16);
                selected = null;
            }
            foreach (Item it in items) if (it.bg.gameObject.activeSelf && it.hit.hover) selected = it;
            if (selected == null) selected = items.Find(i => i.shown());
            foreach (Item it in items)
            {
                if (!it.bg.gameObject.activeSelf) continue;
                Ui.SetText(it.label, it.text());
                it.label.color = it == selected ? S.Gold : S.White;
                it.bg.color = it.hit.hover ? HotFill : Color.clear;
            }
            Ui.SetText(desc, selected.desc);
        }

        private static void RefreshBoards()
        {
            var list = F<LeaderboardFactionList>("factionList");
            int most = 0;
            bool relay = false;
            for (int i = 0; i < boards.Length; i++)
            {
                Board b = boards[i];
                LeaderboardFactionItem item = list != null && i < list.Displays.Count ? list.Displays[i] : null;
                bool on = item != null && item.HQ != null;
                if (b.rt.gameObject.activeSelf != on) b.rt.gameObject.SetActive(on);
                if (!on) { b.hq = null; continue; }
                if (b.hq != item.HQ)
                {
                    b.hq = item.HQ;
                    Faction f = b.hq.faction;
                    b.name.text = (f != null ? f.factionExtendedName : b.hq.name ?? "").ToUpperInvariant();
                    b.emblem.sprite = f != null ? f.factionColorLogo : null;
                    b.emblem.enabled = b.emblem.sprite != null;
                }
                Ui.SetText(b.score, $"{b.hq.factionScore:F1}");

                IReadOnlyList<LeaderboardPlayerEntry> entries = item.Entries;
                int n = entries?.Count ?? 0;
                most = Mathf.Max(most, n);
                while (b.rows.Count < n) b.rows.Add(MakeRow(b, b.rows.Count));
                if (n != b.shownRows)
                {
                    b.shownRows = n;
                    relay = true;
                    for (int k = 0; k < b.rows.Count; k++) b.rows[k].bg.gameObject.SetActive(k < n);
                    b.content.sizeDelta = new Vector2(BoardW - 4, n * RowH);
                    b.cols.gameObject.SetActive(n > 0);
                    b.empty.gameObject.SetActive(n == 0);
                }
                for (int k = 0; k < n; k++) Fill(b.rows[k], entries[k]);
            }

            // both boards as tall as the longer list needs, centred; a longer one scrolls
            float h = Mathf.Clamp(BoardHeadH + ColsH + most * RowH + 2, BoardMinH, BoardMaxH);
            if (!relay && h == boardsH) return;
            boardsH = h;
            float y = HeadH + (FootY - HeadH - h) / 2f, rowsY = BoardHeadH + ColsH, rowsH = h - rowsY - 2;
            for (int i = 0; i < boards.Length; i++)
            {
                Board b = boards[i];
                MenuKit.Move(b.rt, BoardX + i * (BoardW + BoardGap), y, BoardW, h);
                MenuKit.Move(b.viewport, 2, rowsY, BoardW - 4, rowsH);
                MenuKit.Move((RectTransform)b.scroll.verticalScrollbar.transform, BoardW - 12, rowsY, 6, rowsH);
                MenuKit.Move(b.empty.rectTransform, 0, BoardHeadH + (h - BoardHeadH) / 2f - 13, BoardW, 26);
            }
        }

        private static void Fill(Row r, LeaderboardPlayerEntry e)
        {
            r.entry = e;
            if (e == null) return;
            bool me = e.Player != null && GameManager.IsLocalPlayer(e.Player), voted = EntryVoted(e);
            Ui.SetText(r.name, (EntryName(e).text ?? "").TrimStart()); // with the game's (M) / (B) marks
            Ui.SetText(r.rank, EntryRank(e).text);
            Ui.SetText(r.score, EntryScore(e).text);
            Color c = voted ? Bad : me ? S.Gold : S.White;
            r.name.color = r.rank.color = r.score.color = c;
            r.bg.color = r.hit.hover ? HotFill : me ? MeFill : Color.clear;

            bool vote = On(EntryVote(e));
            if (r.yes.rt.gameObject.activeSelf != vote)
            {
                r.yes.rt.gameObject.SetActive(vote);
                r.no.rt.gameObject.SetActive(vote);
                r.name.rectTransform.sizeDelta = new Vector2(vote ? RankR - 90 - 230 - 50 : BoardW * 0.62f, RowH - 2);
            }
            if (vote)
            {
                HangarScreen.Paint(r.yes, true);
                HangarScreen.Paint(r.no, true);
            }
        }

        // ---------- player options ----------

        private static LeaderBoardRightClickMenu optMenu;

        private static void OpenOptions(Board b, Row r, Vector2 at)
        {
            Player p = r.entry != null ? r.entry.Player : null;
            if (p == null) return;
            var list = F<LeaderboardFactionList>("factionList");
            optMenu = null;
            foreach (LeaderboardFactionItem item in list.Displays)
                if (item != null && item.HQ == b.hq) optMenu = ItemOptions(item);
            if (optMenu == null) return;
            optPlayer = p;
            optAt = at;
            optOpened = Time.unscaledTime;
            optMenu.ShowWithPlayer(p, at); // the game's own, unseen: it decides which options there are
        }

        private static void PickOption(Opt o)
        {
            Player p = optPlayer;
            optPlayer = null;
            if (p == null || optMenu == null) return;
            // the click may have closed the game's menu and dropped its player: point it at them again
            optMenu.ShowWithPlayer(p, optAt);
            Button b = Traverse.Create(optMenu).Field(o.field).GetValue<Button>();
            if (b != null && b.gameObject.activeSelf) HangarScreen.Press(b);
        }

        private static void RefreshOptions()
        {
            if (optPlayer != null && Time.unscaledTime > optOpened + 0.1f
                && (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1))
                && !RectTransformUtility.RectangleContainsScreenPoint(optBox, Input.mousePosition, null))
                optPlayer = null;

            bool on = optPlayer != null && optMenu != null;
            if (optBox.gameObject.activeSelf != on) optBox.gameObject.SetActive(on);
            if (!on) return;

            Traverse m = Traverse.Create(optMenu);
            float y = 2f;
            foreach (Opt o in opts)
            {
                Button b = m.Field(o.field).GetValue<Button>();
                bool shown = b != null && b.gameObject.activeSelf;
                if (o.bg.gameObject.activeSelf != shown) o.bg.gameObject.SetActive(shown);
                if (!shown) continue;
                o.bg.rectTransform.anchoredPosition = new Vector2(2, -y);
                y += 68f;
                Ui.SetText(o.label, o.text ?? (m.Field(o.textField).GetValue<TextMeshProUGUI>()?.text ?? "").ToUpperInvariant());
                bool hot = b.interactable && o.hit.hover;
                o.label.color = !b.interactable ? S.Faint : hot ? S.Gold : o.field == "banButton" ? Bad : S.White;
                o.bg.color = hot ? HotFill : Color.clear;
            }
            optBox.sizeDelta = new Vector2(360, y + 2);

            // at the pointer, kept on the screen
            RectTransformUtility.ScreenPointToLocalPointInRectangle(frame, optAt, null, out Vector2 local);
            float x = Mathf.Clamp(local.x + W / 2f, 0f, W - 360f), top = Mathf.Clamp(H / 2f - local.y, 0f, H - y - 2f);
            optBox.anchoredPosition = new Vector2(x, -top);
        }

        private static void RefreshAsk()
        {
            bool on = On(Q<GameObject>("confirmLeavePanel"));
            if (ask.activeSelf != on) ask.SetActive(on);
            if (!on) return;
            Ui.SetText(askText, Q<TMP_Text>("leaveWarning")?.text ?? "");
            HangarScreen.Paint(askCancel, true);
            HangarScreen.Paint(askEnd, true);
            askEnd.label.color = Bad;
        }
    }

    /// <summary>
    /// Makes the game's LeaderboardMenu invisible (still open and working) while the faction screen or the pause menu
    /// draws over it. One place for both, so handing over from one to the other restores the menu properly.
    /// </summary>
    internal static class LeaderboardVeil
    {
        internal const int Join = 0, Pause = 1;
        private static readonly LeaderboardMenu[] wants = new LeaderboardMenu[2];
        private static CanvasGroup group;
        private static bool added, hiding, oldRaycasts = true;
        private static float oldAlpha = 1f;

        /// <summary>A screen covers this menu; null: it doesn't any more.</summary>
        public static void Want(int who, LeaderboardMenu menu)
        {
            wants[who] = menu;
            LeaderboardMenu m = wants[Join] != null ? wants[Join] : wants[Pause];
            if (m != null) Hide(m); else Show();
        }

        private static void Hide(LeaderboardMenu menu)
        {
            if (hiding && group != null) return;
            group = menu.GetComponent<CanvasGroup>();
            added = group == null;
            if (added) group = menu.gameObject.AddComponent<CanvasGroup>();
            else { oldAlpha = group.alpha; oldRaycasts = group.blocksRaycasts; }
            group.alpha = 0f;
            group.blocksRaycasts = false;
            hiding = true;
        }

        private static void Show()
        {
            if (!hiding) return;
            hiding = false;
            if (group == null) return;
            // back to normal at once: Destroy only takes effect at the end of the frame
            group.alpha = added ? 1f : oldAlpha;
            group.blocksRaycasts = added || oldRaycasts;
            if (added) UnityEngine.Object.DestroyImmediate(group);
            group = null;
        }
    }
}

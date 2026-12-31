using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using C = NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using Player = NuclearOption.Networking.Player;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Pause menu: drawn over the game's LeaderboardMenu while it is open in Leaderboard mode. One column on the
    /// left (Compact, the size rule), so the mission stays in view: Resume and the menu list, under them the score of
    /// both sides with their players. Quit mission is in the bottom left corner. The game's menu stays open underneath,
    /// invisible: every action presses its own button, and the rows, votes and right-click options are read from it.
    /// Esc stays the game's. Join mode is FactionScreen's.
    /// </summary>
    internal static class PauseScreen
    {
        private const float H = C.ScreenH, ColW = 660f;
        private static float W => C.ScreenW;
        private const float InW = ColW - 2f * C.Pad, ItemH = 72f, ItemSide = 16f, DescH = 48f, ResumeH = 88f;
        // a side's block in the scores: its line, the columns' heads, a row for each player
        private const float SideH = 64f, ColsH = 40f, RowH = 56f, SideGap = 28f;
        private const float RankR = InW - 130f, ScoreR = InW, NameW = RankR - 60f - 12f;
        private const float VoteW = 96f, ScorePad = C.Pad - 12f;

        private static LeaderboardMenu Menu => FactionScreen.menu;

        private static GameObject root;
        private static RectTransform frame;
        private static bool failed, wasOpen;
        private static TextMeshProUGUI title, mission, time, desc;
        private static HangarScreen.SBtn resumeBtn, quitBtn;

        // the list on the left
        private class Item
        {
            public Func<string> text;
            public string desc;
            public Func<bool> shown;
            public Action click;
            public Plate plate;
            public TextMeshProUGUI label;
            public Hit hit;
        }
        private static readonly List<Item> items = new List<Item>();
        private static RectTransform menuBox, listBox;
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
            public RectTransform rt;
            public Image emblem;
            public GameObject cols;
            public TextMeshProUGUI name, score;
            public readonly List<Row> rows = new List<Row>();
            public int shownRows = -1;
            public FactionHQ hq;
        }
        private static readonly Board[] boards = new Board[2];
        private static RectTransform scoreBox, scoreContent;
        private static ScrollRect scoreScroll;
        private static RectTransform cornerKeys;
        private static RectTransform escHint, rmbHint;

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
            if (MenuKit.Outdated(ref root)) Build();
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
            var l = S.Label(p, "Lbl " + text, Fc.Text, C.Caption, S.Dim, x, y, w, ColsH, 0f, a);
            l.text = text;
            return l;
        }

        private static void Build()
        {
            // nothing of a page built before for another screen
            items.Clear();
            opts.Clear();
            selected = null;
            layoutKey = -1;
            root = MenuKit.Canvas("NOWT.PauseMenu", 100, C.Scale);
            Transform t = root.transform;

            MenuKit.Clicks(t); // the mission stays clear behind the boxes
            frame = Ui.Place(Ui.Rect("Frame", t), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, H));

            // the strip at the top: paused, the mission, its clock
            MenuKit.HeadStrip(frame, C.Strip);
            title = S.Label(frame, "Title", Fc.TextMedium, C.Label, S.White, C.Edge, 0, 300, C.Strip);
            float midW = Mathf.Min(1600f, W - 2f * (C.Edge + 460f));
            mission = HangarScreen.Cut(frame, "Mission", Fc.TextMedium, C.Label, S.White, (W - midW) / 2f, 0, midW, C.Strip, TextAlignmentOptions.Center);
            mission.richText = true;
            HangarScreen.ShrinkToFit(mission, 24f);
            time = S.Label(frame, "Time", Fc.TextMedium, C.Reading, S.White, W - C.Edge - 540, 0, 540, C.Strip, 0f, TextAlignmentOptions.MidlineRight);
            time.richText = true;

            BuildList();
            BuildScores();

            // the corner: the way out and the keys
            quitBtn = HangarScreen.MakeBtn(frame, "Quit", C.Edge, C.FootY, C.GoH, "Quit mission", false, PressQuit, padding: 48f, loose: true);
            cornerKeys = MenuKit.Box(frame, "Keys", 0, C.FootY, 10, C.GoH, S.Panel).rectTransform;
            S.KeyHint(cornerKeys, C.Pad, 0, "Esc", "Resume", out escHint, C.GoH, C.Caption);
            S.KeyHint(cornerKeys, 0, 0, "Right click", "Player options", out rmbHint, C.GoH, C.Caption);

            BuildOptions();
            BuildAsk(t);
            Plugin.Log.LogInfo("Pause menu built.");
        }

        private static void BuildList()
        {
            menuBox = C.Panel(frame, "Menu", C.Edge, C.PanelY, ColW, 100);
            resumeBtn = HangarScreen.MakeBtn(menuBox, "Resume", C.Pad, C.Pad, ResumeH, "RESUME", true,
                () => PressField("primaryActionButton"), InW, C.Title);
            listBox = MenuKit.TL(menuBox, "List", C.Pad, C.Pad + ResumeH + C.TileGap, InW, 10);

            AddItem(() => "Test range", "Dogfights, aces and targets", () => TestRange.Active, TestRangeScreen.Open);
            AddItem(() => "Settings", "Graphics, audio, controls and mods", () => true, () => PressField("settingsButton"));
            AddItem(() => "Hide UI", "Clear the screen for screenshots", () => On(F<GameObject>("hideUIParent")), () => PressField("hideUIButton"));
            AddItem(() =>
                {
                    string s = F<TMP_Text>("hideHUDButtonLabel")?.text;
                    return string.IsNullOrEmpty(s) ? "Hide HUD" : NOWT.HangarText.Sentence(s);
                },
                "Turn the game's 3D HUD off or on", () => On(F<GameObject>("hideUIParent")), () => PressField("hideHUDButton"));
            AddItem(() => "Select faction", "Stop spectating and join a side",
                () => { var b = F<Button>("openJoinMenuButton"); return b != null && b.gameObject.activeSelf; }, () => PressField("openJoinMenuButton"));
            AddItem(() => "Restart mission", "Start this mission again from the beginning", () => On(F<GameObject>("restartButton")), PressRestart);

            desc = S.Label(menuBox, "Desc", Fc.Text, C.Caption, S.Dim, C.Pad, 0, InW, DescH);
            HangarScreen.ShrinkToFit(desc, 22f);
        }

        private static void AddItem(Func<string> text, string desc, Func<bool> shown, Action click)
        {
            var it = new Item { text = text, desc = desc, shown = shown, click = click };
            RectTransform rt = MenuKit.TL(listBox, "Item", -ItemSide, 0, InW + 2f * ItemSide, ItemH);
            it.plate = rt.gameObject.AddComponent<Plate>();
            it.label = S.Label(rt, "Label", Fc.TextMedium, C.Title, S.White, ItemSide, 0, InW, ItemH);
            it.hit = MenuKit.Hit(it.plate, () => it.click());
            items.Add(it);
        }

        private static void BuildScores()
        {
            scoreBox = C.Panel(frame, "Scores", C.Edge, 0, ColW, 100);
            scoreScroll = C.Scroller(scoreBox, "Rows", C.Pad, ScorePad, InW, 100, out scoreContent);
            for (int i = 0; i < boards.Length; i++) boards[i] = MakeBoard();
        }

        private static Board MakeBoard()
        {
            var b = new Board { rt = MenuKit.TL(scoreContent, "Side", 0, 0, InW, SideH) };
            b.emblem = MenuKit.Picture(b.rt, "Emblem", 0, 10, 44, 44, Color.white);
            b.name = HangarScreen.Cut(b.rt, "Name", Fc.TextMedium, C.Reading, S.White, 60, 0, ScoreR - 150 - 60, SideH);
            HangarScreen.ShrinkToFit(b.name, 24f);
            b.score = S.Label(b.rt, "Score", Fc.TextMedium, C.Title, S.White, ScoreR - 142, 0, 142, SideH, 0f, TextAlignmentOptions.MidlineRight);
            RectTransform cols = MenuKit.TL(b.rt, "Columns", 0, SideH, InW, ColsH);
            b.cols = cols.gameObject;
            Small(cols, "Player", 0, 0, 200);
            Small(cols, "Rank", RankR - 100, 0, 100, TextAlignmentOptions.MidlineRight);
            Small(cols, "Score", ScoreR - 100, 0, 100, TextAlignmentOptions.MidlineRight);
            return b;
        }

        private static Row MakeRow(Board b, int i)
        {
            var r = new Row();
            r.bg = MenuKit.Box(b.rt, "Row", 0, SideH + ColsH + i * RowH, InW, RowH, Color.clear);
            r.name = HangarScreen.Cut(r.bg.transform, "Name", Fc.Text, 32, S.White, 0, 0, NameW, RowH);
            r.name.richText = true;
            HangarScreen.ShrinkToFit(r.name, 22f);
            r.rank = S.Label(r.bg.transform, "Rank", Fc.Text, 32, S.White, RankR - 60, 0, 60, RowH, 0f, TextAlignmentOptions.MidlineRight);
            r.score = S.Label(r.bg.transform, "Score", Fc.Text, 32, S.White, ScoreR - 118, 0, 118, RowH, 0f, TextAlignmentOptions.MidlineRight);
            r.hit = MenuKit.Hit(r.bg, () => { });
            r.hit.rightClick = e => OpenOptions(b, r, e.position);

            // a running vote kick on this player: the game's yes / no, in place of rank and score
            r.yes = HangarScreen.MakeBtn(r.bg.transform, "VoteYes", 0, 6, RowH - 12, "Kick", false,
                () => { if (r.entry != null) HangarScreen.Press(EntryYes(r.entry)); }, VoteW, C.Caption);
            r.no = HangarScreen.MakeBtn(r.bg.transform, "VoteNo", 0, 6, RowH - 12, "Keep", false,
                () => { if (r.entry != null) HangarScreen.Press(EntryNo(r.entry)); }, VoteW, C.Caption);
            MenuKit.Move(r.no.rt, ScoreR - VoteW, 6, VoteW, RowH - 12);
            MenuKit.Move(r.yes.rt, ScoreR - 2 * VoteW - C.TileGap, 6, VoteW, RowH - 12);
            r.yes.rt.gameObject.SetActive(false);
            r.no.rt.gameObject.SetActive(false);
            return r;
        }

        private const float OptW = 340f;

        private static void BuildOptions()
        {
            optBox = C.Panel(frame, "PlayerOptions", 0, 0, OptW, 10);
            AddOpt("showProfileButton", "Steam profile", null);
            AddOpt("muteButton", null, "muteButtonText");
            AddOpt("blockButton", null, "blockButtonText");
            AddOpt("kickButton", null, "kickButtonText");
            AddOpt("banButton", "Ban", null);
            optBox.gameObject.SetActive(false);
        }

        private static void AddOpt(string field, string text, string textField)
        {
            var o = new Opt { field = field, text = text, textField = textField };
            o.bg = MenuKit.Box(optBox, "Option", 2, 0, OptW - 4, C.RowH, Color.clear);
            o.label = S.Label(o.bg.transform, "Label", Fc.TextMedium, C.Label, S.White, 20, 0, OptW - 44, C.RowH);
            HangarScreen.ShrinkToFit(o.label, 22f);
            o.hit = MenuKit.Hit(o.bg, () => PickOption(o));
            opts.Add(o);
        }

        private static void BuildAsk(Transform t)
        {
            Image clicks = MenuKit.Clicks(t); // over the menu: only the question can be clicked
            ask = clicks.gameObject;
            const float w = 880f, h = 380f, pad = 48f;
            RectTransform box = Ui.Place(Ui.Rect("Box", clicks.transform), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h));
            Plate.Add(box, S.Panel);
            S.Label(box, "Title", Fc.TextMedium, C.Title, S.White, pad, pad - 6, w - 2 * pad, C.HeadingH).text = "End the game?";
            askText = S.Label(box, "Text", Fc.Text, C.Reading, S.White, pad, pad + 64, w - 2 * pad, h - 3 * pad - 50 - C.ButtonH, 0f, TextAlignmentOptions.TopLeft);
            askText.enableWordWrapping = true;
            askEnd = HangarScreen.MakeBtn(box, "End", 0, 0, C.ButtonH, "End game", false, () => HangarScreen.Press(Q<Button>("confirmLeaveButton")), size: C.Label);
            askCancel = HangarScreen.MakeBtn(box, "Cancel", 0, 0, C.ButtonH, "Cancel", false, () => Q<GameObject>("confirmLeavePanel")?.SetActive(false), size: C.Label);
            float x = w - pad - askEnd.rt.sizeDelta.x;
            MenuKit.Move(askEnd.rt, x, h - pad - C.ButtonH, askEnd.rt.sizeDelta.x, C.ButtonH);
            x -= C.Gap + askCancel.rt.sizeDelta.x;
            MenuKit.Move(askCancel.rt, x, h - pad - C.ButtonH, askCancel.rt.sizeDelta.x, C.ButtonH);
            ask.SetActive(false);
        }

        // ---------- every frame ----------

        private static void RefreshHead()
        {
            bool multi = GameManager.gameState == GameState.Multiplayer;
            Ui.SetText(title, multi ? "Menu" : "Paused"); // a multiplayer mission runs on
            string name = F<TMP_Text>("mainTitleText")?.text ?? "";
            bool won = On(F<GameObject>("missionSucceededPanel")), lost = On(F<GameObject>("missionFailedPanel"));
            string end = won ? $"   <color=#{ColorUtility.ToHtmlStringRGB(S.Good)}>Mission succeeded</color>"
                : lost ? $"   <color=#{ColorUtility.ToHtmlStringRGB(S.Red)}>Mission failed</color>" : "";
            Ui.SetText(mission, name + end);
            Ui.SetText(time, $"<size=80%><color=#{ColorUtility.ToHtmlStringRGB(S.Dim)}>Mission time</color></size>  {F<TMP_Text>("secondaryTitleText")?.text}");

            string q = Q<TMP_Text>("buttonText")?.text; // "return to editor" when the mission runs from the editor
            HangarScreen.Relabel(quitBtn, (string.IsNullOrEmpty(q) ? "Quit mission" : NOWT.HangarText.Sentence(q)));
            HangarScreen.Paint(quitBtn, true);
            HangarScreen.Paint(resumeBtn, true);
            if (rmbHint.gameObject.activeSelf != multi) rmbHint.gameObject.SetActive(multi);
            cornerKeys.anchoredPosition = new Vector2(C.Edge + quitBtn.rt.sizeDelta.x + C.TileGap, -C.FootY);
            float x = C.Pad + escHint.sizeDelta.x + C.Pad;
            rmbHint.anchoredPosition = new Vector2(x, 0f);
            if (multi) x += rmbHint.sizeDelta.x + C.Pad;
            cornerKeys.sizeDelta = new Vector2(x, C.GoH);
        }

        private static void RefreshList()
        {
            int key = 0;
            for (int i = 0; i < items.Count; i++) if (items[i].shown()) key |= 1 << i;
            if (key != layoutKey)
            {
                layoutKey = key;
                float y = 0f;
                for (int i = 0; i < items.Count; i++)
                {
                    Item it = items[i];
                    bool on = (key & (1 << i)) != 0;
                    it.plate.gameObject.SetActive(on);
                    if (!on) continue;
                    it.plate.rectTransform.anchoredPosition = new Vector2(-ItemSide, -y);
                    y += ItemH;
                }
                listBox.sizeDelta = new Vector2(InW, y);
                float top = C.Pad + ResumeH + C.TileGap + y + 6f;
                desc.rectTransform.anchoredPosition = new Vector2(desc.rectTransform.anchoredPosition.x, -top);
                menuBox.sizeDelta = new Vector2(ColW, top + DescH + C.Pad - 14f);
                selected = null;
            }
            foreach (Item it in items) if (it.plate.gameObject.activeSelf && it.hit.hover) selected = it;
            if (selected == null) selected = items.Find(i => i.shown());
            foreach (Item it in items)
            {
                if (!it.plate.gameObject.activeSelf) continue;
                Ui.SetText(it.label, it.text());
                it.plate.SetFill(it.hit.hover ? S.Hover : Color.clear);
            }
            Ui.SetText(desc, selected.desc);
        }

        private static void RefreshBoards()
        {
            var list = F<LeaderboardFactionList>("factionList");
            float y = 0f;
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
                    b.name.text = f != null ? f.factionExtendedName : b.hq.name ?? "";
                    b.emblem.sprite = f != null ? f.factionColorLogo : null;
                    b.emblem.enabled = b.emblem.sprite != null;
                }
                Ui.SetText(b.score, $"{b.hq.factionScore:F1}");

                IReadOnlyList<LeaderboardPlayerEntry> entries = item.Entries;
                int n = entries?.Count ?? 0;
                while (b.rows.Count < n) b.rows.Add(MakeRow(b, b.rows.Count));
                if (n != b.shownRows)
                {
                    b.shownRows = n;
                    for (int k = 0; k < b.rows.Count; k++) b.rows[k].bg.gameObject.SetActive(k < n);
                    b.cols.SetActive(n > 0);
                }
                for (int k = 0; k < n; k++) Fill(b.rows[k], entries[k]);

                if (y > 0f) y += SideGap;
                float h = SideH + (n > 0 ? ColsH + n * RowH : 0f);
                MenuKit.Move(b.rt, 0, y, InW, h);
                y += h;
            }

            // under the menu, as tall as both sides need; more players than fit scroll
            float top = C.PanelY + menuBox.sizeDelta.y + C.Gap;
            float rows = PanelFit.Height(y, C.FootY - C.Edge - top - 2f * ScorePad);
            if (scoreBox.gameObject.activeSelf != y > 0f) scoreBox.gameObject.SetActive(y > 0f);
            scoreContent.sizeDelta = new Vector2(InW, y);
            MenuKit.Move(scoreBox, C.Edge, top, ColW, rows + 2f * ScorePad);
            C.MoveScroller(scoreScroll, C.Pad, ScorePad, InW, rows);
        }

        private static void Fill(Row r, LeaderboardPlayerEntry e)
        {
            r.entry = e;
            if (e == null) return;
            bool me = e.Player != null && GameManager.IsLocalPlayer(e.Player), voted = EntryVoted(e);
            Ui.SetText(r.name, (EntryName(e).text ?? "").TrimStart()); // with the game's (M) / (B) marks
            Ui.SetText(r.rank, EntryRank(e).text);
            Ui.SetText(r.score, EntryScore(e).text);
            Color c = voted ? S.Red : S.White;
            r.name.color = r.rank.color = r.score.color = c;
            r.bg.color = r.hit.hover ? S.Hover : me ? S.Picked : Color.clear;

            bool vote = On(EntryVote(e));
            if (r.yes.rt.gameObject.activeSelf != vote)
            {
                r.yes.rt.gameObject.SetActive(vote);
                r.no.rt.gameObject.SetActive(vote);
                r.rank.gameObject.SetActive(!vote);
                r.score.gameObject.SetActive(!vote);
                r.name.rectTransform.sizeDelta = new Vector2(vote ? ScoreR - 2 * VoteW - C.TileGap - 20f : NameW, r.name.rectTransform.sizeDelta.y);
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
                y += C.RowH;
                Ui.SetText(o.label, o.text ?? NOWT.HangarText.Sentence(m.Field(o.textField).GetValue<TextMeshProUGUI>()?.text));
                bool hot = b.interactable && o.hit.hover;
                o.label.color = !b.interactable ? S.Faint : hot ? S.White : o.field == "banButton" ? S.Red : S.White;
                o.bg.color = hot ? S.Hover : Color.clear;
            }
            optBox.sizeDelta = new Vector2(OptW, y + 2);

            // at the pointer, kept on the screen
            RectTransformUtility.ScreenPointToLocalPointInRectangle(frame, optAt, null, out Vector2 local);
            float x = Mathf.Clamp(local.x + W / 2f, 0f, W - OptW), top = Mathf.Clamp(H / 2f - local.y, 0f, H - y - 2f);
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
            askEnd.label.color = S.Red;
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

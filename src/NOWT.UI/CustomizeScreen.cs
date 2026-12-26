using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using M = NOWT.MissionOptionMath;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// Customize Mission: every setting of the game's own screen on one page, in four boxes. It opens over the Missions
    /// screen, and in place of the game's window wherever the game opens that (hosting a multiplayer game). The settings
    /// themselves are <see cref="MissionOptions"/>. A changed value is gold; right-click puts the mission's own back.
    /// </summary>
    internal static class CustomizeScreen
    {
        private static GameObject root, backdrop;
        private static bool failed;
        private static int openedFrame;

        private static MissionOptions options;
        private static Action back, start;      // start: null when the page can only be closed
        private static CustomizeMissionMenu overMenu; // the game's own menu this page stands in for
        private static int side = -1;           // the faction being set, -1 for both

        internal static bool Failed => failed;
        internal static bool IsOpen => options != null;

        /// <summary>Opens over the Missions screen, whatever that is picking a mission for.</summary>
        internal static void Open(MissionOptions mission, Action onBack, Action onStart) => Show(mission, onBack, onStart, null);

        private static void Show(MissionOptions mission, Action onBack, Action onStart, CustomizeMissionMenu menu)
        {
            options = mission;
            back = onBack;
            start = onStart;
            overMenu = menu;
            side = -1;
            openedFrame = Time.frameCount; // the key that opened it isn't for this page
            fresh = true;
        }

        private static void Close()
        {
            options = null;
            if (root != null) root.SetActive(false);
        }

        public static void LateUpdate()
        {
            if (failed || options == null) return;
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Customize Mission page error, using the game's own from now on: {e}");
                Close();
            }
        }

        private static bool fresh;

        private static void Tick()
        {
            // the scene it was opened in is gone
            if (overMenu is null ? !MissionsScreen.CanShow : overMenu == null) { Close(); return; }
            NowtCore.EscOwnedFrame = Time.frameCount;
            if (root == null) Build();
            if (fresh) { fresh = false; Fill(); }
            if (!root.activeSelf) root.SetActive(true);
            if (Time.frameCount != openedFrame && Keys()) return;
            Paint();
        }

        // ---------- build ----------

        private const float X0 = 80, Top = 112, Bot = 952, Gap = 20, Pad = 22;
        private const float HeadH = 56, GroupH = 36, SliderH = 54, SwitchH = 44, NoteH = 24;
        private static float ColW => (MenuKit.Right - X0 - 3 * Gap) / 4f;
        private static float InW => ColW - 2 * Pad;

        private class Row
        {
            public MissionOption option;
            public RectTransform rt, track;
            public Hit hit, onHit, offHit;
            public TextMeshProUGUI label, value, note, onText, offText;
            public Image fill, thumb;
            public Neon on, off;
        }

        private class SideChip { public Image bg; public Neon neon; public TextMeshProUGUI label; public Hit hit; public int side; }
        private class AirRow { public TextMeshProUGUI name, with, against; }

        private static readonly Transform[] columns = new Transform[4];
        private static readonly List<Row> rows = new List<Row>();
        private static readonly List<SideChip> chips = new List<SideChip>();
        private static readonly List<AirRow> air = new List<AirRow>();
        private static TextMeshProUGUI name_, status, sideNote, airNote;
        private static HangarScreen.SBtn backB, resetB, startB;
        private static RectTransform hints;
        private static float hintW;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.CustomizeMission", 125);
            Transform t = root.transform;
            Image dark = Ui.Image(t, "Backdrop", MenuKit.A(S.Black, 0.94f)); // only over the game's own menu, never over the world
            Ui.Fill(dark.rectTransform);
            dark.raycastTarget = true;
            backdrop = dark.gameObject;
            MenuKit.Clicks(t);
            MenuKit.Strips(t, 86, 966);

            var crumb = SS.W(t, "Crumb", 13, S.Dim, X0, 22, 500, 50);
            crumb.text = "CUSTOMIZE MISSION /";
            float nx = X0 + S.Width(crumb) + 16;
            name_ = SS.W(t, "Name", 13, S.Gold, nx, 22, MenuKit.Right - 520 - nx, 50);
            name_.overflowMode = TextOverflowModes.Ellipsis;
            status = SS.W(t, "Status", 12, S.Dim, MenuKit.Right - 500, 22, 500, 50, TextAlignmentOptions.MidlineRight, 0.18f);
            NeonRule.Add(t, X0, 84, MenuKit.Right - X0);

            string[] titles = { "MISSION", "ENVIRONMENT", "FACTION", "RESERVES AND AI" };
            for (int i = 0; i < 4; i++)
            {
                columns[i] = SS.NBox(t, titles[i], X0 + i * (ColW + Gap), Top, ColW, Bot - Top, out _).transform;
                SS.W(columns[i], "Title", 15, S.White, Pad, 8, InW, HeadH - 8).text = titles[i];
            }
            sideNote = SS.W(columns[3], "Side", 11, S.Gold, Pad, 8, InW, HeadH - 8, TextAlignmentOptions.MidlineRight);

            backB = HangarScreen.MakeBtn(t, "Back", X0, 980, 56, "‹ MISSIONS", false, Back, size: 15f, shape: HangarScreen.Shape.Back);
            startB = HangarScreen.MakeBtn(t, "Start", 0, 980, 56, "START MISSION ›", true, Forward, size: 15f, shape: HangarScreen.Shape.Next);
            resetB = HangarScreen.MakeBtn(t, "Reset", 0, 980, 56, "RESET ALL", false, () => options.Reset(), size: 15f);
            hints = MenuKit.TL(t, "Hints", 0, 980, 10, 56);
            string lr = S.Has(S.Face.Wide, "←→") ? "← →" : "LEFT RIGHT";
            foreach (var (key, what) in new[] { (lr, "FINE TUNE"), ("RIGHT CLICK", "RESET ONE"), ("ESC", "BACK") })
                hintW = MissionsScreen.KeyHint(hints, hintW, key, what) + 26;
            hintW -= 26;

            Plugin.Log.LogInfo("Customize Mission page built.");
        }

        /// <summary>The rows and buttons for the mission just opened.</summary>
        private static void Fill()
        {
            foreach (Transform c in columns)
                for (int i = c.childCount - 1; i >= 0; i--)
                    if (c.GetChild(i).name.StartsWith("Row", StringComparison.Ordinal)) UnityEngine.Object.Destroy(c.GetChild(i).gameObject);
            rows.Clear();
            chips.Clear();
            air.Clear();

            backdrop.SetActive(!(overMenu is null) || MissionsScreen.Hosting);
            Ui.SetText(name_, MissionsScreen.Esc((options.Mission.Name ?? "").ToUpperInvariant()));
            HangarScreen.Relabel(backB, start != null ? "‹ MISSIONS" : "‹ BACK");
            HangarScreen.Relabel(startB, start == null ? "DONE ›" : MissionsScreen.StartText);
            float sw = startB.rt.sizeDelta.x, rw = resetB.rt.sizeDelta.x;
            MenuKit.Move(startB.rt, MenuKit.Right - sw, 980, sw, 56);
            MenuKit.Move(resetB.rt, MenuKit.Right - sw - 16 - rw, 980, rw, 56);
            float left = X0 + backB.rt.sizeDelta.x, right = MenuKit.Right - sw - 16 - rw;
            MenuKit.Move(hints, (left + right - hintW) / 2f, 980, hintW, 56);

            float y = Group(0, HeadH, "PLAYERS", options.Rank);
            y = Group(0, y, "NUCLEAR ESCALATION", options.Nuclear);
            Group(0, y, "WRECKS", options.Wrecks);

            y = Group(1, HeadH, "TIME", options.Time);
            y = Group(1, y, "CLOUDS", options.Clouds);
            y = Group(1, y, "WIND", options.Wind);
            Group(1, y, "MOON", options.Moon);

            y = SideChips(HeadH + 4);
            y = Group(2, y, "PLAYERS", options.Access);
            y = Group(2, y, "FUNDS", options.Funds);
            Group(2, y, "WARHEADS", options.Warheads);

            y = Group(3, HeadH, "RESERVES", options.Reserves);
            y = Group(3, y, "SKILL", options.Skill);
            y = Group(3, y, "AI AIRCRAFT", options.Ai);
            InTheAir(y + 6);
        }

        private static float Group(int column, float y, string title, List<MissionOption> group)
        {
            var g = MenuKit.TL(columns[column], "RowGroup", Pad, y, InW, GroupH);
            var l = SS.W(g, "Title", 10, S.Dim, 0, 8, InW, GroupH - 10, TextAlignmentOptions.MidlineLeft, 0.18f);
            l.text = title;
            float lw = S.Width(l) + 14;
            MenuKit.Box(g, "Line", lw, 21, InW - lw, 1, SS.RowLine);
            y += GroupH;
            foreach (MissionOption o in group)
            {
                rows.Add(o.Toggle ? Switch(column, y, o) : Slider(column, y, o));
                y += o.Toggle ? SwitchH : o.Note != null ? SliderH + NoteH : SliderH;
            }
            return y;
        }

        private static Row Slider(int column, float y, MissionOption o)
        {
            var r = new Row { option = o, rt = MenuKit.TL(columns[column], "RowSlider", Pad, y, InW, SliderH) };
            Image hit = MenuKit.Box(r.rt, "Hit", 0, 0, InW, SliderH, Color.clear); // the whole row drags; only its x counts
            r.track = hit.rectTransform;
            r.label = SS.L(r.rt, "Label", 19, S.Body, 0, 0, InW - 130, 32);
            r.value = SS.L(r.rt, "Value", 19, S.White, InW - 190, 0, 190, 32, TextAlignmentOptions.MidlineRight);
            r.label.text = o.Label;
            MenuKit.Box(r.rt, "Track", 0, 38, InW, 3, S.Edge);
            r.fill = MenuKit.Box(r.rt, "Fill", 0, 37, 0, 5, S.Gold);
            r.thumb = MenuKit.Box(r.rt, "Thumb", 0, 32, 14, 14, S.Gold);
            if (o.Note != null)
            {
                r.note = SS.L(r.rt, "Note", 16, S.Dim, 0, SliderH - 6, InW, NoteH);
                r.note.enableAutoSizing = true;
                r.note.fontSizeMin = 12f;
                r.note.fontSizeMax = 16f;
            }
            r.hit = MenuKit.Hit(hit, null);
            r.hit.drag = e => Drag(r, e);
            r.hit.rightClick = _ => o.Reset();
            return r;
        }

        private static Row Switch(int column, float y, MissionOption o)
        {
            var r = new Row { option = o, rt = MenuKit.TL(columns[column], "RowSwitch", Pad, y, InW, SwitchH) };
            Image hit = MenuKit.Box(r.rt, "Hit", 0, 0, InW, SwitchH, Color.clear);
            r.hit = MenuKit.Hit(hit, () => Set(o, Shown(o).All(i => o.Get(i) > 0.5f) ? 0f : 1f));
            r.hit.rightClick = _ => o.Reset();
            r.label = SS.L(r.rt, "Label", 19, S.Body, 0, 4, InW - 136, 36);
            r.label.text = o.Label;
            Image off = SS.NBtn(r.rt, "Off", InW - 126, 7, 60, 30, out r.off), on = SS.NBtn(r.rt, "On", InW - 60, 7, 60, 30, out r.on, true);
            (r.offText = SS.W(off.transform, "T", 10, S.Dim, 0, 0, 60, 30, TextAlignmentOptions.Center)).text = "OFF";
            (r.onText = SS.W(on.transform, "T", 10, S.Dim, 0, 0, 60, 30, TextAlignmentOptions.Center)).text = "ON";
            r.offHit = MenuKit.Hit(off, () => Set(o, 0f));
            r.onHit = MenuKit.Hit(on, () => Set(o, 1f));
            return r;
        }

        /// <summary>Which side the faction settings are for: both, or one of the mission's.</summary>
        private static float SideChips(float y)
        {
            int n = options.Sides.Count + 1;
            float w = (InW - (n - 1) * 8f) / n;
            for (int i = 0; i < n; i++)
            {
                var c = new SideChip { side = i - 1 };
                c.bg = SS.NBtn(columns[2], "RowSide", Pad + i * (w + 8f), y, w, 36, out c.neon);
                c.label = SS.L(c.bg.transform, "T", 18, S.Body, 4, 0, w - 8, 36, TextAlignmentOptions.Center);
                c.label.overflowMode = TextOverflowModes.Ellipsis;
                c.label.text = i == 0 ? (options.Sides.Count == 2 ? "Both" : "All") : MissionsScreen.Esc(options.Sides[i - 1].factionName);
                SideChip chip = c;
                c.hit = MenuKit.Hit(c.bg, () => side = chip.side);
                chips.Add(c);
            }
            return y + 40;
        }

        /// <summary>What the AI aircraft settings come to for one player: with them and against them, per side.</summary>
        private static void InTheAir(float y)
        {
            float h = Bot - Top - y - Pad;
            Transform b = SS.NBox(columns[3], "RowAir", Pad, y, InW, h, out _, fill: new Color32(0x10, 0x12, 0x14, 255)).transform;
            const float p = 14f, col = 96f;
            float w = InW - 2 * p;
            SS.W(b, "T", 10, S.White, p, 6, w - 2 * col, 26, TextAlignmentOptions.MidlineLeft, 0.1f).text = "IN THE AIR";
            SS.W(b, "With", 9, S.Dim, p + w - 2 * col, 6, col, 26, TextAlignmentOptions.MidlineRight, 0.06f).text = "WITH YOU";
            SS.W(b, "Against", 9, S.Dim, p + w - col, 6, col, 26, TextAlignmentOptions.MidlineRight, 0.06f).text = "AGAINST";
            float ry = 34;
            foreach (MissionFaction f in options.Sides)
            {
                var r = new AirRow();
                r.name = SS.L(b, "Name", 19, S.Body, p, ry, w - 2 * col, 28);
                r.name.text = MissionsScreen.Esc(f.factionName);
                r.with = SS.L(b, "With", 21, S.White, p + w - 2 * col, ry, col, 28, TextAlignmentOptions.MidlineRight);
                r.against = SS.L(b, "Against", 21, S.White, p + w - col, ry, col, 28, TextAlignmentOptions.MidlineRight);
                air.Add(r);
                ry += 28;
            }
            airNote = SS.P(b, "Note", 16, S.Dim, p, ry + 4, w, h - ry - 8);
        }

        // ---------- setting values ----------

        /// <summary>The sides a setting is shown for: the picked one, or all of them.</summary>
        private static IEnumerable<int> Shown(MissionOption o) =>
            !o.PerSide ? Enumerable.Range(0, 1) : side >= 0 ? Enumerable.Range(side, 1) : Enumerable.Range(0, options.Sides.Count);

        private static void Set(MissionOption o, float v) { foreach (int i in Shown(o)) o.Set(i, v); }

        private static void Drag(Row r, PointerEventData e)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(r.track, e.position, e.pressEventCamera, out Vector2 p)) return;
            Rect rect = r.track.rect;
            MissionOption o = r.option;
            Set(o, M.ValueAt((p.x - rect.xMin) / rect.width, o.Min, o.Max, o.Step, o.Square));
        }

        private static Row Hovered => rows.FirstOrDefault(r => r.hit.hover || (r.option.Toggle && (r.onHit.hover || r.offHit.hover)));

        /// <summary>True when the page closed.</summary>
        private static bool Keys()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) { Back(); return true; }
            int d = Input.GetKeyDown(KeyCode.RightArrow) ? 1 : Input.GetKeyDown(KeyCode.LeftArrow) ? -1 : 0;
            if (d != 0 && Hovered is Row r)
            {
                MissionOption o = r.option;
                if (o.Toggle) Set(o, d > 0 ? 1f : 0f);
                else foreach (int i in Shown(o)) o.Set(i, M.Nudge(o.Get(i), d, o.Min, o.Max, o.Step, o.Square)); // sides that differ stay apart
            }
            return false;
        }

        // ---------- leaving: what was changed stays ----------

        private static void Back()
        {
            Action done = back;
            Close();
            done?.Invoke();
        }

        private static void Forward()
        {
            Action go = start ?? back;
            Close();
            go?.Invoke();
        }

        // ---------- paint (every frame) ----------

        private static void Paint()
        {
            Row hovered = Hovered;
            foreach (Row r in rows)
            {
                MissionOption o = r.option;
                bool changed = o.Changed;
                r.label.color = r == hovered ? S.White : S.Body;
                List<int> sides = Shown(o).ToList();
                if (sides.Count == 0) continue;
                if (o.Toggle)
                {
                    bool on = sides.All(i => o.Get(i) > 0.5f), off = sides.All(i => o.Get(i) <= 0.5f); // neither when the sides differ
                    r.on.enabled = on;
                    r.off.enabled = off;
                    r.on.SetGold(true);
                    r.onText.color = on ? S.Gold : r.onHit.hover ? S.White : S.Dim;
                    r.offText.color = off ? (changed ? S.Gold : S.White) : r.offHit.hover ? S.White : S.Dim;
                    continue;
                }
                float at = M.Position(o.Get(sides[0]), o.Min, o.Max, o.Square);
                r.fill.rectTransform.sizeDelta = new Vector2(InW * at, 5);
                r.thumb.rectTransform.anchoredPosition = new Vector2((InW - 14f) * at, -32f);
                r.thumb.color = r == hovered ? Neon.GoldCore : S.Gold;
                Ui.SetText(r.value, M.Sides(sides.Select(i => o.Text(o.Get(i))).ToArray()));
                r.value.color = changed ? S.Gold : S.White;
                if (r.note != null) Ui.SetText(r.note, o.Note(o.Get(sides[0])));
            }

            foreach (SideChip c in chips)
            {
                bool on = c.side == side;
                c.neon.SetGold(on);
                c.neon.SetFill(c.hit.hover ? MenuKit.A(on ? S.Gold : S.White, on ? 0.14f : 0.07f) : Color.clear);
                c.label.color = on ? S.Gold : c.hit.hover ? S.White : S.Body;
            }
            Ui.SetText(sideNote, side < 0 ? (options.Sides.Count == 2 ? "BOTH SIDES" : "ALL SIDES") : MissionsScreen.Esc(options.Sides[side].factionName.ToUpperInvariant()));

            for (int i = 0; i < air.Count; i++)
            {
                MissionFaction f = options.Sides[i];
                int limit = options.AiLimit(i);
                Ui.SetText(air[i].with, M.InTheAir(limit, f.addAIPerEnemyPlayer, f.reduceAIPerFriendlyPlayer, 0, 1).ToString());
                Ui.SetText(air[i].against, M.InTheAir(limit, f.addAIPerEnemyPlayer, f.reduceAIPerFriendlyPlayer, 1, 0).ToString());
            }
            Ui.SetText(airNote, AirNote());

            int n = options.ChangedCount;
            Ui.SetText(status, n == 0 ? "NOTHING CHANGED" : $"{n} SETTING{(n == 1 ? "" : "S")} CHANGED");
            HangarScreen.Paint(backB, true);
            HangarScreen.Paint(resetB, n > 0);
            HangarScreen.Paint(startB, true);
        }

        private static string AirNote()
        {
            int[] shown = side >= 0 ? new[] { side } : Enumerable.Range(0, options.Sides.Count).ToArray();
            string own = M.Sides(shown.Select(i => options.OwnLimit(i).ToString()).ToArray());
            string slow = M.Sides(shown.Select(i => Bridge.AiAircraftWhileSlow(options.AiLimit(i)).ToString()).ToArray());
            string now = M.Sides(shown.Select(i => options.AiLimit(i).ToString()).ToArray());
            string text = $"One player, as long as each side's aircraft last. The mission's own limit is {own}.";
            return slow == now ? text : text + $" While the frame rate is low, new ones wait at {slow}.";
        }

        // ---------- in place of the game's window ----------

        private static readonly AccessTools.FieldRef<CustomizeMissionMenu, Mission> MenuMission =
            AccessTools.FieldRefAccess<CustomizeMissionMenu, Mission>("mission");
        private static readonly System.Reflection.MethodInfo CloseMenu = AccessTools.Method(typeof(CustomizeMissionMenu), "CloseCustomizeMenu");
        private static bool pageWrites;

        [HarmonyPatch(typeof(CustomizeMissionMenu), "OpenCustomizeMenu")]
        private static class OpenPatch
        {
            private static bool Prefix(CustomizeMissionMenu __instance)
            {
                if (failed) return true;
                try
                {
                    Mission mission = SceneSingleton<MissionPicker>.i != null ? SceneSingleton<MissionPicker>.i.Mission : null;
                    mission = mission ?? MenuMission(__instance); // the picker has the customized copy, the menu the one it was made from
                    if (mission == null) return true;
                    var opened = new MissionOptions(mission);
                    Show(opened, () => Finish(__instance, opened), null, __instance);
                    return false;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Customize Mission page: {e.Message}. Using the game's own.");
                    options = null;
                    return true;
                }
            }
        }

        /// <summary>The game's own close saves the customized copy and hands it to its mission list.</summary>
        private static void Finish(CustomizeMissionMenu menu, MissionOptions done)
        {
            if (!done.Changed || menu == null) return;
            done.WriteAiLimits();
            pageWrites = true;
            try { CloseMenu.Invoke(menu, null); }
            finally { pageWrites = false; }
        }

        /// <summary>The game's window shows the mission's own limits, not the number in the air: Battle Size works on those as usual.</summary>
        [HarmonyPatch(typeof(CustomizeMissionMenu), "CloseCustomizeMenu")]
        private static class ClosePatch
        {
            private static void Prefix() => Bridge.AiLimitsPicked = pageWrites;
        }

        /// <summary>Saves the customized copy as the game's own screen does, and gives it back loaded; null if that failed.</summary>
        internal static Mission SaveCopy(MissionOptions done)
        {
            done.WriteAiLimits();
            if (!MissionSaveLoad.SaveMissionTemp(done.Mission, "CurrentMission", runBeforeSave: false, out Mission copy, out string errors) || copy == null)
            {
                Plugin.Log.LogError($"Customize Mission page: the customized copy could not be saved: {errors}");
                return null;
            }
            Bridge.AiLimitsPicked = true;
            return copy;
        }
    }
}

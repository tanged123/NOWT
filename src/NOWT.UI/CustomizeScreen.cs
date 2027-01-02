using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using M = NOWT.MissionOptionMath;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// Customize Mission: every setting of the game's own screen, in four parts of one panel (<see cref="RailPanel"/>). It opens over the Missions
    /// screen, and in place of the game's window wherever the game opens that (hosting a multiplayer game). The settings
    /// themselves are <see cref="MissionOptions"/>. A changed setting is white and says so; right-click puts the mission's own back.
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
            if (MenuKit.Outdated(ref root)) { Build(); fresh = true; }
            if (fresh) { fresh = false; Fill(); }
            if (!root.activeSelf) root.SetActive(true);
            if (Time.frameCount != openedFrame && Keys()) return;
            Paint();
        }

        // ---------- build ----------

        private const float PanelW = 1120f, GroupH = 52f, SliderH = 88f, SwitchH = 72f, NoteH = 40f, TrackY = 64f, ThumbW = 20f, SegW = 84f, AirW = 180f;
        private static readonly string[] Names = { "Mission", "Environment", "Faction", "Reserves and AI" };

        private class Row
        {
            public MissionOption option;
            public RectTransform rt, track;
            public Hit hit, onHit, offHit;
            public TextMeshProUGUI label, value, note, onText, offText;
            public Image fill, thumb;
            public Plate on, off;
        }

        private class AirRow { public TextMeshProUGUI with, against; }

        private static readonly List<Row> rows = new List<Row>();      // of the part shown
        private static readonly List<ListWord> chips = new List<ListWord>(); // both sides, then each
        private static readonly List<AirRow> air = new List<AirRow>();
        private static (string title, List<MissionOption> options)[][] parts;
        private static int part;
        private static RailPanel panel;
        private static TextMeshProUGUI name_, status, airNote;
        private static H.SBtn resetB, startB;
        private static KeyStrip keys;
        private static float W => panel.width;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.CustomizeMission", 125, Scale);
            Transform t = root.transform;
            Image dark = Ui.Image(t, "Backdrop", MenuKit.A(S.Black, 0.94f)); // only over the game's own menu, never over the world
            Ui.Fill(dark.rectTransform);
            dark.raycastTarget = true;
            backdrop = dark.gameObject;
            MenuKit.Clicks(t);
            status = Head(t, "Customize mission /", "", out name_);
            H.ShrinkToFit(name_, 24f);

            panel = new RailPanel(t, PanelW, "Settings", Names, i => { if (part != i) { part = i; FillPart(); } });
            string lr = S.Has(Fc.TextMedium, "←→") ? "← →" : "Left Right";
            keys = new KeyStrip(t, "Back", Back, (lr, "Fine tune"), ("Right click", "Reset one"), ("Esc", "Back"));
            startB = GoButton(t, "Start", "START MISSION", true, Forward);
            resetB = GoButton(t, "Reset", "Reset all", false, () => options.Reset());
            Plugin.Log.LogInfo("Customize Mission page built.");
        }

        /// <summary>The page for the mission just opened.</summary>
        private static void Fill()
        {
            backdrop.SetActive(!(overMenu is null) || MissionsScreen.Hosting);
            Ui.SetText(name_, MissionsScreen.Esc((options.Mission.Name ?? "")));
            H.Relabel(startB, start == null ? "DONE" : MissionsScreen.StartText);
            PlaceGo(startB, resetB);
            parts = new[]
            {
                new[] { ("Players", options.Rank), ("Nuclear escalation", options.Nuclear), ("Wrecks", options.Wrecks) },
                new[] { ("Time", options.Time), ("Clouds", options.Clouds), ("Wind", options.Wind), ("Moon", options.Moon) },
                new[] { ("Players", options.Access), ("Funds", options.Funds), ("Warheads", options.Warheads) },
                new[] { ("Reserves", options.Reserves), ("Skill", options.Skill), ("AI aircraft", options.Ai) },
            };
            part = 0;
            FillPart();
        }

        /// <summary>The rows of the part picked.</summary>
        private static void FillPart()
        {
            for (int i = panel.content.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(panel.content.GetChild(i).gameObject);
            rows.Clear();
            chips.Clear();
            air.Clear();
            airNote = null;
            panel.title.text = Names[part];

            float y = parts[part].Any(g => g.options.Any(o => o.PerSide)) ? SideChips() : 0f;
            foreach ((string title, List<MissionOption> group) in parts[part])
            {
                Caps(panel.content, title, 0, y, W);
                y += GroupH;
                foreach (MissionOption o in group)
                {
                    rows.Add(o.Toggle ? Switch(y, o) : Slider(y, o));
                    y += o.Toggle ? SwitchH : o.Note != null ? SliderH + NoteH : SliderH;
                }
                y += Gap;
            }
            if (part == parts.Length - 1) y = InTheAir(y) + Gap;
            panel.Fit(y - Gap);
        }

        private static Row Slider(float y, MissionOption o)
        {
            var r = new Row { option = o, rt = MenuKit.TL(panel.content, "Slider", 0, y, W, SliderH) };
            Image hit = MenuKit.Box(r.rt, "Hit", 0, 0, W, SliderH, Color.clear); // the whole row drags; only its x counts
            r.track = hit.rectTransform;
            r.label = S.Label(r.rt, "Label", Fc.Text, Reading, S.Body, 0, 0, W * 0.78f, FactH);
            r.label.text = o.Label;
            r.value = H.Cut(r.rt, "Value", Fc.Text, Reading, S.White, W * 0.6f, 0, W * 0.4f, FactH, TextAlignmentOptions.MidlineRight);
            H.ShrinkToFit(r.value, 20f);
            MenuKit.Box(r.rt, "Track", 0, TrackY - 2f, W, 4f, S.Edge);
            if (o.BothWays) MenuKit.Box(r.rt, "Zero", GripAt(Zero(o)) - 2f, TrackY - 9f, 4f, 18f, S.Edge);
            r.fill = MenuKit.Box(r.rt, "Fill", 0, TrackY - 3f, 0, 6f, S.White);
            r.thumb = MenuKit.Box(r.rt, "Thumb", 0, TrackY - ThumbW / 2f, ThumbW, ThumbW, S.White);
            if (o.Note != null)
            {
                r.note = H.Cut(r.rt, "Note", Fc.Text, Compact.Caption, S.Dim, 0, SliderH - 4f, W, NoteH);
                H.ShrinkToFit(r.note, 22f);
            }
            r.hit = MenuKit.Hit(hit, null);
            r.hit.drag = e => Drag(r, e);
            r.hit.rightClick = _ => o.Reset();
            return r;
        }

        private static float Zero(MissionOption o) => o.BothWays ? SliderLine.Zero(o.Min, o.Max) : 0f;

        /// <summary>The middle of a slider's grip at a place from 0 to 1: the grip never leaves the line.</summary>
        private static float GripAt(float at) => (W - ThumbW) * at + ThumbW / 2f;

        private static Row Switch(float y, MissionOption o)
        {
            var r = new Row { option = o, rt = MenuKit.TL(panel.content, "Switch", 0, y, W, SwitchH) };
            Image hit = MenuKit.Box(r.rt, "Hit", 0, 0, W, SwitchH, Color.clear);
            r.hit = MenuKit.Hit(hit, () => Set(o, Shown(o).All(i => o.Get(i) > 0.5f) ? 0f : 1f));
            r.hit.rightClick = _ => o.Reset();
            r.label = S.Label(r.rt, "Label", Fc.Text, Reading, S.Body, 0, 0, W - 2f * SegW - Gap, SwitchH);
            r.label.text = o.Label;
            Hit Segment(string text, float x, float v, out Plate plate, out TextMeshProUGUI label)
            {
                plate = SS.NBtn(r.rt, text, x, (SwitchH - FactH) / 2f, SegW, FactH);
                label = S.Label(plate.transform, "T", Fc.TextMedium, Compact.Caption, S.Dim, 0, 0, SegW, FactH, 0f, TextAlignmentOptions.Center);
                label.text = text;
                Hit h = MenuKit.Hit(plate, () => Set(o, v));
                h.rightClick = _ => o.Reset();
                return h;
            }
            r.offHit = Segment("Off", W - 2f * SegW, 0f, out r.off, out r.offText);
            r.onHit = Segment("On", W - SegW, 1f, out r.on, out r.onText);
            return r;
        }

        /// <summary>Which side the part's settings are for: both, or one of the mission's. Long names take a second line. Returns their bottom.</summary>
        private static float SideChips()
        {
            int n = options.Sides.Count + 1;
            float x = -ListWord.Side, y = 0f;
            for (int i = 0; i < n; i++)
            {
                int picked = i - 1;
                var c = new ListWord(panel.content, "Side", () => side = picked);
                float w = c.Say(i == 0 ? (options.Sides.Count == 2 ? "Both sides" : "All sides") : MissionsScreen.Esc(options.Sides[i - 1].factionName));
                if (i > 0 && x + w > W + ListWord.Side) { x = -ListWord.Side; y += ChipH; }
                c.Place(x, y, w);
                x += w + TileGap;
                chips.Add(c);
            }
            return y + ChipH + Gap;
        }

        /// <summary>What the AI aircraft settings come to for one player: with them and against them, per side. Returns its bottom.</summary>
        private static float InTheAir(float y)
        {
            TextMeshProUGUI Number(string text, float x, float top, float size, Color c)
            {
                TextMeshProUGUI l = S.Label(panel.content, "Number", Fc.Text, size, c, x, top, AirW, FactH, 0f, TextAlignmentOptions.MidlineRight);
                l.text = text;
                return l;
            }
            float with = W - 2f * AirW, against = W - AirW;
            Caps(panel.content, "In the air", 0, y, with);
            Number("With you", with, y, Compact.Caption, S.Dim);
            Number("Against you", against, y, Compact.Caption, S.Dim);
            y += GroupH;
            foreach (MissionFaction f in options.Sides)
            {
                TextMeshProUGUI name = H.Cut(panel.content, "Name", Fc.Text, Reading, S.Body, 0, y, with, FactH);
                H.ShrinkToFit(name, 20f);
                name.text = MissionsScreen.Esc(f.factionName);
                air.Add(new AirRow { with = Number("", with, y, Reading, S.White), against = Number("", against, y, Reading, S.White) });
                y += FactH;
            }
            airNote = S.Label(panel.content, "Note", Fc.Text, Compact.Caption, S.Dim, 0, y + TileGap, W, AirNoteH, 0f, TextAlignmentOptions.TopLeft);
            airNote.enableWordWrapping = true;
            return y + TileGap + AirNoteH;
        }

        private const float AirNoteH = 120f; // three lines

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
                r.label.color = r == hovered || changed ? S.White : S.Body;
                Ui.SetText(r.label, changed ? $"{o.Label} {S.DimTag}changed</color>" : o.Label);
                List<int> sides = Shown(o).ToList();
                if (sides.Count == 0) continue;
                if (o.Toggle)
                {
                    bool on = sides.All(i => o.Get(i) > 0.5f), off = sides.All(i => o.Get(i) <= 0.5f); // neither when the sides differ
                    SS.PaintPlate(r.on, on, r.onHit.hover);
                    SS.PaintPlate(r.off, off, r.offHit.hover);
                    r.onText.color = on ? S.White : r.onHit.hover ? S.White : S.Dim;
                    r.offText.color = off ? S.White : r.offHit.hover ? S.White : S.Dim;
                    continue;
                }
                float at = M.Position(o.Get(sides[0]), o.Min, o.Max, o.Square);
                (float from, float to) = SliderLine.Lit(at, Zero(o));
                float left = from > 0f ? GripAt(from) : 0f;
                MenuKit.Move(r.fill.rectTransform, left, TrackY - 3f, GripAt(to) - left, 6f);
                r.thumb.rectTransform.anchoredPosition = new Vector2(GripAt(at) - ThumbW / 2f, -(TrackY - ThumbW / 2f));
                r.thumb.color = r == hovered ? S.White : S.Body;
                Ui.SetText(r.value, M.Sides(sides.Select(i => o.Text(o.Get(i))).ToArray()));
                r.value.color = changed ? S.White : S.Body;
                if (r.note != null) Ui.SetText(r.note, o.Note(o.Get(sides[0])));
            }

            for (int i = 0; i < chips.Count; i++) chips[i].Paint(i - 1 == side);

            for (int i = 0; i < air.Count; i++)
            {
                MissionFaction f = options.Sides[i];
                int limit = options.AiLimit(i);
                Ui.SetText(air[i].with, M.InTheAir(limit, f.addAIPerEnemyPlayer, f.reduceAIPerFriendlyPlayer, 0, 1).ToString());
                Ui.SetText(air[i].against, M.InTheAir(limit, f.addAIPerEnemyPlayer, f.reduceAIPerFriendlyPlayer, 1, 0).ToString());
            }
            if (airNote != null) Ui.SetText(airNote, AirNote());

            int n = options.ChangedCount;
            Ui.SetText(status, n == 0 ? "Nothing changed" : $"{n} setting{(n == 1 ? "" : "s")} changed");
            for (int i = 0; i < parts.Length; i++)
            {
                int changed = parts[i].Sum(g => g.options.Count(o => o.Changed));
                panel.rows[i].name.text = changed > 0 ? $"{Names[i]} ({changed})" : Names[i];
            }
            panel.Paint(part);
            H.Paint(resetB, n > 0);
            H.Paint(startB, true);
            keys.Paint();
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

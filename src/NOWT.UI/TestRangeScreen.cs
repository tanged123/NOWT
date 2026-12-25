using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// The test range's menu, over the pause menu of the Modpack Test Range mission: who to dogfight, which ace squadron
    /// to call, and how the targets behave. Starting a fight closes it and resumes the game. <see cref="TestRange"/> does the work.
    /// </summary>
    internal static class TestRangeScreen
    {
        private static readonly (string text, float skill)[] Skills = { ("ROOKIE", 0.4f), ("REGULAR", 1f), ("VETERAN", 2f) };

        private const float X0 = 80, Top = 112, Bot = 952, Gap = 24, Pad = 30, HeadH = 74, RowH = 48, FootH = 150;
        private static float ColW => (MenuKit.Right - X0 - 2 * Gap) / 3f;

        /// <summary>A scrolling list with one row picked.</summary>
        private class Picker
        {
            public RectTransform content;
            public float w;
            public int picked;
            public readonly List<(Image bg, TextMeshProUGUI label, Hit hit)> rows = new List<(Image, TextMeshProUGUI, Hit)>();
        }

        private static GameObject root;
        private static bool open, failed;
        private static int count = 1, skill = 1;
        private static Picker fighters, squadrons;
        private static List<AircraftDefinition> fighterList;
        private static List<object> squadronList; // the first is null: a random squadron
        private static HangarScreen.SBtn countB, skillB, fightB, acesB, respawnB, liveB, resetB, endB, backB;
        private static TextMeshProUGUI notice, acesNote;
        private static float noticeUntil;

        public static bool IsOpen => open && !failed && TestRange.Active && LeaderboardMenu.IsOpen();

        public static void Open() => open = true;

        private static void Close() => open = false;

        public static void LateUpdate()
        {
            if (failed) return;
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Test range menu error: {e}");
                if (root != null) root.SetActive(false);
            }
        }

        private static void Tick()
        {
            if (!IsOpen)
            {
                open = false; // Esc resumed the game: the pause menu comes first next time
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }
            if (root == null) Build();
            if (!root.activeSelf) root.SetActive(true);
            Paint();
        }

        // ---------- build (1920x1080 canvas, as wide as the screen) ----------

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.TestRangeScreen", 121);
            Transform t = root.transform;
            MenuKit.Clicks(t);
            MenuKit.Strips(t, 86, 966);
            var crumb = SS.W(t, "Crumb", 13, S.Dim, X0, 22, 400, 50);
            crumb.text = "PAUSED /";
            SS.W(t, "Title", 13, S.Gold, X0 + S.Width(crumb) + 16, 22, 600, 50).text = "TEST RANGE";
            NeonRule.Add(t, X0, 84, MenuKit.Right - X0);

            fighterList = TestRange.Opponents();
            Transform a = Column(t, 0, "DOGFIGHT");
            fighters = MakePicker(a, fighterList.Select(d => d.unitName));
            float half = (ColW - 2 * Pad - 16) / 2f, y1 = Bot - Top - FootH + 14, y2 = y1 + 64;
            countB = HangarScreen.MakeBtn(a, "Count", Pad, y1, 48, "", false, () => count = count % 4 + 1, w: half, size: 11f);
            skillB = HangarScreen.MakeBtn(a, "Skill", Pad + half + 16, y1, 48, "", false, () => skill = (skill + 1) % Skills.Length, w: half, size: 11f);
            fightB = HangarScreen.MakeBtn(a, "Fight", Pad, y2, 48, "START DOGFIGHT", true,
                () => Launch(TestRange.Dogfight(fighterList[fighters.picked], count, Skills[skill].skill)), w: ColW - 2 * Pad, size: 13f);

            Transform b = Column(t, 1, "ACES");
            squadronList = new List<object>();
            if (AcesBridge.CanCall)
            {
                squadronList.Add(null);
                squadronList.AddRange(AcesBridge.Squadrons.Where(d => AcesBridge.Airframe(d) != null));
            }
            squadrons = MakePicker(b, squadronList.Select(d => d == null ? "Random squadron" : $"{AcesBridge.Get<string>(d, "Squadron")}  ·  {AcesBridge.Airframe(d)}"));
            acesNote = SS.P(b, "Note", 18, S.Dim, Pad, y1, ColW - 2 * Pad, 48);
            acesNote.text = AcesBridge.CanCall ? "Aces only come when you call them here." : "NO Aces High isn't installed, or this version can't be asked for a squadron.";
            acesB = HangarScreen.MakeBtn(b, "Aces", Pad, y2, 48, "CALL ACES", true,
                () => Launch(TestRange.CallAces(squadronList[squadrons.picked])), w: ColW - 2 * Pad, size: 13f);

            Transform c = Column(t, 2, "TARGETS");
            float w = ColW - 2 * Pad;
            respawnB = Option(c, 0, w, $"Destroyed targets come back after {RangePlan.RespawnSeconds:0} seconds.", () => TestRange.Respawning = !TestRange.Respawning);
            liveB = Option(c, 1, w, "On: ships and defences everywhere shoot back. Off: only the live-fire site does.", () => TestRange.SetLiveDefences(!TestRange.LiveDefences));
            resetB = Option(c, 2, w, "Puts back every enemy target near you, damaged or destroyed.", () => { TestRange.ResetTargets(); Say("TARGETS RESET"); });
            endB = Option(c, 3, w, "Takes every opponent and ace out of the sky.", () => { TestRange.EndFights(); Say("FIGHTS ENDED"); });
            resetB.label.text = "RESET TARGETS";
            endB.label.text = "END FIGHTS";

            backB = HangarScreen.MakeBtn(t, "Back", X0, 980, 56, "‹ BACK", false, Close, size: 15f, shape: HangarScreen.Shape.Back);
            notice = SS.W(t, "Notice", 12, S.Gold, MenuKit.Right - 1000, 980, 1000, 56, TextAlignmentOptions.MidlineRight);
            Plugin.Log.LogInfo($"Test range menu built: {fighterList.Count} opponents, {Mathf.Max(0, squadronList.Count - 1)} squadrons.");
        }

        private static Transform Column(Transform t, int i, string title)
        {
            Transform box = SS.NBox(t, title, X0 + i * (ColW + Gap), Top, ColW, Bot - Top, out _, SS.Cut).transform;
            SS.W(box, "Title", 17, S.White, Pad, 16, ColW - 2 * Pad, 44).text = title;
            return box;
        }

        private static HangarScreen.SBtn Option(Transform box, int i, float w, string what, Action click)
        {
            float y = HeadH + 10 + i * 140;
            var b = HangarScreen.MakeBtn(box, "Option" + i, Pad, y, 52, "", false, click, w: w, size: 12f);
            SS.P(box, "What" + i, 18, S.Dim, Pad, y + 62, w, 60).text = what;
            return b;
        }

        private static Picker MakePicker(Transform box, IEnumerable<string> names)
        {
            var p = new Picker { w = ColW - 2 * Pad };
            float h = Bot - Top - HeadH - FootH;
            Image vp = MenuKit.Box(box, "Viewport", Pad, HeadH, p.w, h, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            p.content = MenuKit.TL(vp.transform, "Content", 0, 0, p.w, 0);
            foreach (string name in names)
            {
                int i = p.rows.Count;
                Image bg = MenuKit.Box(p.content, "Row", 0, i * RowH, p.w, RowH, Color.clear);
                var label = S.Label(bg.transform, "Name", S.Face.TextMedium, 24, S.White, 16, 0, p.w - 32, RowH);
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.text = name;
                MenuKit.Box(bg.transform, "Line", 0, RowH - 1, p.w, 1, S.Line);
                p.rows.Add((bg, label, MenuKit.Hit(bg, () => p.picked = i)));
            }
            p.content.sizeDelta = new Vector2(p.w, p.rows.Count * RowH);
            var sr = vp.gameObject.AddComponent<ScrollRect>();
            sr.content = p.content;
            sr.viewport = vp.rectTransform;
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 60f;
            return p;
        }

        // ---------- every frame ----------

        private static void Paint()
        {
            bool flying = TestRange.Flying;
            PaintRows(fighters);
            PaintRows(squadrons);
            Ui.SetText(countB.label, count == 1 ? "1 OPPONENT" : count + " OPPONENTS");
            Ui.SetText(skillB.label, Skills[skill].text);
            Ui.SetText(respawnB.label, TestRange.Respawning ? "RESPAWN: ON" : "RESPAWN: OFF");
            Ui.SetText(liveB.label, TestRange.LiveDefences ? "TARGETS SHOOT BACK: ON" : "TARGETS SHOOT BACK: OFF");
            HangarScreen.Paint(countB, true);
            HangarScreen.Paint(skillB, true);
            HangarScreen.Paint(fightB, flying && fighterList.Count > 0);
            HangarScreen.Paint(acesB, flying && squadronList.Count > 0);
            HangarScreen.Paint(respawnB, true);
            HangarScreen.Paint(liveB, true);
            HangarScreen.Paint(resetB, true);
            HangarScreen.Paint(endB, TestRange.Fighting);
            HangarScreen.Paint(backB, true);
            Ui.SetText(notice, Time.unscaledTime < noticeUntil ? noticeText : flying ? "" : "TAKE OFF TO START A FIGHT");
        }

        private static void PaintRows(Picker p)
        {
            for (int i = 0; i < p.rows.Count; i++)
            {
                var (bg, label, hit) = p.rows[i];
                bg.color = i == p.picked ? MenuKit.A(S.Gold, 0.14f) : hit.hover ? MenuKit.A(S.White, 0.06f) : Color.clear;
                label.color = i == p.picked ? S.Gold : S.White;
            }
        }

        private static string noticeText = "";

        private static void Say(string text)
        {
            noticeText = text;
            noticeUntil = Time.unscaledTime + 5f;
        }

        /// <summary>Back into the air once a fight has started; otherwise says why it didn't.</summary>
        private static void Launch(string problem)
        {
            if (problem != null) { Say(problem.ToUpperInvariant()); return; }
            Close();
            LeaderboardMenu menu = SceneSingleton<LeaderboardMenu>.i;
            if (menu != null) menu.Close();
        }
    }
}

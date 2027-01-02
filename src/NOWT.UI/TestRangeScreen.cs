using System;
using System.Collections.Generic;
using System.Linq;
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
    /// The test range's menu, over the pause menu of the Modpack Test Range mission: who to dogfight, which ace squadron
    /// to call, and how the targets behave, in one panel (<see cref="RailPanel"/>). Starting a fight closes it and resumes the game. <see cref="TestRange"/> does the work.
    /// </summary>
    internal static class TestRangeScreen
    {
        private static readonly (string text, float skill)[] Skills = { ("Rookie", 0.4f), ("Regular", 1f), ("Veteran", 2f) };

        private const float PanelW = 1120f;
        private enum Part { Dogfight, Aces, Targets }
        private static readonly string[] Names = { "Dogfight", "Aces", "Targets" };

        /// <summary>One line of a list: a choice, or with nothing to start a heading.</summary>
        private class Row
        {
            public string name, tag = "";
            public bool usable = true, sea; // sea: only against you
            public Func<string> start; // returns why it can't, null once it is under way
        }

        /// <summary>A list with one row picked.</summary>
        private class Picker
        {
            public List<Row> list;
            public int picked;
            public readonly List<(Plate bg, TextMeshProUGUI label, Hit hit, Row row)> rows = new List<(Plate, TextMeshProUGUI, Hit, Row)>();
            /// <summary>The picked row: a choice, never a heading.</summary>
            public Row Picked => list.Where(r => r.start != null).ElementAtOrDefault(picked);
        }

        /// <summary>A number with a button at either side; past the last one comes the first.</summary>
        private sealed class Stepper
        {
            private const float ButtonW = ButtonH;
            public readonly H.SBtn less, more;
            private readonly TextMeshProUGUI label;

            public Stepper(Transform t, string name, float w, Action<int> step)
            {
                less = FixedButton(t, name + " less", RailPanel.ColumnX, ButtonW, "-", () => step(-1));
                more = FixedButton(t, name + " more", RailPanel.ColumnX + w - ButtonW, ButtonW, "+", () => step(1));
                label = S.Label(t, name, Fc.TextMedium, Compact.Label, S.White, RailPanel.ColumnX + ButtonW, 0, w - 2f * ButtonW, ButtonH, 0f, TextAlignmentOptions.Center);
                H.ShrinkToFit(label, 22f);
            }

            public void Show(bool on)
            {
                foreach (Component c in new Component[] { less.rt, more.rt, label }) c.gameObject.SetActive(on);
            }

            public void Place(float y)
            {
                foreach (RectTransform rt in new[] { less.rt, more.rt, label.rectTransform }) rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -y);
            }

            public void Paint(string text)
            {
                Ui.SetText(label, text);
                H.Paint(less, true);
                H.Paint(more, true);
            }
        }

        private static GameObject root;
        private static bool open, failed;
        private static bool friendly; // what you call fights on your side
        private static int count = 1, skill = 1, size; // size: 0 for the squadron's own number
        private static Picker fighters, squadrons;
        private static Part part;
        private static RailPanel panel;
        private static KeyStrip keys;
        private static List<TestRange.Opponent> opponents;
        private static Stepper countS, acesS;
        private static H.SBtn againstB, friendlyB, skillB, fightB, acesB, respawnB, liveB, resetB, endB;
        private static TextMeshProUGUI status, foot;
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
            if (MenuKit.Outdated(ref root)) Build();
            if (!root.activeSelf) root.SetActive(true);
            Paint();
        }

        // ---------- build ----------

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.TestRangeScreen", 121, Scale);
            Transform t = root.transform;
            MenuKit.Clicks(t);
            status = Head(t, "Paused /", "Test range");
            panel = new RailPanel(t, PanelW, "Test range", Names, i => { if ((int)part != i) { part = (Part)i; Fill(); } });

            opponents = TestRange.Opponents();
            fighters = new Picker { list = FightRows() };
            squadrons = new Picker { list = AcesBridge.CanCall ? SquadronRows() : new List<Row>() };

            float half = (panel.width - Gap) / 2f;
            againstB = FixedButton(panel.box, "Against", RailPanel.ColumnX, half, "Against you", () => friendly = false);
            friendlyB = FixedButton(panel.box, "Friendly", RailPanel.ColumnX + half + Gap, half, "On your side", () => friendly = true);
            countS = new Stepper(panel.box, "Count", StepperW, by => count = Wrapped(count + by, 1, TestRange.MostBandits));
            skillB = FixedButton(panel.box, "Skill", RailPanel.ColumnX + StepperW + Gap, panel.width - StepperW - Gap, "", () => skill = (skill + 1) % Skills.Length);
            acesS = new Stepper(panel.box, "Size", StepperW, by => size = Wrapped(size + by, 0, AcesBridge.MostAces));
            foot = S.Label(panel.box, "Foot", Fc.Text, Compact.Caption, S.Dim, RailPanel.ColumnX, 0, panel.width, FootNoteH, 0f, TextAlignmentOptions.TopLeft);
            foot.enableWordWrapping = true;

            keys = new KeyStrip(t, "Back", Close);
            fightB = GoButton(t, "Fight", "START FIGHT", true, () => Launch(fighters.Picked.start()));
            acesB = GoButton(t, "Aces", "CALL ACES", true, () => Launch(squadrons.Picked.start()));
            PlaceGo(fightB);
            PlaceGo(acesB); // the same corner: one of them shows
            Fill();
            Plugin.Log.LogInfo($"Test range menu built: {opponents.Count} opponents ({opponents.Count(o => !o.aiFlies)} the AI can't fly, {opponents.Count(o => !o.plane.airToAir)} without air-to-air weapons), {squadrons.list.Count(r => r.start != null)} choices of aces.");
        }

        private const float FootNoteH = 84f, StepperW = 400f; // the note: two lines

        private const float SidesH = ButtonH + TileGap;

        /// <summary>The two buttons for the side it fights on; returns where the next line starts.</summary>
        private static float PlaceSides(float y)
        {
            foreach (H.SBtn b in new[] { againstB, friendlyB }) b.rt.anchoredPosition = new Vector2(b.rt.anchoredPosition.x, -y);
            return y + SidesH;
        }

        private static bool Usable(Row row) => row.usable && !(row.sea && friendly);

        private static int Wrapped(int n, int first, int last) => n < first ? last : n > last ? first : n;

        /// <summary>The part picked.</summary>
        private static void Fill()
        {
            for (int i = panel.content.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(panel.content.GetChild(i).gameObject);
            fighters.rows.Clear();
            squadrons.rows.Clear();
            respawnB = liveB = resetB = endB = null;
            panel.title.text = Names[(int)part];

            bool fight = part == Part.Dogfight, aces = part == Part.Aces;
            foreach (H.SBtn b in new[] { skillB, fightB }) b.rt.gameObject.SetActive(fight);
            foreach (H.SBtn b in new[] { againstB, friendlyB }) b.rt.gameObject.SetActive(fight || aces && AcesBridge.CanBefriend);
            countS.Show(fight);
            bool sizes = aces && AcesBridge.CanSize;
            acesS.Show(sizes);
            acesB.rt.gameObject.SetActive(aces);
            foot.gameObject.SetActive(aces);
            if (fight)
            {
                float y = PlaceSides(panel.Fit(FillPicker(fighters), foot: SidesH + ButtonH));
                countS.Place(y);
                skillB.rt.anchoredPosition = new Vector2(skillB.rt.anchoredPosition.x, -y);
            }
            else if (aces)
            {
                float y = panel.Fit(FillPicker(squadrons), foot: (AcesBridge.CanBefriend ? SidesH : 0f) + (sizes ? ButtonH + TileGap : 0f) + FootNoteH);
                if (AcesBridge.CanBefriend) y = PlaceSides(y);
                acesS.Place(y);
                if (sizes) y += ButtonH + TileGap;
                foot.rectTransform.anchoredPosition = new Vector2(RailPanel.ColumnX, -y);
            }
            else
            {
                float y = 0f;
                respawnB = Option(ref y, "", $"Destroyed targets come back after {RangePlan.RespawnSeconds:0} seconds.", () => TestRange.Respawning = !TestRange.Respawning);
                liveB = Option(ref y, "", "On: ships and defences everywhere shoot back. Off: only the live-fire site does.", () => TestRange.SetLiveDefences(!TestRange.LiveDefences));
                resetB = Option(ref y, "Reset targets", "Puts back every enemy target near you, damaged or destroyed.", () => { TestRange.ResetTargets(); Say("Targets reset."); });
                endB = Option(ref y, "End fights", "Takes every aircraft, ace and warship you called away.", () => { TestRange.EndFights(); Say("Fights ended."); });
                panel.Fit(y - Pad);
            }
        }

        private static readonly (RangeFight fight, string name, string tag)[] RandomFights =
        {
            (RangeFight.ModdedJet, "Modded jet", "one type"),
            (RangeFight.Superplane, "Superplane", "one type"),
            (RangeFight.Mixed, "Mixed group", "different types"),
            (RangeFight.Boss, "Superplane boss", "with escorts"),
            (RangeFight.Intercept, "Bomber or support plane", "with escorts"),
            (RangeFight.Anything, "Anything that flies", "one type"),
            (RangeFight.Submarine, "Submarine", $"up to {TestRange.MostBoats}, in the sea"),
        };

        // each sails with its own number of ships, whatever number of opponents is set
        private static readonly (NavalGroup group, string name)[] NavalFights =
        {
            (NavalGroup.Boats, "Patrol boats"), (NavalGroup.Pair, "Destroyer and frigate"),
            (NavalGroup.Strike, "Cruiser group"), (NavalGroup.Fleet, "Battleship fleet"),
        };

        private static List<Row> FightRows()
        {
            var rows = new List<Row> { new Row { name = "Random" } };
            foreach (var (fight, name, tag) in RandomFights.Where(f => f.fight != RangeFight.Submarine || opponents.Any(o => o.aiFlies && o.plane.group == AircraftGroup.Subs)))
                rows.Add(new Row { name = name, tag = tag, sea = fight == RangeFight.Submarine, start = () => TestRange.Dogfight(fight, opponents, count, Skills[skill].skill, friendly) });
            var naval = NavalFights.Where(f => RangeShips.Can(f.group)).ToList();
            if (naval.Count > 0) rows.Add(new Row { name = "Naval groups" });
            foreach (var (group, name) in naval)
                rows.Add(new Row { name = name, tag = NavalGroups.Size(group) + " ships", sea = true, start = () => TestRange.NavalFight(group, Skills[skill].skill) });
            List<UnitDefinition> flying = TestRange.FlyingShips();
            if (flying.Count > 0) rows.Add(new Row { name = "Flying ships" });
            foreach (UnitDefinition d in flying)
                rows.Add(new Row { name = d.unitName, tag = TestRange.IsAirfield(d) ? "take off from a friendly one" : "one at a time", start = () => TestRange.CallFlyingShip(d, Skills[skill].skill, friendly) });
            foreach (var group in opponents.GroupBy(o => o.plane.group))
            {
                rows.Add(new Row { name = group.Key.ToString() });
                foreach (TestRange.Opponent o in group)
                    rows.Add(new Row
                    {
                        name = o.def.unitName,
                        tag = !o.aiFlies ? "AI can't fly it" : o.plane.group == AircraftGroup.Subs ? "in the sea" : !o.armed ? "unarmed" : !o.plane.airToAir ? "no air-to-air" : "",
                        usable = o.aiFlies,
                        sea = o.plane.group == AircraftGroup.Subs,
                        start = () => TestRange.Dogfight(o, count, Skills[skill].skill, friendly),
                    });
            }
            return rows;
        }

        private static List<Row> SquadronRows()
        {
            List<object> named = AcesBridge.Squadrons.Where(d => AcesBridge.Airframe(d) != null).ToList();
            Row Tier(int tier, string called) => new Row { name = called, start = () => TestRange.CallAces(AcesBridge.NewSquadron(tier, null), size, friendly) };
            var rows = new List<Row>
            {
                new Row { name = "Random" },
                new Row { name = "Any squadron", start = () => TestRange.CallAces(null, size, friendly) },
                Tier(1, "Easy"), Tier(2, "Medium"), Tier(3, "Hard"),
                new Row { name = "Modded jets", start = () => TestRange.CallRandomAces(false, opponents, size, friendly) },
                new Row { name = "Superplanes", tag = "hard", start = () => TestRange.CallRandomAces(true, opponents, size, friendly) },
            };
            // the ones switched off in the Aces menu can still be picked by hand, but never come up at random
            List<object> on = named.Where(AcesBridge.InRotation).ToList(), off = named.Except(on).ToList();
            // nor is one listed that has been replaced: switched off, with another of its name on
            string NameOf(object d) => AcesBridge.Get<string>(d, "Squadron");
            var replaced = new HashSet<string>(on.Select(NameOf).Where(n => n != null), StringComparer.OrdinalIgnoreCase);
            off.RemoveAll(d => NameOf(d) is string n && replaced.Contains(n));
            void Named(string heading, List<object> squadrons)
            {
                if (squadrons.Count == 0) return;
                rows.Add(new Row { name = heading });
                rows.AddRange(squadrons.Select(d => new Row
                {
                    name = NameOf(d),
                    tag = AcesBridge.Airframe(d) + (AcesBridge.Mixed(d) ? " and others" : ""),
                    start = () => TestRange.CallAces(d, size, friendly),
                }));
            }
            if (on.Count > 0) rows.Add(new Row { name = "Named squadron", start = () => TestRange.CallNamedAces(on, size, friendly) });
            Named("Named", on);
            Named("Switched off in the aces menu", off);
            return rows;
        }

        private static H.SBtn Option(ref float y, string text, string what, Action click)
        {
            H.SBtn b = FixedButton(panel.content, "Option", 0, panel.width, text, click);
            b.rt.anchoredPosition = new Vector2(0, -y);
            TextMeshProUGUI l = S.Label(panel.content, "What", Fc.Text, Compact.Caption, S.Dim, 0, 0, panel.width, 10f, 0f, TextAlignmentOptions.TopLeft);
            y = Lines(l, what, 0, y + ButtonH + TileGap, panel.width) + Pad;
            return b;
        }

        /// <summary>Lists a picker's rows; returns their bottom.</summary>
        private static float FillPicker(Picker p)
        {
            const float side = 16f, UnderH = 38f;
            float w = panel.width, y = 0f;
            foreach (Row row in p.list)
            {
                if (row.start == null)
                {
                    if (y > 0f) y += Gap;
                    Caps(panel.content, row.name, 0, y, w);
                    y += HeadingH;
                    continue;
                }
                int i = p.rows.Count;
                Plate bg = SettingsScreen.NBox(panel.content, "Row", 0, y, w, RowH, Color.clear);
                TextMeshProUGUI label = H.Cut(bg.transform, "Name", Fc.TextMedium, Reading, S.White, side, 0, w - 2f * side, RowH);
                label.text = MissionsScreen.Esc(row.name);
                float h = RowH, room = w - 2f * side - S.Width(label) - Gap;
                H.ShrinkToFit(label, 24f);
                if (row.tag.Length > 0)
                {
                    TextMeshProUGUI tag = S.Label(bg.transform, "Tag", Fc.Text, Compact.Caption, S.Dim, side, 0, w - 2f * side, RowH, 0f, TextAlignmentOptions.MidlineRight);
                    tag.text = MissionsScreen.Esc(row.tag);
                    if (S.Width(tag) > room) // no room beside the name: under it
                    {
                        tag.alignment = TextAlignmentOptions.MidlineLeft;
                        MenuKit.Move(tag.rectTransform, side, FactH, w - 2f * side, UnderH);
                        H.ShrinkToFit(tag, 20f);
                        h = FactH + UnderH + TileGap;
                        bg.rectTransform.sizeDelta = new Vector2(w, h);
                    }
                }
                p.rows.Add((bg, label, MenuKit.Hit(bg, () => p.picked = i), row));
                y += h;
            }
            return y;
        }

        // ---------- every frame ----------

        private static void Paint()
        {
            bool flying = TestRange.Flying;
            PaintRows(fighters);
            PaintRows(squadrons);
            Ui.SetText(foot, !AcesBridge.CanCall ? "NO Aces High isn't installed, or this version can't be asked for a squadron."
                : friendly ? "They hunt enemy aircraft, so start a fight first." : "Aces only come when you call them here.");
            PaintFilter(againstB, !friendly);
            PaintFilter(friendlyB, friendly);
            countS.Paint(count + (friendly ? count == 1 ? " friend" : " friends" : count == 1 ? " opponent" : " opponents"));
            Ui.SetText(fightB.label, friendly ? "CALL FRIENDS" : "START FIGHT");
            acesS.Paint(size == 0 ? "Usual size" : size == 1 ? "1 ace" : size + " aces");
            Ui.SetText(skillB.label, Skills[skill].text);
            H.Paint(skillB, true);
            H.Paint(fightB, flying && fighters.Picked != null && Usable(fighters.Picked));
            H.Paint(acesB, flying && squadrons.Picked != null);
            if (part == Part.Targets)
            {
                Ui.SetText(respawnB.label, TestRange.Respawning ? "Respawn: on" : "Respawn: off");
                Ui.SetText(liveB.label, TestRange.LiveDefences ? "Targets shoot back: on" : "Targets shoot back: off");
                H.Paint(respawnB, true);
                H.Paint(liveB, true);
                H.Paint(resetB, true);
                H.Paint(endB, TestRange.Fighting);
            }
            panel.Paint((int)part);
            keys.Paint();
            Ui.SetText(status, Time.unscaledTime < noticeUntil ? noticeText : flying ? "" : "Take off to start a fight.");
            status.color = S.White;
        }

        private static void PaintRows(Picker p)
        {
            for (int i = 0; i < p.rows.Count; i++)
            {
                var (bg, label, hit, row) = p.rows[i];
                bg.SetPicked(i == p.picked);
                bg.SetFill(hit.hover ? S.Hover : Color.clear);
                label.color = Usable(row) ? S.White : S.Dim;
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
            if (problem != null) { Say(problem); return; }
            Close();
            LeaderboardMenu menu = SceneSingleton<LeaderboardMenu>.i;
            if (menu != null) menu.Close();
        }
    }
}

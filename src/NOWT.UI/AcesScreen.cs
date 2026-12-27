using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using H = NOWT.UI.HangarScreen;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// NO Aces High's Aces menu over the menu world, in one panel at the left (<see cref="RailPanel"/>): your record and
    /// medals, installed squadrons, rivals and difficulty, with the one-mission switch under their names. Everything shown and every action is NO Aces High's own (see
    /// <see cref="AcesBridge"/>). Its options are on the settings screen's Mods tab, one button away; what only its own
    /// menu has (test spawns, saved profiles) is behind OWN MENU. If this screen can't work, that menu opens instead.
    /// </summary>
    internal static class AcesScreen
    {
        private enum Page { Record, Squadrons, Rivals, Difficulty }

        private static readonly string[] Names = { "Record", "Squadrons", "Rivals", "Difficulty" };

        private const string ModName = "NO Aces High"; // its group on the Mods tab

        private static GameObject root;
        private static bool open, failed, dirty;
        private static int openedFrame = -1;
        private static Page page;

        public static bool IsOpen => open && !failed;

        public static void Open()
        {
            if (failed || !AcesBridge.Ready) { AcesBridge.OpenOwnMenu(); return; }
            open = dirty = true;
            openedFrame = Time.frameCount;
        }

        public static void Close()
        {
            open = false;
            if (root != null) root.SetActive(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        public static void LateUpdate()
        {
            if (failed) return;
            try { Tick(); }
            catch (Exception e)
            {
                failed = true;
                open = false;
                Plugin.Log.LogError($"Aces screen error, using NO Aces High's own menu from now on: {e}");
                if (root != null) root.SetActive(false);
            }
        }

        private static void Tick()
        {
            bool show = open && MainMenuWorld.WorldShown;
            if (!show)
            {
                if (root != null && root.activeSelf) root.SetActive(false);
                return;
            }
            if (root == null) Build();
            if (!root.activeSelf) root.SetActive(true);
            // Settings or its own menu may be up over this screen: then the key is theirs
            bool covered = AcesBridge.OwnMenuOpen || NowtCore.EscOwned;
            if (covered) refreshAfter = true;
            else if (refreshAfter) { refreshAfter = false; dirty = true; } // they may have changed what is shown here
            if (!covered && Time.frameCount != openedFrame && Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }
            if (dirty) { dirty = false; Fill(); }
            Paint();
        }

        private static bool refreshAfter;

        // ---------- build ----------

        private const float PanelW = 1120f, PicW = 132f;

        private static RailPanel panel;
        private static H.SBtn settingsB, ownB, switchB;
        private static TextMeshProUGUI status, switchNote;
        private static KeyStrip keys;
        private static string mod = "", said = "";
        private static float noticeUntil;
        private static float CW => panel.width;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.AcesScreen", 121, Scale);
            Transform t = root.transform;
            MenuKit.Clicks(t); // the world stays clear behind the panel
            status = Head(t, "MENU /", "ACES");
            mod = "NO Aces High " + ModCompat.AcesHigh.Version;

            panel = new RailPanel(t, PanelW, "SHOW", Names, i => { if ((int)page != i) { page = (Page)i; dirty = true; } });
            float y = panel.railBottom + Gap;
            Caps(panel.box, "NEXT MISSION", Pad, y, RailPanel.RailIn);
            y += HeadingH;
            switchB = FixedButton(panel.box, "Switch", Pad, RailPanel.RailIn, "ACES ON", () => AcesBridge.SkipNextMission = !AcesBridge.SkipNextMission);
            switchB.rt.anchoredPosition = new Vector2(Pad, -y);
            y += ButtonH + TileGap;
            switchNote = S.Label(panel.box, "Note", Fc.Text, 26f, S.Dim, Pad, y, RailPanel.RailIn, NoteH, 0f, TextAlignmentOptions.TopLeft);
            switchNote.enableWordWrapping = true;
            panel.railBottom = y + NoteH;

            keys = new KeyStrip(t, "‹ MAIN MENU", Close);
            settingsB = GoButton(t, "Settings", "ACES SETTINGS", false, OpenSettings);
            ownB = GoButton(t, "OwnMenu", "OWN MENU", false, AcesBridge.OpenOwnMenu);
            ownB.rt.gameObject.SetActive(AcesBridge.CanOpenOwnMenu);
            PlaceGo(settingsB, ownB);
            Plugin.Log.LogInfo("Aces screen built.");
        }

        private const float NoteH = 120f; // three lines

        private static void Say(string s)
        {
            said = MissionsScreen.Esc(s);
            noticeUntil = Time.unscaledTime + 4f;
        }

        private static void OpenSettings()
        {
            if (!SS.Usable) { AcesBridge.OpenOwnMenu(); return; } // the game's settings menu has no Mods tab
            SS.OpenOnMod = ModName;
            MainMenuWorld.OpenSettings();
        }

        private static void OpenFolder(string path)
        {
            System.IO.Directory.CreateDirectory(path);
            Application.OpenURL("file:///" + path.Replace('\\', '/'));
        }

        // ---------- the page, built anew whenever what it shows changes ----------

        private static readonly List<Action> paints = new List<Action>(); // the page's buttons
        private static Page filled;
        private static bool confirmReset;

        private static void Fill()
        {
            float scroll = filled == page ? panel.content.anchoredPosition.y : 0f; // keep the place after an action on the page
            filled = page;
            paints.Clear();
            for (int i = panel.content.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(panel.content.GetChild(i).gameObject);
            if (page != Page.Record) confirmReset = false;

            panel.rows[(int)Page.Squadrons].Number = AcesBridge.Squadrons.Count;
            panel.rows[(int)Page.Rivals].Number = AcesBridge.Rivals.Count;
            panel.title.text = page == Page.Record ? "YOUR RECORD" : Names[(int)page].ToUpperInvariant();
            panel.note.text = "";

            float h;
            switch (page)
            {
                case Page.Record: h = FillRecord(); break;
                case Page.Squadrons: h = FillSquadrons(); break;
                case Page.Rivals: h = FillRivals(); break;
                default: h = FillDifficulty(); break;
            }
            panel.Fit(h, scroll);
        }

        private static float FillRecord()
        {
            object r = AcesBridge.Record;
            int N(string f) => AcesBridge.Get<int>(r, f);
            float best = AcesBridge.Get<float>(r, "FastestWin");
            string squadron = best > 0f ? AcesBridge.Get<string>(r, "FastestWinSquadron") : "";
            (string label, string value)[] facts =
            {
                ("Squadrons faced", N("Encounters").ToString()),
                ("Beaten", N("Beaten").ToString()),
                ("Driven off", N("DrivenOff").ToString()),
                ("Got away", N("Escaped").ToString()),
                ("Aces shot down", $"{N("AcesDowned")}, {N("TierThreeDowned")} of them tier 3"),
                ("Aces shot down by others", N("AcesDownedByOthers").ToString()),
                ("Times they got you", N("TimesDowned").ToString()),
                ("Fastest win", AcesBridge.Mmss(best) + (string.IsNullOrEmpty(squadron) ? "" : ", " + squadron)),
            };
            float y = 0f;
            foreach ((string label, string value) in facts)
            {
                TextMeshProUGUI l = S.Label(panel.content, "Label", Fc.Text, Reading, S.Dim, 0, y, CW / 2f, FactH);
                l.text = label;
                float x = Mathf.Ceil(S.Width(l)) + Gap;
                TextMeshProUGUI v = H.Cut(panel.content, "Value", Fc.Text, Reading, S.White, x, y, CW - x, FactH, TextAlignmentOptions.MidlineRight);
                H.ShrinkToFit(v, 20f);
                v.text = MissionsScreen.Esc(value);
                y += FactH;
            }

            object[] medals = AcesBridge.Medals;
            var won = AcesBridge.Get<Dictionary<string, string>>(r, "Medals") ?? new Dictionary<string, string>();
            y = Heading(y, "MEDALS", $"{medals.Count(m => won.ContainsKey(AcesBridge.Get<string>(m, "Id") ?? ""))} of {medals.Length}");
            foreach (object m in medals)
            {
                bool has = won.TryGetValue(AcesBridge.Get<string>(m, "Id") ?? "", out string when);
                y = Entry(y, null, AcesBridge.Get<string>(m, "Name"), has ? S.Gold : S.Dim, null,
                    (AcesBridge.Get<string>(m, "How"), has ? S.Body : S.Dim), (has ? when : null, S.Dim));
            }

            var met = AcesBridge.MetSquadrons();
            if (met.Count > 0)
            {
                y = Heading(y, "SQUADRONS MET", met.Count.ToString());
                foreach ((string name, object rec) in met)
                {
                    int M(string f) => AcesBridge.Get<int>(rec, f);
                    float win = AcesBridge.Get<float>(rec, "FastestWin");
                    y = Entry(y, AcesBridge.MetEmblem(name, rec), name, S.White, null, (Join($"met {M("Met")}", $"beaten {M("Beaten")}",
                        $"{M("AcesDowned")} downed by you", $"got you {M("DownedYou")}", win > 0f ? $"best {AcesBridge.Mmss(win)}" : ""), S.Body));
                }
            }

            var reset = PageBtn(confirmReset ? "CLICK AGAIN TO RESET" : "RESET RECORD", () =>
            {
                if (!confirmReset) { confirmReset = true; dirty = true; return; }
                confirmReset = false;
                AcesBridge.ResetRecord();
                Say("Record reset");
                dirty = true;
            });
            if (confirmReset) reset.tubeOverride = S.Red;
            MenuKit.Move(reset.rt, 0, y + Gap, reset.rt.sizeDelta.x, ButtonH);
            return y + Gap + ButtonH;
        }

        private static float FillSquadrons()
        {
            List<object> all = AcesBridge.Squadrons;
            panel.note.text = $"{all.Count(AcesBridge.InRotation)} of {all.Count} in rotation";
            float y = Para(0, 0, CW, S.Dim, "Handmade squadrons installed. The ones in rotation can turn up in random encounters.") + Gap;
            (string text, Action act)[] buttons =
            {
                ("RELOAD", () => { AcesBridge.ReloadSquadrons(); Say($"{AcesBridge.Squadrons.Count} squadrons loaded"); dirty = true; }),
                ("SQUADRON FOLDER", () => OpenFolder(AcesBridge.SquadronFolder)),
                ("MUSIC FOLDER", () => OpenFolder(AcesBridge.MusicFolder)),
            };
            float w = (CW - (buttons.Length - 1) * Gap) / buttons.Length;
            for (int i = 0; i < buttons.Length; i++) MenuKit.Move(PageBtn(buttons[i].text, buttons[i].act, w).rt, i * (w + Gap), y, w, ButtonH);
            y += ButtonH + Gap;

            foreach (string f in AcesBridge.FailedFiles) y = Para(0, y, CW, S.Red, "Not loaded: " + f) + TileGap;
            foreach (object def in all)
            {
                string Str(string f) => AcesBridge.Get<string>(def, f);
                string name = Str("Squadron"), side = Str("Faction");
                if (string.IsNullOrWhiteSpace(name)) name = Str("Key") + " (random name)";
                bool on = AcesBridge.InRotation(def);

                var wanted = AcesBridge.Get<List<string>>(def, "Aircraft");
                string plane = wanted == null || wanted.Count == 0 ? "any allowed aircraft" : AcesBridge.Airframe(def) ?? $"not installed ({string.Join(", ", wanted)})";
                int members = AcesBridge.Get<System.Collections.ICollection>(def, "Members")?.Count ?? 0;
                int tier = AcesBridge.Get<int>(def, "Tier");
                string title2 = Str("Designation");
                if (string.IsNullOrWhiteSpace(title2)) title2 = Str("Title");
                var lines = new List<(string, Color)>
                {
                    (Join(Str("Unit"), string.IsNullOrWhiteSpace(side) ? "either side" : side), S.Dim),
                    (Join(title2, plane, members > 0 ? $"{Mathf.Min(members, 16)} {(members == 1 ? "ace" : "aces")}" : "2-4 aces",
                        tier > 0 ? $"tier {Mathf.Clamp(tier, 1, 3)}" : "random tier"), S.Body),
                };
                foreach (string problem in AcesBridge.Get<List<string>>(def, "Problems") ?? new List<string>()) lines.Add(("! " + problem, S.Gold));

                object d = def;
                y = Entry(y, AcesBridge.SquadronEmblem(def), name, on ? S.White : S.Dim,
                    PageBtn(on ? "IN ROTATION" : "LEFT OUT", () => { AcesBridge.SetInRotation(d, !AcesBridge.InRotation(d)); dirty = true; }, 200f, on), lines.ToArray());
            }
            return all.Count > 0 ? y : Para(0, y, CW, S.Body, "None installed. The squadron folder has a guide and a template to start from.");
        }

        private static float FillRivals()
        {
            List<object> all = AcesBridge.Rivals;
            if (all.Count > 0) panel.note.text = $"{all.Count(r => !AcesBridge.Get<bool>(r, "Gone"))} still flying";
            float y = Para(0, 0, CW, S.Dim, "Squadrons that fought you and got away. One may come back for a rematch with its survivors. A squadron you wiped out never returns.") + Gap;
            if (all.Count == 0) return Para(0, y, CW, S.Body, "No rivals yet.");
            foreach (object r in all)
            {
                string Str(string f) => AcesBridge.Get<string>(r, f);
                bool gone = AcesBridge.Get<bool>(r, "Gone");
                string name = Str("Name") ?? "?";
                int met = AcesBridge.Get<int>(r, "Meetings");
                string last = gone ? "wiped out" : Str("LastOutcome") == "withdraw" ? "driven off" : "got away";
                var flying = (AcesBridge.Get<System.Collections.IEnumerable>(r, "Survivors")?.Cast<object>() ?? Enumerable.Empty<object>())
                    .Select(p => AcesBridge.Get<string>(p, "Callsign") + (string.IsNullOrEmpty(AcesBridge.Get<string>(p, "Name")) ? "" : $" ({AcesBridge.Get<string>(p, "Name")})")).ToList();
                var fallen = AcesBridge.Get<List<string>>(r, "Fallen");
                y = Entry(y, AcesBridge.RivalEmblem(r), name, gone ? S.Dim : S.White,
                    PageBtn("FORGET", () => { AcesBridge.Forget(name); Say(name + " forgotten"); dirty = true; }, 150f),
                    (Str("Title"), S.Dim),
                    (Join($"tier {AcesBridge.Get<int>(r, "Tier")}", Str("Aircraft"), $"met {met} {(met == 1 ? "time" : "times")}", $"{last}, {Str("LastMet")}"), S.Body),
                    (flying.Count > 0 ? "Still flying: " + string.Join(", ", flying) : null, S.Body),
                    (fallen != null && fallen.Count > 0 ? "Shot down: " + string.Join(", ", fallen) : null, S.Red));
            }
            return y;
        }

        private static float FillDifficulty()
        {
            string now = AcesBridge.Difficulty;
            panel.note.text = MissionsScreen.Esc(now);
            float y = Para(0, 0, CW, S.Dim, "How skilled, how brave and how many. A preset sets NO Aces High's difficulty options at once; every option is under ACES SETTINGS.") + Gap;
            foreach ((object preset, string name, string what) in AcesBridge.Presets())
            {
                bool on = name == now;
                y = Entry(y, null, name, on ? S.Gold : S.White,
                    PageBtn(on ? "IN USE" : "USE", () => { AcesBridge.ApplyPreset(preset); Say(name + " applied"); dirty = true; }, 150f, on), (what, S.Body));
            }
            return now == "Custom" ? Para(0, y + Gap, CW, S.Dim, "Now: your own mix of settings. Using a preset replaces it.") : y;
        }

        // ---------- pieces ----------

        /// <summary>One line of a list: a name with a few lines under it, a picture at the left and a button at the right, if any. Returns its bottom.</summary>
        private static float Entry(float y, Texture2D picture, string name, Color c, H.SBtn button, params (string text, Color color)[] lines)
        {
            MenuKit.Box(panel.content, "Line", 0, y, CW, 2f, S.Line);
            float x = picture != null ? PicW + Gap : 0f, top = y + 2f + Gap, w = CW - x - (button != null ? button.rt.sizeDelta.x + Gap : 0f);
            float bottom = Para(x, top, w, c, name ?? "", Reading);
            foreach ((string text, Color color) in lines)
                if (!string.IsNullOrWhiteSpace(text)) bottom = Para(x, bottom, w, color, text);
            if (picture != null)
            {
                Emblem(picture, top);
                bottom = Mathf.Max(bottom, top + PicW);
            }
            if (button != null)
            {
                float bw = button.rt.sizeDelta.x;
                MenuKit.Move(button.rt, CW - bw, top, bw, ButtonH);
                bottom = Mathf.Max(bottom, top + ButtonH);
            }
            return bottom + Gap;
        }

        private static float Heading(float y, string text, string right)
        {
            y += Pad;
            Caps(panel.content, text, 0, y, CW);
            S.Label(panel.content, "HeadingR", Fc.Text, 26f, S.Dim, 0, y, CW, HeadingH, 0f, TextAlignmentOptions.MidlineRight).text = right;
            return y + HeadingH + TileGap;
        }

        /// <summary>Wrapped plain text; returns its bottom.</summary>
        private static float Para(float x, float y, float w, Color c, string text, float size = 26f)
        {
            TextMeshProUGUI t = S.Label(panel.content, "Text", Fc.Text, size, c, x, y, w, 10f, 0f, TextAlignmentOptions.TopLeft);
            return Lines(t, MissionsScreen.Esc(text), x, y, w);
        }

        private static string Join(params string[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));

        /// <summary>A squadron's emblem, fitted into a square at the left.</summary>
        private static void Emblem(Texture2D tex, float y)
        {
            float k = PicW / Mathf.Max(1f, Mathf.Max(tex.width, tex.height)), w = tex.width * k, h = tex.height * k;
            var img = MenuKit.TL(panel.content, "Emblem", (PicW - w) / 2f, y + (PicW - h) / 2f, w, h).gameObject.AddComponent<RawImage>();
            img.texture = tex;
            img.raycastTarget = false;
        }

        /// <summary>A button on the page: as wide as its text, or a set width.</summary>
        private static H.SBtn PageBtn(string text, Action click, float w = 0f, bool gold = false)
        {
            H.SBtn b = w > 0f ? FixedButton(panel.content, "Btn", 0, w, text, click)
                : H.MakeBtn(panel.content, "Btn", 0, 0, ButtonH, text, false, click, size: Compact.Caption, spacing: 0.04f);
            b.gold = gold;
            paints.Add(() => H.Paint(b, true));
            return b;
        }

        // ---------- paint ----------

        private static void Paint()
        {
            panel.Paint((int)page);
            bool skip = AcesBridge.SkipNextMission, say = Time.unscaledTime < noticeUntil;
            Ui.SetText(status, say ? said : mod);
            status.color = say ? S.Gold : S.Dim;
            Ui.SetText(switchB.label, skip ? "ACES OFF" : "ACES ON");
            switchB.gold = !skip;
            H.Paint(switchB, true);
            Ui.SetText(switchNote, skip ? "No aces in the next mission. Back on after it." : "Click to fly one mission without aces.");
            foreach (Action a in paints) a();
            H.Paint(settingsB, true);
            H.Paint(ownB, true);
            keys.Paint();
        }
    }
}

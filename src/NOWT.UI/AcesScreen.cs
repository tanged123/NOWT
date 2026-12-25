using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// NO Aces High's Aces menu over the menu world, in the Sortie look of the Workshop and Missions screens: pages on
    /// the left (your record and medals, installed squadrons, rivals, difficulty), the page on the right, and the
    /// one-mission switch under the pages. Everything shown and every action is NO Aces High's own (see
    /// <see cref="AcesBridge"/>). Its options are on the settings screen's Mods tab, one button away; what only its own
    /// menu has (test spawns, saved profiles) is behind OWN MENU. If this screen can't work, that menu opens instead.
    /// </summary>
    internal static class AcesScreen
    {
        private enum Page { Record, Squadrons, Rivals, Difficulty }

        private static readonly (Page page, string label, string title)[] Pages =
        {
            (Page.Record, "Record", "YOUR RECORD"),
            (Page.Squadrons, "Squadrons", "SQUADRONS"),
            (Page.Rivals, "Rivals", "RIVALS"),
            (Page.Difficulty, "Difficulty", "DIFFICULTY"),
        };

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

        // ---------- build (the Workshop screen's grid: 1920x1080 canvas) ----------

        private class NavBtn { public Image bg; public Neon neon; public TextMeshProUGUI label, note; public Hit hit; }

        private const float X0 = 80, Top = 112, Bot = 952, ListH = Bot - Top, GW = 300;
        private const float PanelX = 414, Pad = 30, HeadH = 74;
        private static float PanelW => MenuKit.Right - PanelX;
        private static float CW => PanelW - 2 * Pad; // the page's width
        private const float Gap = 14;

        private static readonly Color CardFill = new Color32(0x10, 0x12, 0x14, 255);

        private static readonly List<NavBtn> nav = new List<NavBtn>();
        private static HangarScreen.SBtn backB, settingsB, ownB, switchB;
        private static TextMeshProUGUI title, note, switchNote, notice;
        private static RectTransform content, hints;
        private static float hintW, noticeUntil;

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.AcesScreen", 121);
            Transform t = root.transform;
            MenuKit.Clicks(t); // the world stays clear behind the boxes
            MenuKit.Strips(t, 86, 966);

            var crumb = SS.W(t, "Crumb", 13, S.Dim, X0, 22, 400, 50);
            crumb.text = "MENU /";
            SS.W(t, "Title", 13, S.Gold, X0 + S.Width(crumb) + 16, 22, 600, 50).text = "ACES";
            SS.W(t, "Status", 12, S.Dim, MenuKit.Right - 800, 22, 800, 50, TextAlignmentOptions.MidlineRight, 0.18f).text = $"NO ACES HIGH {ModCompat.AcesHigh.Version}";
            NeonRule.Add(t, X0, 84, MenuKit.Right - X0);

            // pages
            Transform box = SS.NBox(t, "Show", X0, Top, GW, 50 + Pages.Length * 50 + 8 + SS.Cut, out _, SS.Cut).transform;
            SS.W(box, "Lbl", 11, S.Dim, 32, 12, 240, 32, TextAlignmentOptions.MidlineLeft, 0.18f).text = "SHOW";
            for (int i = 0; i < Pages.Length; i++)
            {
                Page p = Pages[i].page;
                nav.Add(MakeNav(box, 50 + i * 50, Pages[i].label, () => { if (page != p) { page = p; dirty = true; } }));
            }

            // the one-mission switch
            Transform next = SS.NBox(t, "NextMission", X0, Bot - 172, GW, 172, out _).transform;
            SS.W(next, "Lbl", 11, S.Dim, 20, 12, 260, 28, TextAlignmentOptions.MidlineLeft, 0.18f).text = "NEXT MISSION";
            switchB = HangarScreen.MakeBtn(next, "Switch", 20, 50, 40, "ACES ON", false,
                () => AcesBridge.SkipNextMission = !AcesBridge.SkipNextMission, w: GW - 40, size: 11f);
            switchNote = SS.P(next, "Note", 17, S.Dim, 20, 102, GW - 40, 60);

            // the page
            Transform panel = SS.NBox(t, "Page", PanelX, Top, PanelW, ListH, out _, SS.Cut).transform;
            title = SS.W(panel, "Title", 17, S.White, Pad, 16, 700, 44);
            note = SS.W(panel, "Note", 11, S.Dim, PanelW - Pad - 700, 16, 700, 44, TextAlignmentOptions.MidlineRight, 0.18f);
            Image vp = MenuKit.Box(panel, "Viewport", Pad, HeadH, CW, ListH - HeadH - 40, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            content = MenuKit.TL(vp.transform, "Content", 0, 0, CW, 0);
            var sr = vp.gameObject.AddComponent<ScrollRect>();
            sr.content = content;
            sr.viewport = vp.rectTransform;
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 60f;

            // footer
            backB = HangarScreen.MakeBtn(t, "Back", X0, 980, 56, "‹ MAIN MENU", false, Close, size: 15f, shape: HangarScreen.Shape.Back);
            settingsB = HangarScreen.MakeBtn(t, "Settings", 0, 980, 56, "ACES SETTINGS", false, OpenSettings, size: 15f);
            float sw = settingsB.rt.sizeDelta.x;
            MenuKit.Move(settingsB.rt, MenuKit.Right - sw, 980, sw, 56);
            ownB = HangarScreen.MakeBtn(t, "OwnMenu", 0, 980, 56, "OWN MENU", false, AcesBridge.OpenOwnMenu, size: 15f);
            float ow = ownB.rt.sizeDelta.x;
            MenuKit.Move(ownB.rt, MenuKit.Right - sw - 16 - ow, 980, ow, 56);
            ownB.rt.gameObject.SetActive(AcesBridge.CanOpenOwnMenu);
            hints = MenuKit.TL(t, "Hints", 0, 980, 10, 56);
            hintW = MissionsScreen.KeyHint(hints, 0, "ESC", "BACK");
            notice = SS.W(t, "Notice", 12, S.Gold, 0, 980, 10, 56, TextAlignmentOptions.MidlineRight, 0.12f);
            PlaceHints();

            Plugin.Log.LogInfo("Aces screen built.");
        }

        private static NavBtn MakeNav(Transform box, float y, string text, Action click)
        {
            var b = new NavBtn { bg = MenuKit.Box(box, "Nav", 16, y, GW - 32, 44, Color.clear) };
            b.neon = Neon.Add(b.bg.transform, true, behind: true);
            b.neon.enabled = false;
            b.label = SS.L(b.bg.transform, "Label", 21, S.Body, 16, 0, 160, 44);
            b.label.text = text;
            b.note = SS.W(b.bg.transform, "Note", 10, S.Dim, GW - 32 - 16 - 120, 0, 120, 44, TextAlignmentOptions.MidlineRight, 0.12f);
            b.hit = MenuKit.Hit(b.bg, click);
            return b;
        }

        /// <summary>The notice and ESC BACK as one group, centred on the screen.</summary>
        private static void PlaceHints()
        {
            bool say = Time.unscaledTime < noticeUntil;
            if (notice.gameObject.activeSelf != say) notice.gameObject.SetActive(say);
            float nw = say ? S.Width(notice) : 0f, total = nw + (say ? 26f : 0f) + hintW, x = 960f - total / 2f;
            MenuKit.Move(notice.rectTransform, x, 980, nw + 4, 56);
            MenuKit.Move(hints, x + total - hintW, 980, hintW, 56);
        }

        private static void Say(string s)
        {
            Ui.SetText(notice, MissionsScreen.Esc(s.ToUpperInvariant()));
            noticeUntil = Time.unscaledTime + 4f;
            PlaceHints();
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
            float scroll = filled == page ? content.anchoredPosition.y : 0f; // keep the place after an action on the page
            filled = page;
            paints.Clear();
            for (int i = content.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(content.GetChild(i).gameObject);
            if (page != Page.Record) confirmReset = false;

            int rivals = AcesBridge.Rivals.Count, squadrons = AcesBridge.Squadrons.Count;
            nav[(int)Page.Squadrons].note.text = squadrons.ToString();
            nav[(int)Page.Rivals].note.text = rivals.ToString();
            nav[(int)Page.Difficulty].note.text = AcesBridge.Difficulty.ToUpperInvariant();
            title.text = Pages[(int)page].title;

            float h;
            switch (page)
            {
                case Page.Record: h = FillRecord(); break;
                case Page.Squadrons: h = FillSquadrons(); break;
                case Page.Rivals: h = FillRivals(); break;
                default: h = FillDifficulty(); break;
            }
            content.sizeDelta = new Vector2(CW, h);
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(scroll, 0f, Mathf.Max(0f, h - (ListH - HeadH - 40))));
        }

        private static float FillRecord()
        {
            object r = AcesBridge.Record;
            int N(string f) => AcesBridge.Get<int>(r, f);
            float best = AcesBridge.Get<float>(r, "FastestWin");
            (string label, string value, string sub)[] tiles =
            {
                ("SQUADRONS FACED", N("Encounters").ToString(), ""),
                ("BEATEN", N("Beaten").ToString(), ""),
                ("DRIVEN OFF", N("DrivenOff").ToString(), ""),
                ("GOT AWAY", N("Escaped").ToString(), ""),
                ("ACES SHOT DOWN", N("AcesDowned").ToString(), $"{N("TierThreeDowned")} tier 3"),
                ("DOWNED BY OTHERS", N("AcesDownedByOthers").ToString(), ""),
                ("TIMES THEY GOT YOU", N("TimesDowned").ToString(), ""),
                ("FASTEST WIN", AcesBridge.Mmss(best), best > 0f ? AcesBridge.Get<string>(r, "FastestWinSquadron") : ""),
            };
            const float th = 92f;
            float tw = (CW - 3 * Gap) / 4f;
            float y = 0f;
            for (int i = 0; i < tiles.Length; i++)
            {
                Transform b = Card(i % 4 * (tw + Gap), y + i / 4 * (th + Gap), tw, th);
                SS.W(b, "Lbl", 11, S.Dim, 18, 12, tw - 36, 24, TextAlignmentOptions.MidlineLeft, 0.14f).text = tiles[i].label;
                var v = SS.L(b, "Value", 38, S.White, 18, 38, tw - 36, 44);
                v.text = tiles[i].value;
                Cut(SS.L(b, "Sub", 18, S.Dim, 18 + S.Width(v) + 14, 46, tw - 50 - S.Width(v), 34), tiles[i].sub);
            }
            y += 2 * (th + Gap) + 14;

            object[] medals = AcesBridge.Medals;
            var won = AcesBridge.Get<Dictionary<string, string>>(r, "Medals") ?? new Dictionary<string, string>();
            y = Heading(y, "MEDALS", $"{medals.Count(m => won.ContainsKey(AcesBridge.Get<string>(m, "Id") ?? ""))} OF {medals.Length}");
            const float mh = 104f;
            float mw = (CW - 4 * Gap) / 5f;
            for (int i = 0; i < medals.Length; i++)
            {
                bool has = won.TryGetValue(AcesBridge.Get<string>(medals[i], "Id") ?? "", out string when);
                Transform b = Card(i % 5 * (mw + Gap), y + i / 5 * (mh + Gap), mw, mh, has);
                Cut(SS.L(b, "Name", 21, has ? S.Gold : S.Dim, 16, 8, mw - 32, 30), AcesBridge.Get<string>(medals[i], "Name"));
                SS.P(b, "How", 17, has ? S.Body : S.Faint, 16, 38, mw - 32, 42).text = MissionsScreen.Esc(AcesBridge.Get<string>(medals[i], "How") ?? "");
                if (has) SS.W(b, "When", 9, S.Dim, 16, mh - 24, mw - 32, 18, TextAlignmentOptions.MidlineRight).text = when;
            }
            y += (medals.Length + 4) / 5 * (mh + Gap) + 14;

            var met = AcesBridge.MetSquadrons();
            note.text = "";
            if (met.Count > 0)
            {
                y = Heading(y, "SQUADRONS MET", met.Count.ToString());
                foreach ((string name, object rec) in met)
                {
                    const float h = 60f;
                    Transform b = Card(0, y, CW, h);
                    Emblem(b, AcesBridge.MetEmblem(name, rec), 44, h);
                    int M(string f) => AcesBridge.Get<int>(rec, f);
                    Cut(SS.L(b, "Name", 21, S.White, 80, 0, 420, h), name);
                    float win = AcesBridge.Get<float>(rec, "FastestWin");
                    SS.L(b, "Record", 19, S.Body, 520, 0, CW - 540, h, TextAlignmentOptions.MidlineRight).text =
                        $"met {M("Met")}  ·  beaten {M("Beaten")}  ·  {M("AcesDowned")} downed by you  ·  got you {M("DownedYou")}" + (win > 0f ? $"  ·  best {AcesBridge.Mmss(win)}" : "");
                    y += h + 8;
                }
                y += 6;
            }

            var reset = PageBtn(content, 0, y, confirmReset ? "CLICK AGAIN TO RESET" : "RESET RECORD", () =>
            {
                if (!confirmReset) { confirmReset = true; dirty = true; return; }
                confirmReset = false;
                AcesBridge.ResetRecord();
                Say("Record reset");
                dirty = true;
            });
            if (confirmReset) reset.tubeOverride = S.Red;
            return y + 40;
        }

        private static float FillSquadrons()
        {
            List<object> all = AcesBridge.Squadrons;
            note.text = $"{all.Count(AcesBridge.InRotation)} OF {all.Count} IN ROTATION";
            var p = SS.P(content, "Intro", 19, S.Dim, 0, 0, CW - 470, 52);
            p.text = "Handmade squadrons installed. The ones in rotation can turn up in random encounters.";
            float x = CW;
            foreach ((string text, Action act) in new (string, Action)[]
            {
                ("MUSIC FOLDER", () => OpenFolder(AcesBridge.MusicFolder)),
                ("SQUADRON FOLDER", () => OpenFolder(AcesBridge.SquadronFolder)),
                ("RELOAD", () => { AcesBridge.ReloadSquadrons(); Say($"{AcesBridge.Squadrons.Count} squadrons loaded"); dirty = true; }),
            })
            {
                var b = PageBtn(content, 0, 0, text, act);
                x -= b.rt.sizeDelta.x;
                MenuKit.Move(b.rt, x, 0, b.rt.sizeDelta.x, 40);
                x -= 12;
            }
            MenuKit.Move(p.rectTransform, 0, 0, x, 52);

            float y = 66;
            foreach (string f in AcesBridge.FailedFiles) y = Para(content, 0, y, CW, 18, S.Red, "Not loaded: " + f) + 8;
            foreach (object def in all)
            {
                string Str(string f) => AcesBridge.Get<string>(def, f);
                string name = Str("Squadron"), side = Str("Faction"), unit = Str("Unit");
                if (string.IsNullOrWhiteSpace(name)) name = Str("Key") + " (random name)";
                bool on = AcesBridge.InRotation(def);

                Transform b = Card(0, y, CW, 10);
                var n = SS.L(b, "Name", 24, on ? S.White : S.Dim, 104, 12, 10, 32);
                Cut(n, name);
                float nw = Mathf.Min(S.Width(n) + 4, 520);
                n.rectTransform.sizeDelta = new Vector2(nw, 32);
                Cut(SS.L(b, "Unit", 19, S.Dim, 104 + nw + 16, 13, CW - 104 - nw - 16 - 230, 32), Join(unit, string.IsNullOrWhiteSpace(side) ? "either side" : side));

                var wanted = AcesBridge.Get<List<string>>(def, "Aircraft");
                string plane = wanted == null || wanted.Count == 0 ? "any allowed aircraft" : AcesBridge.Airframe(def) ?? $"not installed ({string.Join(", ", wanted)})";
                int members = AcesBridge.Get<System.Collections.ICollection>(def, "Members")?.Count ?? 0;
                int tier = AcesBridge.Get<int>(def, "Tier");
                string title2 = Str("Designation");
                if (string.IsNullOrWhiteSpace(title2)) title2 = Str("Title");
                float ty = Para(b, 104, 46, CW - 104 - 230, 19, S.Body, Join(title2, plane,
                    members > 0 ? $"{Mathf.Min(members, 16)} {(members == 1 ? "ace" : "aces")}" : "2-4 aces", tier > 0 ? $"tier {Mathf.Clamp(tier, 1, 3)}" : "random tier"));
                foreach (string problem in AcesBridge.Get<List<string>>(def, "Problems") ?? new List<string>())
                    ty = Para(b, 104, ty + 2, CW - 104 - 230, 17, S.Gold, "! " + problem);
                float h = Mathf.Max(92, ty + 14);
                ((RectTransform)b).sizeDelta = new Vector2(CW, h);
                Emblem(b, AcesBridge.SquadronEmblem(def), 64, 92);

                object d = def;
                var toggle = PageBtn(b, 0, 26, on ? "IN ROTATION" : "LEFT OUT", () => { AcesBridge.SetInRotation(d, !AcesBridge.InRotation(d)); dirty = true; }, 190, on);
                MenuKit.Move(toggle.rt, CW - 20 - 190, 26, 190, 40);
                y += h + 10;
            }
            if (all.Count == 0) y = Para(content, 0, y, CW, 21, S.Body, "None installed. The squadron folder has a guide and a template to start from.");
            return y;
        }

        private static float FillRivals()
        {
            List<object> all = AcesBridge.Rivals;
            note.text = all.Count == 0 ? "" : $"{all.Count(r => !AcesBridge.Get<bool>(r, "Gone"))} STILL FLYING";
            float y = Para(content, 0, 0, CW, 19, S.Dim, "Squadrons that fought you and got away. One may come back for a rematch with its survivors. A squadron you wiped out never returns.") + 16;
            if (all.Count == 0) return Para(content, 0, y, CW, 21, S.Body, "No rivals yet.");
            foreach (object r in all)
            {
                string Str(string f) => AcesBridge.Get<string>(r, f);
                bool gone = AcesBridge.Get<bool>(r, "Gone");
                Transform b = Card(0, y, CW, 10);
                string name = Str("Name") ?? "?";
                var n = SS.L(b, "Name", 24, gone ? S.Dim : S.White, 104, 12, 10, 32);
                Cut(n, name);
                float nw = Mathf.Min(S.Width(n) + 4, 520);
                n.rectTransform.sizeDelta = new Vector2(nw, 32);
                Cut(SS.L(b, "Title", 19, S.Dim, 104 + nw + 16, 13, CW - 104 - nw - 16 - 190, 32), Str("Title"));

                int met = AcesBridge.Get<int>(r, "Meetings");
                string last = gone ? "wiped out" : Str("LastOutcome") == "withdraw" ? "driven off" : "got away";
                float w = CW - 104 - 190;
                float ty = Para(b, 104, 46, w, 19, S.Body, Join($"tier {AcesBridge.Get<int>(r, "Tier")}", Str("Aircraft"),
                    $"met {met} {(met == 1 ? "time" : "times")}", $"{last}, {Str("LastMet")}"));
                var flying = (AcesBridge.Get<System.Collections.IEnumerable>(r, "Survivors")?.Cast<object>() ?? Enumerable.Empty<object>())
                    .Select(p => AcesBridge.Get<string>(p, "Callsign") + (string.IsNullOrEmpty(AcesBridge.Get<string>(p, "Name")) ? "" : $" ({AcesBridge.Get<string>(p, "Name")})")).ToList();
                if (flying.Count > 0) ty = Para(b, 104, ty + 2, w, 19, S.Body, "Still flying: " + string.Join(", ", flying));
                var fallen = AcesBridge.Get<List<string>>(r, "Fallen");
                if (fallen != null && fallen.Count > 0) ty = Para(b, 104, ty + 2, w, 19, S.Red, "Shot down: " + string.Join(", ", fallen));
                float h = Mathf.Max(92, ty + 14);
                ((RectTransform)b).sizeDelta = new Vector2(CW, h);
                Emblem(b, AcesBridge.RivalEmblem(r), 64, 92);
                var forget = PageBtn(b, 0, 26, "FORGET", () => { AcesBridge.Forget(name); Say(name + " forgotten"); dirty = true; }, 140);
                MenuKit.Move(forget.rt, CW - 20 - 140, 26, 140, 40);
                y += h + 10;
            }
            return y;
        }

        private static float FillDifficulty()
        {
            string now = AcesBridge.Difficulty;
            note.text = now.ToUpperInvariant();
            float y = Para(content, 0, 0, CW, 19, S.Dim, "How skilled, how brave and how many. A preset sets NO Aces High's difficulty options at once; every option is under ACES SETTINGS.") + 16;
            foreach ((object preset, string name, string what) in AcesBridge.Presets())
            {
                const float h = 92f;
                bool on = name == now;
                Transform b = Card(0, y, CW, h, on);
                SS.W(b, "Name", 16, on ? S.Gold : S.White, 24, 14, 500, 32).text = name.ToUpperInvariant();
                Cut(SS.L(b, "What", 20, S.Body, 24, 48, CW - 48 - 200, 30), what);
                var use = PageBtn(b, 0, 26, on ? "IN USE" : "USE", () => { AcesBridge.ApplyPreset(preset); Say(name + " applied"); dirty = true; }, 160, on);
                MenuKit.Move(use.rt, CW - 20 - 160, 26, 160, 40);
                y += h + 10;
            }
            if (now == "Custom") y = Para(content, 0, y + 6, CW, 19, S.Dim, "Now: your own mix of settings. Using a preset replaces it.");
            return y;
        }

        // ---------- pieces ----------

        private static Transform Card(float x, float y, float w, float h, bool gold = false)
            => SS.NBox(content, "Card", x, y, w, h, out _, gold: gold, fill: CardFill).transform;

        private static float Heading(float y, string text, string right)
        {
            SS.W(content, "Heading", 12, S.Dim, 0, y, 500, 28, TextAlignmentOptions.MidlineLeft, 0.18f).text = text;
            SS.W(content, "HeadingR", 12, S.Dim, CW - 500, y, 500, 28, TextAlignmentOptions.MidlineRight, 0.18f).text = right;
            return y + 38;
        }

        /// <summary>Plain text (never markup) on one line, cut short where its box ends.</summary>
        private static void Cut(TextMeshProUGUI t, string text)
        {
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.enableWordWrapping = false;
            t.text = MissionsScreen.Esc(text ?? "");
        }

        /// <summary>Wrapped plain text; returns its bottom edge.</summary>
        private static float Para(Transform p, float x, float y, float w, float size, Color c, string text)
        {
            var t = SS.P(p, "Text", size, c, x, y, w, 10);
            t.text = MissionsScreen.Esc(text);
            float h = MenuKit.Height(t, t.text, w);
            t.rectTransform.sizeDelta = new Vector2(w, h);
            return y + h;
        }

        private static string Join(params string[] parts) => string.Join("  ·  ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));

        /// <summary>A squadron's emblem, fitted into a square at the left of a card, centred on its first h.</summary>
        private static void Emblem(Transform card, Texture2D tex, float size, float h)
        {
            if (tex == null) return;
            float k = size / Mathf.Max(1f, Mathf.Max(tex.width, tex.height)), w = tex.width * k, eh = tex.height * k;
            var img = MenuKit.TL(card, "Emblem", 20 + (size - w) / 2f, (h - eh) / 2f, w, eh).gameObject.AddComponent<RawImage>();
            img.texture = tex;
            img.raycastTarget = false;
        }

        private static HangarScreen.SBtn PageBtn(Transform p, float x, float y, string text, Action click, float w = 0f, bool gold = false)
        {
            var b = HangarScreen.MakeBtn(p, "Btn", x, y, 40, text, gold, click, w: w, size: 11f);
            paints.Add(() => HangarScreen.Paint(b, true));
            return b;
        }

        // ---------- paint ----------

        private static void Paint()
        {
            for (int i = 0; i < nav.Count; i++)
            {
                NavBtn b = nav[i];
                bool on = (int)page == i;
                if (b.neon.enabled != on) b.neon.enabled = on;
                b.bg.color = !on && b.hit.hover ? MenuKit.A(S.White, 0.05f) : Color.clear;
                b.label.color = on ? S.Gold : b.hit.hover ? S.White : S.Body;
            }
            bool skip = AcesBridge.SkipNextMission;
            Ui.SetText(switchB.label, skip ? "ACES OFF" : "ACES ON");
            switchB.gold = !skip;
            HangarScreen.Paint(switchB, true);
            Ui.SetText(switchNote, skip ? "No aces in the next mission. Back on after it." : "Click to fly one mission without aces.");
            foreach (Action a in paints) a();
            HangarScreen.Paint(backB, true);
            HangarScreen.Paint(settingsB, true);
            HangarScreen.Paint(ownB, true);
            if (notice.gameObject.activeSelf != Time.unscaledTime < noticeUntil) PlaceHints();
        }
    }
}

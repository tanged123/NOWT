using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C Settings › Controls and Settings › Key Bindings (design canvas "NOWT Main Menu", artboards
    /// Main and Bindings). Opens in place of the game's Controls tab wherever the game's settings menu is
    /// (main menu, pause menu, the NOWT menu world); the other tabs hand back to the game's settings menu.
    ///
    /// Controls: the game's own control options (the PlayerPrefs its ControlsMenu writes, slider ranges read
    /// from that menu's prefab) and NOWT's, staged until Apply. Key Bindings: the game's keyboard and mouse
    /// binds (Rewired) and NOWT's keys, see BindModel. Joystick and Gamepad open the game's binding editor.
    /// </summary>
    internal static class SettingsScreen
    {
        // ---------- options (Controls page) ----------

        private enum Kind { Toggle, Slider, Key, Select }

        private abstract class Opt
        {
            public string Label, Desc;
            public bool Nowt;
            public Kind Kind;
            public float Min, Max, Step; public int Dec; public string Unit = "";
            public string[] Options;
            public BindRow Row; // Key
            public abstract object Read();
            public abstract object Default { get; }
            public abstract void Write(object v);
        }

        private sealed class PrefOpt : Opt
        {
            public string Key; public object Def;
            public override object Read()
            {
                if (Kind == Kind.Toggle) return PlayerPrefs.GetInt(Key, (bool)Def ? 1 : 0) != 0;
                if (Kind == Kind.Select) return PlayerPrefs.GetInt(Key, (int)Def);
                return PlayerPrefs.GetFloat(Key, (float)Def);
            }
            public override object Default => Def;
            public override void Write(object v)
            {
                if (Kind == Kind.Toggle) PlayerPrefs.SetInt(Key, (bool)v ? 1 : 0);
                else if (Kind == Kind.Select) PlayerPrefs.SetInt(Key, (int)v);
                else PlayerPrefs.SetFloat(Key, (float)v);
            }
        }

        private sealed class CfgOpt : Opt
        {
            public ConfigEntryBase Entry;
            public override object Read() => Entry.BoxedValue;
            public override object Default => Entry.DefaultValue;
            public override void Write(object v) => Entry.BoxedValue = v;
        }

        private sealed class KeyOpt : Opt
        {
            public override object Read() => null;
            public override object Default => null;
            public override void Write(object v) { }
        }

        private sealed class Group
        {
            public string Label, Note;
            public List<Opt> Opts = new List<Opt>();
        }

        private static readonly List<Group> groups = new List<Group>();
        private static readonly Dictionary<Opt, object> staged = new Dictionary<Opt, object>();
        private static int groupIndex;

        private static object Value(Opt o) => staged.TryGetValue(o, out object v) ? v : o.Read();

        private static void BuildOptions(GameObject controlsPrefab)
        {
            groups.Clear();
            ControlsMenu cm = controlsPrefab != null ? controlsPrefab.GetComponentInChildren<ControlsMenu>(true) : null;
            Opt GB(string key, bool def, string label, string desc) => new PrefOpt { Key = key, Def = def, Label = label, Desc = desc, Kind = Kind.Toggle };
            Opt GF(string key, float def, string slider, float min, float max, float step, int dec, string unit, string label, string desc)
            {
                Slider s = cm != null ? Traverse.Create(cm).Field(slider).GetValue<Slider>() : null;
                if (s != null) { min = s.minValue; max = s.maxValue; }
                return new PrefOpt { Key = key, Def = def, Label = label, Desc = desc, Kind = Kind.Slider, Min = min, Max = max, Step = step, Dec = dec, Unit = unit };
            }
            Opt CB(string guid, string sec, string key, string label, string desc)
            {
                ConfigEntryBase e = NowtCfg.Find(guid, sec, key);
                return e != null && e.SettingType == typeof(bool) ? new CfgOpt { Entry = e, Label = label, Desc = desc, Nowt = true, Kind = Kind.Toggle } : null;
            }
            Opt CF(string guid, string sec, string key, float min, float max, float step, int dec, string unit, string label, string desc)
            {
                ConfigEntryBase e = NowtCfg.Find(guid, sec, key);
                return e != null && e.SettingType == typeof(float)
                    ? new CfgOpt { Entry = e, Label = label, Desc = desc, Nowt = true, Kind = Kind.Slider, Min = min, Max = max, Step = step, Dec = dec, Unit = unit } : null;
            }
            Opt K(string label, string desc)
            {
                BindRow r = BindModel.Rows.FirstOrDefault(x => x.IsNowt && x.Label == label);
                return r != null ? new KeyOpt { Row = r, Label = r.Label == "Mouse aim on / off" ? "Mouse aim on / off" : label, Desc = desc, Nowt = true, Kind = Kind.Key } : null;
            }
            void Add(string label, string note, params Opt[] opts)
            {
                var g = new Group { Label = label, Note = note };
                g.Opts.AddRange(opts.Where(o => o != null));
                if (g.Opts.Count > 0) groups.Add(g);
            }
            string mf = NowtCfg.MouseFlight;

            Add("Mouse Aim", "The plane flies to where you point",
                CB(mf, "1. General", "Enabled", "Mouse aim", "Point with the mouse and the plane flies there."),
                K("Mouse aim on / off", "Key that turns mouse aim on and off in flight."),
                CF(mf, "2. Mouse", "Sensitivity", 0.1f, 5f, 0.1f, 1, "", "Aim sensitivity", "How far the aim point moves per mouse movement."),
                CB(mf, "2. Mouse", "Invert Y", "Invert aim Y", "Mouse up moves the aim point down."),
                CB(mf, "2. Mouse", "Keyboard Override", "Keyboard override", "Pitch, roll and yaw keys or a stick fly manually while held; mouse aim takes over on release."),
                K("Free look", "Hold to look around without moving the aim point."),
                CB(mf, "2. Mouse", "Free Look Release Aims", "Re-aim on free look release", "When you let go of free look, the aim point moves to where you were looking."),
                K("Zoom", "Hold to zoom the view in."),
                CF(mf, "2. Mouse", "Zoom Factor", 1.5f, 8f, 0.5f, 1, "x", "Zoom strength", "How much the zoom key magnifies."));
            Add("Throttle", "Jets and helicopters",
                CB(mf, "7. Throttle", "Mouse Wheel Throttle", "Mouse wheel throttle", "The wheel moves the throttle up and down. In auto-hover it sets the climb rate."),
                CF(mf, "7. Throttle", "Step", 1f, 10f, 1f, 0, "%", "Wheel step", "Throttle change per wheel notch."),
                K("Afterburner", "Hold for afterburner."),
                GB("ThrottleUseNegative", true, "Throttle uses negative range", "The lower half of a throttle axis is reverse / below idle."),
                GB("ThrottleUseRelative", false, "Relative throttle", "A throttle axis or key changes the throttle rather than setting it."),
                GB("InvertCollective", false, "Invert collective", "Helicopters: flips the collective axis."));
            Add("View & Camera", "Free look, chase and cockpit views",
                GF("ViewSensitivity", 0.5f, "viewSensitivitySlider", 0f, 1f, 0.05f, 1, "", "View motion sensitivity", "How fast the view turns with the mouse or a hat."),
                GF("ViewSmoothing", 0.5f, "viewSmoothingSlider", 0f, 1f, 0.05f, 1, "", "View smoothing", "Higher is smoother but slower to follow."),
                GB("ViewInvertPitch", false, "Invert view pitch", "Mouse up looks down in free view."),
                CF(mf, "3. Camera", "Distance", 0.5f, 2f, 0.05f, 2, "x", "Chase camera distance", "How far behind the aircraft the chase camera sits."),
                CF(mf, "3. Camera", "Height", 0f, 0.6f, 0.01f, 2, "", "Chase camera height", "How high above the aircraft the chase camera sits."),
                CB(mf, "3. Camera", "Cockpit Mouse Aim", "Mouse aim in cockpit", "Use mouse aim in cockpit view too."));
            Add("Virtual Joystick", "The game's own mouse flying, used when NOWT mouse aim is off",
                GB("VirtualJoystickEnabled", false, "Use virtual joystick", "The mouse moves a virtual stick instead of an aim point."),
                GB("VirtualJoystickInvertPitch", false, "Invert pitch", "Mouse up pitches down."),
                GF("VirtualJoystickSensitivity", 0.25f, "sensitivitySlider", 0f, 1f, 0.05f, 2, "", "Sensitivity", "How far the stick moves per mouse movement."),
                GF("VirtualJoystickCentering", 0f, "centeringSlider", 0f, 1f, 0.05f, 1, "", "Centering force", "How fast the stick returns to centre on its own."));
            Add("HUD Layout", "Size and width of the NOWT HUD on any screen shape",
                CF(NowtCfg.Core, "2. HUD Layout", "HUD Scale", HudLayoutMath.MinHudScale, HudLayoutMath.MaxHudScale, 0.05f, 2, "x", "HUD scale", "Size of the NOWT HUD. 1 = as designed."),
                CB(NowtCfg.Core, "2. HUD Layout", "Limit HUD Width", "Limit HUD width", "Ultrawide: keep the HUD in a centred area instead of spreading to the screen edges."),
                CF(NowtCfg.Core, "2. HUD Layout", "Max HUD Aspect", HudLayoutMath.RefAspect, 4f, 0.05f, 2, ":1", "Max HUD width", "Widest HUD shape when the width is limited: 1.78 = 16:9, 2.39 = 21:9, 3.56 = 32:9."));
            Add("Menus & Input", "Menus, pads and button timing",
                GB("ControllerMenuNavigation", true, "Controller menu navigation", "Move through menus with a pad or stick."),
                GB("MenuWeaponSafety", true, "Weapon safety in menus", "Weapons can't fire while a menu is open."),
                CB(NowtCfg.Tweaks, "1. General", "Esc Closes Menus", "Esc goes back", "Esc closes the top menu or goes back one step."),
                GF("ClickDelay", 0.1f, "clickDelaySlider", 0f, 0.5f, 0.01f, 2, "s", "Button click delay", "Longest press that still counts as a click."),
                GF("PressDelay", 0.2f, "pressDelaySlider", 0f, 1f, 0.01f, 2, "s", "Button hold delay", "How long a press must last to count as a hold."));

            string[] trackers = Enum.GetNames(typeof(HeadTrackerType));
            TMP_Dropdown dd = cm != null ? Traverse.Create(cm).Field("selectedHeadTracker").GetValue<TMP_Dropdown>() : null;
            if (dd != null && dd.options.Count > 0) trackers = dd.options.Select(o => o.text).ToArray();
            Add("Head Tracking", "TrackIR and OpenTrack",
                GB("UseTrackIR", false, "Use head tracker", "Move the cockpit view with your head."),
                new PrefOpt { Key = "HeadTrackerType", Def = 0, Label = "Tracker", Desc = "Which head tracker to read.", Kind = Kind.Select, Options = trackers });
            if (groupIndex >= groups.Count) groupIndex = 0;
        }

        // ---------- state ----------

        private enum Page { Controls, Bindings }

        public static bool IsOpen => root != null && root.activeSelf;
        private static GameObject root;
        private static bool failed, suspended, confirmDiscard;
        private static Page page;
        private static SettingsMenu host;
        private static bool hadHost;
        private static readonly List<(SettingsMenuButton btn, string label, bool controls)> hostTabs = new List<(SettingsMenuButton, string, bool)>();
        private static SettingsMenuButton pendingTab;
        private static SettingsMenu pendingTabHost;
        private static int pendingTabFrame;
        private static string status = "";
        private static float statusUntil;

        private static int bindGroup;
        private static string query = "";
        private static BindRow selected;
        private static Opt listeningOpt;
        private static (BindRow row, int slot) listeningBind = (null, -1);
        private static bool layoutDirty, tabsStale = true;

        public static bool Dirty => staged.Count > 0 || BindModel.Dirty;

        /// <summary>Open in place of the game's Controls tab of this settings menu.</summary>
        public static void Open(SettingsMenu settings)
        {
            try
            {
                BindFixer.Restore(); // show and save the game's real binds, never the ones freed for flying
                host = settings;
                hadHost = settings != null;
                hostTabs.Clear();
                GameObject controlsPrefab = null;
                if (settings != null)
                {
                    foreach (SettingsMenuButton b in settings.GetComponentsInChildren<SettingsMenuButton>(true))
                    {
                        if (b == null || b.MenuPrefab == null) continue;
                        bool ctl = b.MenuPrefab.GetComponentInChildren<ControlsMenu>(true) != null;
                        if (ctl) controlsPrefab = b.MenuPrefab;
                        hostTabs.Add((b, TabName(b.MenuPrefab), ctl));
                    }
                    hostTabs.Sort((a, b) => a.btn.transform.GetSiblingIndex().CompareTo(b.btn.transform.GetSiblingIndex()));
                    settings.gameObject.SetActive(false);
                }
                BindModel.Build();
                BuildOptions(controlsPrefab);
                staged.Clear();
                tabsStale = true; // tab buttons belong to this settings menu
                confirmDiscard = false;
                query = "";
                selected = null;
                page = Page.Controls;
                if (root == null) Build();
                if (search != null) search.SetTextWithoutNotify("");
                root.SetActive(true);
                CursorManager.SetFlag(CursorFlags.GameMenu, value: true);
                layoutDirty = true;
                Plugin.Log.LogInfo($"Controls screen opened ({BindModel.Rows.Count} binds, {BindModel.ClashTotal} conflicts).");
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Controls screen failed to open, using the game's: {e}");
                if (root != null) root.SetActive(false);
                if (settings != null) settings.gameObject.SetActive(true);
            }
        }

        private static string TabName(GameObject prefab)
        {
            if (prefab.GetComponentInChildren<GraphicsMenu>(true) != null) return "GRAPHICS";
            if (prefab.GetComponentInChildren<AudioMenu>(true) != null) return "AUDIO";
            if (prefab.GetComponentInChildren<GameplayMenu>(true) != null) return "GAMEPLAY";
            if (prefab.GetComponentInChildren<ControlsMenu>(true) != null) return "CONTROLS";
            if (prefab.GetComponentInChildren<AccessibilityMenu>(true) != null) return "ACCESSIBILITY";
            return prefab.name.Replace("Menu", "").ToUpperInvariant();
        }

        /// <summary>Hide the screen. closeHost: also close the game's settings menu it stood in for.</summary>
        private static void Close(bool closeHost)
        {
            KeyCapture.Cancel();
            if (root != null) root.SetActive(false);
            if (host != null)
            {
                if (closeHost) host.CloseSettingsMenu();
                else host.gameObject.SetActive(true);
            }
            host = null;
            hadHost = false;
        }

        public static bool Usable => !failed && Plugin.Cfg.ControlsScreen.Value;

        // ---------- per frame ----------

        public static void LateUpdate()
        {
            if (pendingTab != null && Time.frameCount > pendingTabFrame)
            {
                SettingsMenuButton b = pendingTab; SettingsMenu m = pendingTabHost;
                pendingTab = null; pendingTabHost = null;
                if (m != null && b != null) { try { m.OpenMenu(b); } catch (Exception e) { Plugin.Log.LogWarning($"Opening settings tab: {e.Message}"); } }
            }
            if (failed || root == null) return;
            try
            {
                if (suspended)
                {
                    if (GameManager.controlMapper != null && GameManager.controlMapper.isOpen) return;
                    suspended = false;
                    root.SetActive(true);
                    BindModel.Refresh();
                    layoutDirty = true;
                }
                if (!root.activeSelf) return;
                if (hadHost && host == null) { BindModel.Discard(); staged.Clear(); Close(false); return; } // its scene went away

                NowtCore.EscOwnedFrame = Time.frameCount;
                bool used = KeyCapture.Tick();
                if (!KeyCapture.Active) { listeningOpt = null; listeningBind = (null, -1); }
                if (!used && Input.GetKeyDown(KeyCode.Escape))
                {
                    if (search != null && search.isFocused) search.DeactivateInputField();
                    else Back();
                    NowtCore.EscOwnedFrame = Time.frameCount;
                }
                if (!root.activeSelf) return;
                if (layoutDirty) { layoutDirty = false; Layout(); }
                Paint();
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Controls screen error, using the game's from now on: {e}");
                try { BindModel.Discard(); Close(false); } catch { /* ignore */ }
            }
        }

        private static void Changed()
        {
            BindModel.ComputeClashes();
            confirmDiscard = false;
            layoutDirty = true;
        }

        private static void Say(string s, float seconds = 3f) { status = s; statusUntil = Time.unscaledTime + seconds; }

        // ---------- actions ----------

        private static void Back()
        {
            KeyCapture.Cancel();
            if (page == Page.Bindings) { SetPage(Page.Controls); return; }
            if (Dirty && !confirmDiscard)
            {
                confirmDiscard = true;
                Say("UNSAVED CHANGES · BACK AGAIN TO DISCARD", 4f);
                return;
            }
            Discard();
            Close(true);
        }

        private static void Apply()
        {
            KeyCapture.Cancel();
            bool prefs = false;
            foreach (var kv in staged)
            {
                kv.Key.Write(kv.Value);
                if (kv.Key is PrefOpt) prefs = true;
            }
            staged.Clear();
            if (prefs)
            {
                PlayerPrefs.Save();
                PlayerSettings.LoadPrefs();
                PlayerSettings.ApplyPrefs();
            }
            BindModel.Apply();
            Changed();
            Say("SAVED");
        }

        private static void Discard()
        {
            staged.Clear();
            BindModel.Discard();
            Changed();
        }

        private static void SetPage(Page p)
        {
            KeyCapture.Cancel();
            page = p;
            confirmDiscard = false;
            layoutDirty = true;
        }

        private static void OpenHostTab(SettingsMenuButton b)
        {
            if (Dirty) Apply();
            SettingsMenu m = host;
            Close(false);
            pendingTab = b; pendingTabHost = m; pendingTabFrame = Time.frameCount; // after the menu's own Start
        }

        private static void OpenDeviceMapper()
        {
            ControlMapper();
        }

        private static void ControlMapper()
        {
            var mapper = GameManager.controlMapper;
            if (mapper == null) { Say("THE GAME'S BINDING EDITOR ISN'T LOADED"); return; }
            if (Dirty) Apply();
            suspended = true;
            root.SetActive(false);
            mapper.Open();
        }

        private static void StageDefault(Group g)
        {
            foreach (Opt o in g.Opts)
            {
                if (o is KeyOpt k) BindModel.ResetRow(k.Row);
                else staged[o] = o.Default;
            }
            Changed();
        }

        private static void ListenOpt(Opt o)
        {
            listeningOpt = o;
            KeyCapture.Begin(o, o.Row.Nowt.Shortcut, () => OverListening(), (k, m) =>
            {
                BindModel.Assign(o.Row, 0, k, m, out string err);
                if (err != null) Say(err.ToUpperInvariant());
                Changed();
            });
        }

        private static void ListenBind(BindRow r, int slot)
        {
            if (r.IsNowt && slot > 0) { Say("NOWT KEYS TAKE ONE KEY"); return; }
            selected = r;
            listeningBind = (r, slot);
            KeyCapture.Begin(r, !r.IsNowt || r.Nowt.Shortcut, () => OverListening(), (k, m) =>
            {
                BindModel.Assign(r, slot, k, m, out string err);
                if (err != null) Say(err.ToUpperInvariant());
                Changed();
            });
            layoutDirty = true;
        }

        private static Hit listenHit;
        private static bool OverListening() => listenHit != null && listenHit.hover;

        // ---------- building ----------

        private static RectTransform shell, controlsPage, bindingsPage, settingsTabs, deviceTabs, tabLine;
        private static TextMeshProUGUI crumb, title, statusText, resetLabel;
        private static Image resetBtn;
        private static Hit resetHit, backHit, applyHit, headBackHit;
        private static Image backBox, applyBox, headBack;
        private static TMP_InputField search;

        private class Tab { public Image bg, bar; public TextMeshProUGUI label; public Hit hit; public bool on; }
        private static readonly List<Tab> tabs = new List<Tab>(), devTabs = new List<Tab>();

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.SettingsScreen", 210);
            Transform t = root.transform;
            var shade = Ui.Rect("Shade", t).gameObject.AddComponent<SideShade>();
            Ui.Fill(shade.rectTransform);
            shade.raycastTarget = true; // the menu underneath doesn't take clicks

            // header
            headBack = MenuKit.Box(t, "HeadBack", 80, 44, 44, 44, MenuKit.Card);
            Chevron(headBack.transform, 22, 22, true, MenuKit.Text, 1f);
            headBackHit = MenuKit.Hit(headBack, Back);
            crumb = MenuKit.Label(t, "Crumb", 13, MenuKit.Sub, 138, 44, 400, 44);
            title = MenuKit.Label(t, "Title", 44, MenuKit.Text, 300, 40, 900, 52);

            tabLine = MenuKit.Box(t, "TabLine", 80, 163, 1760, 1, MenuKit.Line).rectTransform;
            settingsTabs = MenuKit.TL(t, "SettingsTabs", 80, 112, 1760, 52);
            deviceTabs = MenuKit.TL(t, "DeviceTabs", 80, 112, 1760, 52);
            string[] dev = { "KEYBOARD & MOUSE", "JOYSTICK", "GAMEPAD" };
            float dx = 0;
            for (int i = 0; i < dev.Length; i++)
            {
                Tab tb = MakeTab(deviceTabs, dev[i], ref dx);
                int idx = i;
                tb.on = i == 0;
                tb.hit.click = () => { if (idx > 0) OpenDeviceMapper(); };
                devTabs.Add(tb);
            }
            search = MenuKit.Field(deviceTabs, 1400, 6, 360, 40, "Find an action or key");
            var lens = MenuKit.TL(search.transform, "Lens", 12, 12, 16, 16);
            Ui.Label(lens, "o", 18, MenuKit.Sub, TextAlignmentOptions.Center, true).rectTransform.sizeDelta = new Vector2(16, 16);
            search.onValueChanged.AddListener(s => { query = s ?? ""; layoutDirty = true; });

            controlsPage = MenuKit.TL(t, "ControlsPage", 0, 0, 1920, 1080);
            bindingsPage = MenuKit.TL(t, "BindingsPage", 0, 0, 1920, 1080);
            BuildControls(controlsPage);
            BuildBindings(bindingsPage);

            // footer
            resetBtn = MenuKit.Box(t, "Reset", 80, 976, 300, 60, MenuKit.Card);
            resetLabel = MenuKit.Label(resetBtn.transform, "Label", 20, MenuKit.Body, 22, 0, 600, 60);
            resetHit = MenuKit.Hit(resetBtn, () =>
            {
                if (page == Page.Controls) { if (groupIndex < groups.Count) StageDefault(groups[groupIndex]); }
                else { foreach (BindRow r in BindModel.Rows) BindModel.ResetRow(r); BindModel.KeepBoth.Clear(); Changed(); Say("ALL KEYS SET TO DEFAULTS · APPLY TO SAVE"); }
            });
            statusText = MenuKit.Label(t, "Status", 13, MenuKit.Dim, 600, 976, 870, 60, TextAlignmentOptions.MidlineRight);
            backBox = MenuKit.Box(t, "Back", 1480, 976, 150, 60, MenuKit.Card);
            var esc = MenuKit.Box(backBox.transform, "Esc", 26, 21, 32, 18, MenuKit.A(MenuKit.Text, 0.1f));
            MenuKit.Label(esc.transform, "T", 11, MenuKit.Text, 0, 0, 32, 18, TextAlignmentOptions.Center);
            ((TextMeshProUGUI)esc.transform.GetChild(0).GetComponent<TextMeshProUGUI>()).text = "ESC";
            MenuKit.Label(backBox.transform, "Label", 20, MenuKit.Text, 68, 0, 80, 60).text = Spaced("BACK", 0.1f);
            backHit = MenuKit.Hit(backBox, Back);
            applyBox = MenuKit.Box(t, "Apply", 1640, 976, 200, 60, MenuKit.Amber);
            MenuKit.Label(applyBox.transform, "Label", 26, MenuKit.Ink, 22, 0, 140, 60).text = Spaced("APPLY", 0.14f);
            Chevron(applyBox.transform, 170, 30, false, MenuKit.Ink, 1.6f);
            applyHit = MenuKit.Hit(applyBox, Apply);

            root.SetActive(false);
            Plugin.Log.LogInfo("Controls screen built.");
        }

        private static Tab MakeTab(Transform parent, string label, ref float x)
        {
            var tb = new Tab();
            var probe = Ui.Label(parent, "probe", 22, MenuKit.Text, TextAlignmentOptions.MidlineLeft, true);
            float w = probe.GetPreferredValues(Spaced(label, 0.1f)).x + 52;
            UnityEngine.Object.Destroy(probe.gameObject);
            tb.bg = MenuKit.Box(parent, "Tab", x, 0, w, 52, Color.clear);
            tb.label = MenuKit.Label(tb.bg.transform, "Label", 22, MenuKit.Sub, 0, 0, w, 52, TextAlignmentOptions.Center);
            tb.label.text = Spaced(label, 0.1f);
            tb.bar = MenuKit.Box(tb.bg.transform, "Bar", 0, 49, w, 3, Color.clear);
            tb.hit = MenuKit.Hit(tb.bg, null);
            x += w + 4;
            return tb;
        }

        private static void PaintTab(Tab tb)
        {
            bool hot = tb.on || tb.hit.hover;
            tb.bg.color = tb.on ? MenuKit.A(MenuKit.Amber, 0.10f) : tb.hit.hover ? MenuKit.A(MenuKit.Text, 0.05f) : Color.clear;
            tb.label.color = hot ? MenuKit.Text : MenuKit.Sub;
            tb.bar.color = tb.on ? MenuKit.Amber : Color.clear;
        }

        private static string Spaced(string s, float em) => $"<cspace={em}em>{s}</cspace>";

        /// <summary>A chevron (two bars) centred at (cx, cy) in the parent's top-left space, 6x12 at scale 1.</summary>
        private static void Chevron(Transform parent, float cx, float cy, bool left, Color c, float scale)
        {
            RectTransform box = MenuKit.TL(parent, "Chevron", cx - 8 * scale, cy - 8 * scale, 16 * scale, 16 * scale);
            for (int i = 0; i < 2; i++)
            {
                Image bar = Ui.Image(box, "bar", c);
                bar.raycastTarget = false;
                RectTransform rt = bar.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(8.5f * scale, 2.4f * scale);
                bool top = i == 0;
                rt.anchoredPosition = new Vector2(0, (top ? 3f : -3f) * scale);
                float ang = (left == top) ? 45f : -45f;
                rt.localRotation = Quaternion.Euler(0, 0, ang);
            }
        }

        private static void SetChevronColor(Transform parent, Color c)
        {
            foreach (Transform ch in parent)
                if (ch.name == "Chevron") foreach (Image i in ch.GetComponentsInChildren<Image>()) i.color = c;
        }

        // ----- Controls page -----

        private class GroupBtn { public Image bg, bar, warn; public TextMeshProUGUI label, count, warnText; public Hit hit; }
        private class OptRow
        {
            public RectTransform rt;
            public TextMeshProUGUI label, desc, state, value, keyText, selText, chipText;
            public Image chip, line, track, knob, sFill, sThumb, keyBg, selPrev, selNext, selMid;
            public RectTransform toggle, slider, key, select, sTrack;
            public Hit toggleHit, sliderHit, keyHit, prevHit, nextHit;
            public GameObject keyFrame;
            public Opt opt;
        }
        private class KeyRef { public Image bg; public TextMeshProUGUI key, action; public Hit hit; public BindRow row; public GameObject frame; }

        private static readonly List<GroupBtn> optGroupBtns = new List<GroupBtn>();
        private static readonly List<OptRow> optRows = new List<OptRow>();
        private static readonly List<KeyRef> keyRefs = new List<KeyRef>();
        private static RectTransform optPanel, optRowsRoot, keyPanel, editBinds;
        private static TextMeshProUGUI optTitle, optNote, editBindsDesc;
        private static Image editBindsBg;
        private static Hit editBindsHit;

        private static void BuildControls(Transform t)
        {
            for (int i = 0; i < 8; i++) optGroupBtns.Add(MakeGroupBtn(t, i, 52, 56));
            editBindsBg = MenuKit.Box(t, "EditBinds", 80, 0, 300, 52, MenuKit.A(MenuKit.Blue, 0.16f));
            editBinds = editBindsBg.rectTransform;
            MenuKit.Label(editBinds, "Label", 21, MenuKit.Text, 20, 0, 240, 52).text = Spaced("Edit Key Bindings", 0.04f);
            Chevron(editBinds, 280, 26, false, MenuKit.Blue, 1f);
            editBindsHit = MenuKit.Hit(editBindsBg, () => SetPage(Page.Bindings));
            editBindsDesc = MenuKit.Para(t, "EditBindsDesc", 15, MenuKit.Sub, 100, 0, 276, 60);
            editBindsDesc.text = "Every key and mouse button, the game's and NOWT's, with conflicts flagged.";

            optPanel = MenuKit.Box(t, "OptPanel", 404, 196, 900, 400, MenuKit.Panel).rectTransform;
            optTitle = MenuKit.Label(optPanel, "Title", 28, MenuKit.Text, 22, 0, 420, 64);
            optNote = MenuKit.Label(optPanel, "Note", 16, MenuKit.Sub, 440, 0, 438, 64, TextAlignmentOptions.MidlineRight, false);
            MenuKit.Box(optPanel, "Rule", 0, 62, 900, 2, MenuKit.Amber);
            optRowsRoot = MenuKit.TL(optPanel, "Rows", 0, 64, 900, 600);
            for (int i = 0; i < 10; i++) optRows.Add(MakeOptRow(optRowsRoot));

            keyPanel = MenuKit.Box(t, "KeyPanel", 1328, 196, 512, 470, MenuKit.Panel).rectTransform;
            MenuKit.Box(keyPanel, "Bar", 0, 0, 4, 48, MenuKit.Blue);
            MenuKit.Box(keyPanel, "Rule", 0, 46, 512, 2, MenuKit.Blue);
            MenuKit.Label(keyPanel, "Title", 20, MenuKit.Text, 14, 0, 200, 48).text = Spaced("IN FLIGHT", 0.1f);
            MenuKit.Label(keyPanel, "Hint", 11, MenuKit.Sub, 200, 0, 296, 48, TextAlignmentOptions.MidlineRight).text = "CLICK A KEY TO REBIND";
            for (int i = 0; i < 12; i++)
            {
                var k = new KeyRef();
                k.bg = MenuKit.Box(keyPanel, "Key", 0, 0, 40, 28, MenuKit.KeyBg);
                k.key = MenuKit.Label(k.bg.transform, "Text", 12, MenuKit.Text, 0, 0, 40, 28, TextAlignmentOptions.Center);
                MenuKit.Box(k.bg.transform, "Edge", 0, 26, 400, 2, MenuKit.KeyEdge).rectTransform.anchorMax = new Vector2(1, 1);
                k.frame = MenuKit.Frame(k.bg.transform, MenuKit.Amber);
                k.action = MenuKit.Label(keyPanel, "Action", 19, MenuKit.Text, 158, 0, 340, 40, TextAlignmentOptions.MidlineLeft, false);
                KeyRef kk = k;
                k.hit = MenuKit.Hit(k.bg, () => { if (kk.row != null) { listenHit = kk.hit; ListenBind(kk.row, 0); } });
                keyRefs.Add(k);
            }
        }

        private static GroupBtn MakeGroupBtn(Transform t, int i, float h, float pitch)
        {
            var g = new GroupBtn();
            g.bg = MenuKit.Box(t, "Group", 80, 196 + i * pitch, 300, h, MenuKit.Card);
            g.bar = MenuKit.Box(g.bg.transform, "Bar", 0, 0, 4, h, Color.clear);
            g.label = MenuKit.Label(g.bg.transform, "Label", 21, MenuKit.Body, 20, 0, 220, h);
            g.count = MenuKit.Label(g.bg.transform, "Count", 11, MenuKit.Dim, 250, 0, 36, h, TextAlignmentOptions.MidlineRight);
            g.warn = MenuKit.Box(g.bg.transform, "Warn", 220, (h - 18) / 2, 28, 18, MenuKit.Orange);
            g.warnText = MenuKit.Label(g.warn.transform, "N", 11, MenuKit.Ink, 0, 0, 28, 18, TextAlignmentOptions.Center);
            g.warn.gameObject.SetActive(false);
            g.hit = MenuKit.Hit(g.bg, null);
            return g;
        }

        private static OptRow MakeOptRow(Transform parent)
        {
            var r = new OptRow();
            r.rt = MenuKit.TL(parent, "Row", 0, 0, 900, 66);
            r.label = MenuKit.Label(r.rt, "Label", 21, MenuKit.Text, 22, 9, 532, 26);
            r.chip = MenuKit.Box(r.rt, "Chip", 0, 14, 44, 16, MenuKit.A(MenuKit.Amber, 0.16f));
            r.chipText = MenuKit.Label(r.chip.transform, "T", 10, MenuKit.Amber, 0, 0, 44, 16, TextAlignmentOptions.Center);
            r.chipText.text = Spaced("NOWT", 0.08f);
            r.desc = MenuKit.Para(r.rt, "Desc", 15, MenuKit.Sub, 22, 37, 532, 40);
            r.line = MenuKit.Box(r.rt, "Line", 0, 65, 900, 1, MenuKit.LineFaint);

            // toggle
            r.toggle = MenuKit.TL(r.rt, "Toggle", 768, 11, 110, 44);
            Image th = Ui.Image(r.toggle, "Hit", Color.clear); Ui.Fill(th.rectTransform);
            r.toggleHit = MenuKit.Hit(th, () => { if (r.opt != null) { staged[r.opt] = !(bool)Value(r.opt); Changed(); } });
            r.state = MenuKit.Label(r.toggle, "State", 13, MenuKit.Dim, 0, 0, 46, 44, TextAlignmentOptions.MidlineRight);
            r.track = MenuKit.Box(r.toggle, "Track", 58, 10, 52, 24, MenuKit.Line);
            r.knob = MenuKit.Box(r.track.transform, "Knob", 3, 3, 22, 18, MenuKit.Dim);

            // slider
            r.slider = MenuKit.TL(r.rt, "Slider", 578, 0, 300, 24);
            Image sh = MenuKit.Box(r.slider, "Hit", 0, 0, 226, 24, Color.clear);
            r.sTrack = sh.rectTransform;
            MenuKit.Box(r.slider, "Track", 0, 9, 226, 6, MenuKit.Line);
            r.sFill = MenuKit.Box(r.slider, "Fill", 0, 9, 0, 6, MenuKit.Blue);
            r.sThumb = MenuKit.Box(r.slider, "Thumb", 0, 2, 12, 20, MenuKit.Amber);
            r.value = MenuKit.Label(r.slider, "Value", 18, MenuKit.Text, 240, 0, 60, 24, TextAlignmentOptions.MidlineRight);
            r.sliderHit = MenuKit.Hit(sh, null);
            r.sliderHit.drag = e => SlideTo(r, e);

            // key
            r.keyBg = MenuKit.Box(r.rt, "Key", 0, 0, 64, 40, MenuKit.KeyBg);
            r.key = r.keyBg.rectTransform;
            r.keyText = MenuKit.Label(r.key, "Text", 15, MenuKit.Text, 0, 0, 64, 40, TextAlignmentOptions.Center);
            var edge = MenuKit.Box(r.key, "Edge", 0, 37, 64, 3, MenuKit.KeyEdge).rectTransform; edge.anchorMax = new Vector2(1, 1); edge.sizeDelta = new Vector2(0, 3);
            r.keyFrame = MenuKit.Frame(r.key, MenuKit.Amber);
            r.keyHit = MenuKit.Hit(r.keyBg, () => { if (r.opt != null) { listenHit = r.keyHit; ListenOpt(r.opt); } });

            // select
            r.select = MenuKit.TL(r.rt, "Select", 578, 0, 300, 44);
            r.selPrev = MenuKit.Box(r.select, "Prev", 0, 0, 40, 44, MenuKit.Card);
            Chevron(r.selPrev.transform, 20, 22, true, MenuKit.Amber, 0.8f);
            r.selMid = MenuKit.Box(r.select, "Mid", 44, 0, 212, 44, MenuKit.CardStrong);
            r.selText = MenuKit.Label(r.selMid.transform, "Text", 20, MenuKit.Text, 0, 0, 212, 44, TextAlignmentOptions.Center);
            r.selNext = MenuKit.Box(r.select, "Next", 260, 0, 40, 44, MenuKit.Card);
            Chevron(r.selNext.transform, 20, 22, false, MenuKit.Amber, 0.8f);
            r.prevHit = MenuKit.Hit(r.selPrev, () => Cycle(r, -1));
            r.nextHit = MenuKit.Hit(r.selNext, () => Cycle(r, 1));
            MenuKit.Hit(r.selMid, () => Cycle(r, 1));
            return r;
        }

        private static void SlideTo(OptRow r, PointerEventData e)
        {
            Opt o = r.opt;
            if (o == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(r.sTrack, e.position, e.pressEventCamera, out Vector2 p)) return;
            Rect rect = r.sTrack.rect;
            float f = Mathf.Clamp01((p.x - rect.xMin) / rect.width);
            float v = Mathf.Lerp(o.Min, o.Max, f);
            if (o.Step > 0) v = Mathf.Round(v / o.Step) * o.Step;
            v = Mathf.Clamp(v, o.Min, o.Max);
            v = (float)Math.Round(v, 4);
            staged[o] = v;
            confirmDiscard = false;
        }

        private static void Cycle(OptRow r, int d)
        {
            Opt o = r.opt;
            if (o == null || o.Options == null || o.Options.Length == 0) return;
            int v = ((int)Value(o) + d + o.Options.Length) % o.Options.Length;
            staged[o] = v;
            Changed();
        }

        // ----- Bindings page -----

        private class BindRowUi
        {
            public RectTransform rt;
            public Image bg, bar, holdChip, nowtChip;
            public TextMeshProUGUI label, cat, warn;
            public Hit hit;
            public BindRow row;
            public SlotUi[] slots = new SlotUi[2];
        }
        private class SlotUi { public Image bg, edge; public TextMeshProUGUI text, flag; public GameObject frame; public Hit hit; }

        private static readonly List<GroupBtn> bindGroupBtns = new List<GroupBtn>();
        private static readonly List<BindRowUi> bindRows = new List<BindRowUi>();
        private static RectTransform bindContent, detail;
        private static ScrollRect bindScroll;
        private static TextMeshProUGUI listTitle, listNote, emptyText;
        // detail
        private static TextMeshProUGUI dTitle, dCat, dNote, dListen1, dListen2, dConflict;
        private static Image dListen, dConflictBox, dUnbind, dKeep, dClear, dDefault;
        private static TextMeshProUGUI dUnbindText, dDefaultText;
        private static readonly Image[] dCaps = new Image[2];
        private static readonly TextMeshProUGUI[] dCapText = new TextMeshProUGUI[2], dCapName = new TextMeshProUGUI[2];
        private static RectTransform dCapsRow, dButtons;

        private static void BuildBindings(Transform t)
        {
            for (int i = 0; i < BindModel.Groups.Length; i++) bindGroupBtns.Add(MakeGroupBtn(t, i, 48, 52));

            RectTransform panel = MenuKit.Box(t, "List", 404, 196, 960, 752, MenuKit.Panel).rectTransform;
            listTitle = MenuKit.Label(panel, "Title", 28, MenuKit.Text, 22, 0, 500, 60);
            listNote = MenuKit.Label(panel, "Note", 16, MenuKit.Sub, 520, 0, 418, 60, TextAlignmentOptions.MidlineRight, false);
            MenuKit.Box(panel, "Rule", 0, 58, 960, 2, MenuKit.Amber);
            MenuKit.Label(panel, "ColA", 10, MenuKit.Sub, 22, 60, 300, 32).text = Spaced("ACTION", 0.1f);
            MenuKit.Label(panel, "ColB", 10, MenuKit.Sub, 546, 60, 190, 32).text = Spaced("PRIMARY", 0.1f);
            MenuKit.Label(panel, "ColC", 10, MenuKit.Sub, 748, 60, 190, 32).text = Spaced("SECONDARY", 0.1f);
            MenuKit.Box(panel, "Rule2", 0, 91, 960, 1, MenuKit.A(MenuKit.Text, 0.12f));

            Image vp = MenuKit.Box(panel, "Viewport", 0, 92, 960, 660, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            bindContent = MenuKit.TL(vp.transform, "Content", 0, 0, 960, 660);
            bindScroll = vp.gameObject.AddComponent<ScrollRect>();
            bindScroll.content = bindContent;
            bindScroll.viewport = vp.rectTransform;
            bindScroll.horizontal = false;
            bindScroll.movementType = ScrollRect.MovementType.Clamped;
            bindScroll.scrollSensitivity = 46f;
            emptyText = MenuKit.Label(bindContent, "Empty", 20, MenuKit.Sub, 22, 30, 900, 40, TextAlignmentOptions.MidlineLeft, false);

            // detail
            detail = MenuKit.Box(t, "Detail", 1388, 196, 452, 500, MenuKit.Panel).rectTransform;
            MenuKit.Box(detail, "Bar", 0, 0, 4, 60, MenuKit.Blue);
            MenuKit.Box(detail, "Rule", 0, 58, 452, 2, MenuKit.Blue);
            dTitle = MenuKit.Label(detail, "Title", 26, MenuKit.Text, 14, 0, 300, 60);
            dCat = MenuKit.Label(detail, "Cat", 11, MenuKit.Sub, 300, 0, 136, 60, TextAlignmentOptions.MidlineRight);
            dNote = MenuKit.Para(detail, "Note", 17, MenuKit.Body, 18, 74, 416, 80);

            dListen = MenuKit.Box(detail, "Listen", 18, 0, 416, 120, MenuKit.A(MenuKit.Amber, 0.12f));
            MenuKit.Frame(dListen.transform, MenuKit.Amber);
            MenuKit.Label(dListen.transform, "Big", 34, MenuKit.Amber, 0, 18, 416, 40, TextAlignmentOptions.Center).text = Spaced("PRESS A KEY", 0.1f);
            dListen1 = MenuKit.Label(dListen.transform, "L1", 17, MenuKit.Body, 0, 60, 416, 22, TextAlignmentOptions.Center, false);
            dListen2 = MenuKit.Label(dListen.transform, "L2", 11, MenuKit.Sub, 0, 88, 416, 18, TextAlignmentOptions.Center);
            dListen2.text = "ESC CANCELS";

            dCapsRow = MenuKit.TL(detail, "Caps", 18, 0, 416, 76);
            for (int i = 0; i < 2; i++)
            {
                dCapName[i] = MenuKit.Label(dCapsRow, "Name", 10, MenuKit.Sub, i * 213, 0, 203, 16);
                dCapName[i].text = Spaced(i == 0 ? "PRIMARY" : "SECONDARY", 0.1f);
                dCaps[i] = MenuKit.Box(dCapsRow, "Cap", i * 213, 20, 203, 56, MenuKit.KeyBg);
                MenuKit.Box(dCaps[i].transform, "Edge", 0, 52, 203, 4, MenuKit.KeyEdge);
                dCapText[i] = MenuKit.Label(dCaps[i].transform, "Text", 20, MenuKit.Text, 0, 0, 203, 52, TextAlignmentOptions.Center);
            }

            dConflictBox = MenuKit.Box(detail, "Conflict", 18, 0, 416, 140, MenuKit.A(MenuKit.Orange, 0.12f));
            MenuKit.Frame(dConflictBox.transform, MenuKit.A(MenuKit.Orange, 0.6f), 1f);
            MenuKit.Label(dConflictBox.transform, "Head", 11, MenuKit.Orange, 14, 10, 300, 16).text = Spaced("KEY CONFLICT", 0.1f);
            dConflict = MenuKit.Para(dConflictBox.transform, "Text", 18, MenuKit.Text, 14, 30, 388, 60);
            dUnbind = MenuKit.Box(dConflictBox.transform, "Unbind", 14, 0, 250, 44, MenuKit.Orange);
            dUnbindText = MenuKit.Label(dUnbind.transform, "T", 18, MenuKit.Ink, 12, 0, 230, 44);
            dKeep = MenuKit.Box(dConflictBox.transform, "Keep", 272, 0, 130, 44, MenuKit.KeyBg);
            MenuKit.Label(dKeep.transform, "T", 18, MenuKit.Text, 0, 0, 130, 44, TextAlignmentOptions.Center).text = "Keep both";
            MenuKit.Hit(dUnbind, UnbindOther);
            MenuKit.Hit(dKeep, KeepBoth);

            dButtons = MenuKit.TL(detail, "Buttons", 18, 0, 416, 44);
            dClear = MenuKit.Box(dButtons, "Clear", 0, 0, 204, 44, MenuKit.A(MenuKit.Text, 0.06f));
            MenuKit.Label(dClear.transform, "T", 18, MenuKit.Body, 14, 0, 180, 44).text = "Clear keys";
            dDefault = MenuKit.Box(dButtons, "Default", 212, 0, 204, 44, MenuKit.A(MenuKit.Text, 0.06f));
            MenuKit.Label(dDefault.transform, "T", 18, MenuKit.Body, 14, 0, 80, 44).text = "Default";
            dDefaultText = MenuKit.Label(dDefault.transform, "V", 12, MenuKit.Sub, 80, 0, 112, 44, TextAlignmentOptions.MidlineRight);
            MenuKit.Hit(dClear, () => { if (selected != null) { KeyCapture.Cancel(); BindModel.Clear(selected); Changed(); } });
            MenuKit.Hit(dDefault, () => { if (selected != null) { KeyCapture.Cancel(); BindModel.ResetRow(selected); Changed(); } });
        }

        private static BindRowUi MakeBindRow()
        {
            var u = new BindRowUi();
            u.bg = MenuKit.Box(bindContent, "Row", 0, 0, 960, 46, Color.clear);
            u.rt = u.bg.rectTransform;
            u.bar = MenuKit.Box(u.rt, "Bar", 0, 0, 4, 46, Color.clear);
            u.bar.rectTransform.anchorMin = new Vector2(0, 0); u.bar.rectTransform.anchorMax = new Vector2(0, 1);
            u.bar.rectTransform.offsetMin = new Vector2(0, 0); u.bar.rectTransform.offsetMax = new Vector2(4, 0);
            u.hit = MenuKit.Hit(u.bg, () => { KeyCapture.Cancel(); selected = u.row; layoutDirty = true; });
            u.label = MenuKit.Label(u.rt, "Label", 20, MenuKit.Text, 22, 4, 400, 38);
            u.holdChip = MenuKit.Box(u.rt, "Hold", 0, 15, 40, 16, MenuKit.A(MenuKit.Text, 0.1f));
            MenuKit.Label(u.holdChip.transform, "T", 10, MenuKit.Sub, 0, 0, 40, 16, TextAlignmentOptions.Center).text = Spaced("HOLD", 0.08f);
            u.nowtChip = MenuKit.Box(u.rt, "Nowt", 0, 15, 44, 16, MenuKit.A(MenuKit.Amber, 0.16f));
            MenuKit.Label(u.nowtChip.transform, "T", 10, MenuKit.Amber, 0, 0, 44, 16, TextAlignmentOptions.Center).text = Spaced("NOWT", 0.08f);
            u.cat = MenuKit.Label(u.rt, "Cat", 10, MenuKit.Dim, 0, 4, 200, 38);
            u.warn = MenuKit.Label(u.rt, "Warn", 15, MenuKit.Orange, 22, 36, 510, 20, TextAlignmentOptions.MidlineLeft, false);
            for (int i = 0; i < 2; i++)
            {
                var s = new SlotUi();
                s.bg = MenuKit.Box(u.rt, "Slot", i == 0 ? 546 : 748, 5, 190, 36, MenuKit.KeyBg);
                s.edge = MenuKit.Box(s.bg.transform, "Edge", 0, 33, 190, 3, MenuKit.KeyEdge);
                s.text = MenuKit.Label(s.bg.transform, "Text", 14, MenuKit.Text, 12, 0, 150, 36);
                s.flag = MenuKit.Label(s.bg.transform, "Flag", 15, MenuKit.Orange, 160, 0, 20, 36, TextAlignmentOptions.MidlineRight);
                s.frame = MenuKit.Frame(s.bg.transform, MenuKit.Amber);
                int slot = i;
                SlotUi ss = s;
                s.hit = MenuKit.Hit(s.bg, () => { if (u.row != null) { listenHit = ss.hit; ListenBind(u.row, slot); } });
                u.slots[i] = s;
            }
            bindRows.Add(u);
            return u;
        }

        private static void UnbindOther()
        {
            if (selected == null) return;
            foreach (BindSlot s in selected.Slots)
            {
                List<BindRow> c = BindModel.Clashes(selected, s);
                if (c.Count == 0) continue;
                BindRow other = c[0];
                BindSlot os = other.Slots.FirstOrDefault(x => x.Id == s.Id);
                if (os != null) BindModel.ClearSlot(other, os);
                Changed();
                return;
            }
        }

        private static void KeepBoth()
        {
            if (selected == null) return;
            foreach (BindSlot s in selected.Slots)
                foreach (BindRow o in BindModel.Clashes(selected, s))
                    BindModel.KeepBoth.Add(BindModel.PairKey(selected, o, s.Id));
            Changed();
        }

        // ---------- layout (on change) ----------

        private static List<BindRow> shownRows = new List<BindRow>();

        private static void Layout()
        {
            bool ctl = page == Page.Controls;
            controlsPage.gameObject.SetActive(ctl);
            bindingsPage.gameObject.SetActive(!ctl);
            settingsTabs.gameObject.SetActive(ctl);
            deviceTabs.gameObject.SetActive(!ctl);
            crumb.text = Spaced(ctl ? "MENU  /" : "SETTINGS  /  CONTROLS  /", 0.14f);
            title.text = Spaced(ctl ? "SETTINGS" : "KEY BINDINGS", 0.04f);
            float cw = crumb.GetPreferredValues(crumb.text).x;
            MenuKit.Move(crumb.rectTransform, 138, 44, cw + 4, 44);
            MenuKit.Move(title.rectTransform, 138 + cw + 14, 40, 900, 52);

            if (ctl) LayoutControls(); else LayoutBindings();
        }

        private static void LayoutSettingsTabs()
        {
            if (!tabsStale) return;
            tabsStale = false;
            foreach (Tab tb in tabs) UnityEngine.Object.Destroy(tb.bg.gameObject);
            tabs.Clear();
            float x = 0;
            var list = hostTabs.Count > 0 ? hostTabs : new List<(SettingsMenuButton, string, bool)> { (null, "CONTROLS", true) };
            foreach (var ht in list)
            {
                Tab tb = MakeTab(settingsTabs, ht.Item2, ref x);
                tb.on = ht.Item3;
                SettingsMenuButton b = ht.Item1;
                bool isCtl = ht.Item3;
                tb.hit.click = () => { if (!isCtl && b != null) OpenHostTab(b); };
                tabs.Add(tb);
            }
        }

        private static void LayoutControls()
        {
            LayoutSettingsTabs();
            // groups
            float y = 196;
            for (int i = 0; i < optGroupBtns.Count; i++)
            {
                GroupBtn g = optGroupBtns[i];
                bool on = i < groups.Count;
                g.bg.gameObject.SetActive(on);
                if (!on) continue;
                g.label.text = Spaced(groups[i].Label, 0.04f);
                g.count.text = groups[i].Opts.Count.ToString();
                int idx = i;
                g.hit.click = () => { KeyCapture.Cancel(); groupIndex = idx; layoutDirty = true; };
                MenuKit.Move(g.bg.rectTransform, 80, y, 300, 52);
                y += 56;
            }
            MenuKit.Move(editBinds, 80, y + 16, 300, 52);
            MenuKit.Move(editBindsDesc.rectTransform, 100, y + 74, 276, 60);

            // options
            Group grp = groups.Count > 0 ? groups[Mathf.Clamp(groupIndex, 0, groups.Count - 1)] : null;
            optTitle.text = Spaced(grp?.Label.ToUpperInvariant() ?? "CONTROLS", 0.08f);
            optNote.text = grp?.Note ?? "";
            float ry = 0;
            for (int i = 0; i < optRows.Count; i++)
            {
                OptRow r = optRows[i];
                Opt o = grp != null && i < grp.Opts.Count ? grp.Opts[i] : null;
                r.opt = o;
                r.rt.gameObject.SetActive(o != null);
                if (o == null) continue;
                r.label.text = o.Label;
                float lw = r.label.GetPreferredValues(o.Label).x;
                r.label.rectTransform.sizeDelta = new Vector2(Mathf.Min(lw + 4, 470), 26);
                r.chip.gameObject.SetActive(o.Nowt);
                r.chip.rectTransform.anchoredPosition = new Vector2(22 + Mathf.Min(lw + 4, 470) + 8, -14);
                r.desc.text = o.Desc;
                float dh = MenuKit.Height(r.desc, o.Desc, 532);
                float h = Mathf.Max(66, 9 + 26 + 2 + dh + 10);
                r.desc.rectTransform.sizeDelta = new Vector2(532, dh + 4);
                MenuKit.Move(r.rt, 0, ry, 900, h);
                MenuKit.Move(r.line.rectTransform, 0, h - 1, 900, 1);
                r.toggle.gameObject.SetActive(o.Kind == Kind.Toggle);
                r.slider.gameObject.SetActive(o.Kind == Kind.Slider);
                r.key.gameObject.SetActive(o.Kind == Kind.Key);
                r.select.gameObject.SetActive(o.Kind == Kind.Select);
                MenuKit.Move(r.toggle, 768, (h - 44) / 2, 110, 44);
                MenuKit.Move(r.slider, 578, (h - 24) / 2, 300, 24);
                MenuKit.Move(r.select, 578, (h - 44) / 2, 300, 44);
                r.key.anchoredPosition = new Vector2(r.key.anchoredPosition.x, -(h - 40) / 2);
                ry += h;
            }
            optRowsRoot.sizeDelta = new Vector2(900, ry);
            optPanel.sizeDelta = new Vector2(900, 64 + ry + 8);

            // in-flight keys
            List<BindRow> nk = BindModel.Rows.Where(r => r.IsNowt).ToList();
            float ky = 52;
            for (int i = 0; i < keyRefs.Count; i++)
            {
                KeyRef k = keyRefs[i];
                bool wheel = i == nk.Count && MouseWheelThrottle();
                bool on = i < nk.Count || wheel;
                k.bg.gameObject.SetActive(on);
                k.action.gameObject.SetActive(on);
                if (!on) { k.row = null; continue; }
                k.row = i < nk.Count ? nk[i] : null;
                k.action.text = wheel ? "Throttle" : k.row.Label + (k.row.Hold ? " (hold)" : "");
                MenuKit.Move(k.action.rectTransform, 158, ky, 340, 40);
                k.bg.rectTransform.anchoredPosition = new Vector2(0, -(ky + 6));
                ky += 40;
            }
            keyPanel.sizeDelta = new Vector2(512, ky + 10);
        }

        private static bool MouseWheelThrottle()
        {
            ConfigEntryBase e = NowtCfg.Find(NowtCfg.MouseFlight, "7. Throttle", "Mouse Wheel Throttle");
            return e != null && e.BoxedValue is bool b && b;
        }

        private static void LayoutBindings()
        {
            string q = query.Trim().ToUpperInvariant();
            // groups
            for (int i = 0; i < bindGroupBtns.Count; i++)
            {
                GroupBtn g = bindGroupBtns[i];
                string name = BindModel.Groups[i];
                List<BindRow> rows = BindModel.Rows.Where(r => r.Group == name).ToList();
                g.bg.gameObject.SetActive(rows.Count > 0);
                g.label.text = Spaced(name, 0.04f);
                g.count.text = rows.Count.ToString();
                int clash = rows.Count(BindModel.HasClash);
                g.warn.gameObject.SetActive(clash > 0);
                g.warnText.text = clash.ToString();
                int idx = i;
                g.hit.click = () => { KeyCapture.Cancel(); bindGroup = idx; query = ""; search.SetTextWithoutNotify(""); selected = null; layoutDirty = true; };
            }
            float gy = 196;
            foreach (GroupBtn g in bindGroupBtns) { if (!g.bg.gameObject.activeSelf) continue; MenuKit.Move(g.bg.rectTransform, 80, gy, 300, 48); gy += 52; }

            // rows
            string group = BindModel.Groups[Mathf.Clamp(bindGroup, 0, BindModel.Groups.Length - 1)];
            shownRows = q.Length > 0
                ? BindModel.Rows.Where(r => r.Label.ToUpperInvariant().Contains(q) || r.Slots.Any(s => s.Text == q || s.Text.StartsWith(q + " ") || s.Text.EndsWith(" " + q))).ToList()
                : BindModel.Rows.Where(r => r.Group == group).ToList();
            if (selected == null || !BindModel.Rows.Contains(selected)) selected = shownRows.FirstOrDefault();
            listTitle.text = Spaced(q.Length > 0 ? "SEARCH" : group.ToUpperInvariant(), 0.08f);
            int gi = Array.IndexOf(BindModel.Groups, group);
            listNote.text = q.Length > 0 ? shownRows.Count + " found" : (gi >= 0 ? BindModel.GroupNotes[gi] : "");
            emptyText.gameObject.SetActive(shownRows.Count == 0);
            emptyText.text = $"No action or key matches “{query.Trim()}”.";

            while (bindRows.Count < shownRows.Count) MakeBindRow();
            float y = 4;
            for (int i = 0; i < bindRows.Count; i++)
            {
                BindRowUi u = bindRows[i];
                bool on = i < shownRows.Count;
                u.rt.gameObject.SetActive(on);
                if (!on) { u.row = null; continue; }
                BindRow r = shownRows[i];
                u.row = r;
                u.label.text = r.Label;
                float lw = Mathf.Min(u.label.GetPreferredValues(r.Label).x + 4, 400);
                u.label.rectTransform.sizeDelta = new Vector2(lw, 26);
                float cx = 22 + lw + 8;
                u.holdChip.gameObject.SetActive(r.Hold);
                if (r.Hold) { u.holdChip.rectTransform.anchoredPosition = new Vector2(cx, -15); cx += 48; }
                u.nowtChip.gameObject.SetActive(r.IsNowt);
                if (r.IsNowt) { u.nowtChip.rectTransform.anchoredPosition = new Vector2(cx, -15); cx += 52; }
                u.cat.gameObject.SetActive(q.Length > 0);
                u.cat.text = r.Group.ToUpperInvariant();
                MenuKit.Move(u.cat.rectTransform, cx, 4, Mathf.Max(10, 534 - cx), 38);
                string warn = WarnText(r);
                u.warn.gameObject.SetActive(warn != null);
                u.warn.text = warn ?? "";
                float h = warn != null ? 62 : 46;
                MenuKit.Move(u.rt, 0, y, 960, h);
                MenuKit.Move(u.label.rectTransform, 22, warn != null ? 4 : 10, lw, 26);
                u.holdChip.rectTransform.anchoredPosition = new Vector2(u.holdChip.rectTransform.anchoredPosition.x, warn != null ? -9 : -15);
                u.nowtChip.rectTransform.anchoredPosition = new Vector2(u.nowtChip.rectTransform.anchoredPosition.x, warn != null ? -9 : -15);
                foreach (SlotUi s in u.slots) s.bg.rectTransform.anchoredPosition = new Vector2(s.bg.rectTransform.anchoredPosition.x, -(h - 36) / 2);
                y += h;
            }
            bindContent.sizeDelta = new Vector2(960, Mathf.Max(660, y + 8));

            LayoutDetail();
        }

        private static string WarnText(BindRow r)
        {
            var names = new List<string>();
            foreach (BindSlot s in r.Slots)
                foreach (BindRow o in BindModel.Clashes(r, s))
                {
                    string n = o.Label + (o.Group != r.Group ? " (" + o.Group + ")" : "");
                    if (!names.Contains(n)) names.Add(n);
                }
            return names.Count == 0 ? null : "Same key as " + string.Join(", ", names);
        }

        private static void LayoutDetail()
        {
            BindRow r = selected;
            detail.gameObject.SetActive(r != null);
            if (r == null) return;
            dTitle.text = r.Label;
            dCat.text = r.Group.ToUpperInvariant();
            string note = (r.Hold ? "Hold the key. " : "") + CtxNote(r.Ctx);
            if (r.SharesWith != null) note += $" Shares {r.SharesWith.Label} on purpose: holding it gives full throttle and afterburner.";
            note += r.IsNowt ? " Set by NOWT; saved in its cfg file." : " Saved in the game's own bindings.";
            if (r.IsNowt) note += " One key.";
            dNote.text = note;
            float y = 74 + MenuKit.Height(dNote, note, 416) + 16;
            MenuKit.Move(dNote.rectTransform, 18, 74, 416, y - 74);

            bool listening = KeyCapture.Active && listeningBind.row == r;
            dListen.gameObject.SetActive(listening);
            if (listening)
            {
                dListen1.text = $"for the {(listeningBind.slot == 0 ? "primary" : "secondary")} key · a mouse button works too";
                MenuKit.Move(dListen.rectTransform, 18, y, 416, 120);
                y += 136;
            }
            MenuKit.Move(dCapsRow, 18, y, 416, 76);
            dCaps[1].transform.parent.gameObject.SetActive(true);
            y += 92;

            BindSlot cs = r.Slots.FirstOrDefault(s => BindModel.Clashes(r, s).Count > 0);
            dConflictBox.gameObject.SetActive(cs != null);
            if (cs != null)
            {
                BindRow other = BindModel.Clashes(r, cs)[0];
                bool gameVsNowt = r.IsNowt != other.IsNowt && BindFixer.Frees(cs.Key);
                BindRow gameRow = r.IsNowt ? other : r;
                string text = $"{cs.Text} also does {other.Label} ({other.Group}). " +
                              (gameVsNowt ? $"While flying NOWT takes the key and the game's {gameRow.Label} is off." : "Pressing it does both.");
                dConflict.text = text;
                float th = MenuKit.Height(dConflict, text, 388);
                MenuKit.Move(dConflict.rectTransform, 14, 30, 388, th + 4);
                dUnbindText.text = "Unbind " + other.Label;
                float by = 30 + th + 10;
                dUnbind.rectTransform.anchoredPosition = new Vector2(14, -by);
                dKeep.rectTransform.anchoredPosition = new Vector2(272, -by);
                float bh = by + 44 + 12;
                MenuKit.Move(dConflictBox.rectTransform, 18, y, 416, bh);
                y += bh + 16;
            }
            dDefaultText.text = BindModel.DefaultText(r);
            MenuKit.Move(dButtons, 18, y, 416, 44);
            y += 44 + 18;
            detail.sizeDelta = new Vector2(452, y);
        }

        private static string CtxNote(string ctx)
        {
            switch (ctx)
            {
                case "free": return "Only while the free camera is on, so it can share keys with flying.";
                case "chat": return "Only while the chat box is open.";
                case "edit": return "Only in the mission editor.";
                default: return "Works in flight.";
            }
        }

        // ---------- paint (every frame: values, hover, listening) ----------

        private static void Paint()
        {
            bool ctl = page == Page.Controls;
            if (ctl) foreach (Tab tb in tabs) PaintTab(tb);
            else foreach (Tab tb in devTabs) PaintTab(tb);

            headBack.color = headBackHit.hover ? MenuKit.CardStrong : MenuKit.Card;
            resetBtn.color = resetHit.hover ? MenuKit.CardStrong : MenuKit.Card;
            string rl = ctl ? "RESET " + (groups.Count > 0 ? groups[Mathf.Clamp(groupIndex, 0, groups.Count - 1)].Label.ToUpperInvariant() : "") : "RESET ALL TO DEFAULTS";
            Ui.SetText(resetLabel, Spaced(rl, 0.08f));
            float rw = resetLabel.GetPreferredValues(resetLabel.text).x + 44;
            resetBtn.rectTransform.sizeDelta = new Vector2(rw, 60);
            backBox.color = backHit.hover ? MenuKit.CardStrong : MenuKit.Card;
            applyBox.color = applyHit.hover ? new Color32(0xFF, 0xC4, 0x6E, 255) : MenuKit.Amber;

            // status line
            int clashes = BindModel.ClashTotal;
            string s;
            if (Time.unscaledTime < statusUntil) s = $"<color={Ui.Hex(MenuKit.Amber)}>{status}</color>";
            else
            {
                string c = clashes > 0 ? $"<color={Ui.Hex(MenuKit.Orange)}>{clashes} CONFLICT{(clashes == 1 ? "" : "S")}</color>" : $"<color={Ui.Hex(MenuKit.Dim)}>NO CONFLICTS</color>";
                string d = Dirty ? $"<color={Ui.Hex(MenuKit.Amber)}>UNSAVED CHANGES</color>" : $"<color={Ui.Hex(MenuKit.Dim)}>ALL SAVED</color>";
                s = (ctl ? "" : c + "    ") + d;
            }
            Ui.SetText(statusText, s);

            if (ctl) PaintControls(); else PaintBindings();
        }

        private static void PaintGroup(GroupBtn g, bool on)
        {
            g.bg.color = on ? MenuKit.A(MenuKit.Amber, 0.16f) : g.hit.hover ? MenuKit.CardStrong : MenuKit.Card;
            g.bar.color = on ? MenuKit.Amber : Color.clear;
            g.label.color = on ? MenuKit.Text : MenuKit.Body;
        }

        private static void PaintControls()
        {
            for (int i = 0; i < optGroupBtns.Count && i < groups.Count; i++) PaintGroup(optGroupBtns[i], i == groupIndex);
            editBindsBg.color = MenuKit.A(MenuKit.Blue, editBindsHit.hover ? 0.26f : 0.16f);

            foreach (OptRow r in optRows)
            {
                Opt o = r.opt;
                if (o == null || !r.rt.gameObject.activeSelf) continue;
                switch (o.Kind)
                {
                    case Kind.Toggle:
                    {
                        bool v = (bool)Value(o);
                        Ui.SetText(r.state, v ? "ON" : "OFF");
                        r.state.color = v ? MenuKit.Amber : MenuKit.Dim;
                        r.track.color = v ? MenuKit.A(MenuKit.Amber, 0.35f) : MenuKit.A(MenuKit.Text, r.toggleHit.hover ? 0.22f : 0.14f);
                        r.knob.color = v ? MenuKit.Amber : MenuKit.Dim;
                        r.knob.rectTransform.anchoredPosition = new Vector2(v ? 27 : 3, -3);
                        break;
                    }
                    case Kind.Slider:
                    {
                        float v = Convert.ToSingle(Value(o));
                        float f = o.Max > o.Min ? Mathf.Clamp01((v - o.Min) / (o.Max - o.Min)) : 0f;
                        r.sFill.rectTransform.sizeDelta = new Vector2(226 * f, 6);
                        r.sThumb.rectTransform.anchoredPosition = new Vector2(226 * f - 6, -2);
                        r.sThumb.color = r.sliderHit.hover ? new Color32(0xFF, 0xC4, 0x6E, 255) : MenuKit.Amber;
                        Ui.SetText(r.value, v.ToString("F" + o.Dec) + o.Unit);
                        break;
                    }
                    case Kind.Key:
                    {
                        bool listening = KeyCapture.Active && listeningOpt == o;
                        BindSlot slot = o.Row.Slots.FirstOrDefault();
                        string txt = listening ? "PRESS A KEY…" : slot?.Text ?? "—";
                        Ui.SetText(r.keyText, txt);
                        r.keyText.color = listening ? MenuKit.Amber : slot != null ? MenuKit.Text : MenuKit.Dim;
                        float w = Mathf.Max(64, r.keyText.GetPreferredValues(txt).x + 28);
                        r.key.sizeDelta = new Vector2(w, 40);
                        r.keyText.rectTransform.sizeDelta = new Vector2(w, 40);
                        r.key.anchoredPosition = new Vector2(878 - w, r.key.anchoredPosition.y);
                        r.keyBg.color = listening ? MenuKit.A(MenuKit.Amber, 0.16f) : r.keyHit.hover ? MenuKit.A(MenuKit.Text, 0.14f) : MenuKit.KeyBg;
                        r.keyFrame.SetActive(listening);
                        break;
                    }
                    case Kind.Select:
                    {
                        int v = (int)Value(o);
                        Ui.SetText(r.selText, o.Options != null && v >= 0 && v < o.Options.Length ? o.Options[v] : v.ToString());
                        r.selPrev.color = r.prevHit.hover ? MenuKit.CardStrong : MenuKit.Card;
                        r.selNext.color = r.nextHit.hover ? MenuKit.CardStrong : MenuKit.Card;
                        break;
                    }
                }
            }

            foreach (KeyRef k in keyRefs)
            {
                if (!k.bg.gameObject.activeSelf) continue;
                bool listening = k.row != null && KeyCapture.Active && listeningBind.row == k.row;
                string txt = k.row == null ? "WHEEL" : listening ? "PRESS…" : k.row.Slots.FirstOrDefault()?.Text ?? "—";
                Ui.SetText(k.key, txt);
                float w = Mathf.Max(40, k.key.GetPreferredValues(txt).x + 18);
                k.bg.rectTransform.sizeDelta = new Vector2(w, 28);
                k.key.rectTransform.sizeDelta = new Vector2(w, 28);
                k.bg.rectTransform.anchoredPosition = new Vector2(144 - w, k.bg.rectTransform.anchoredPosition.y);
                k.key.color = listening ? MenuKit.Amber : MenuKit.Text;
                k.bg.color = listening ? MenuKit.A(MenuKit.Amber, 0.16f) : k.hit.hover && k.row != null ? MenuKit.A(MenuKit.Text, 0.14f) : MenuKit.KeyBg;
                k.frame.SetActive(listening);
            }
        }

        private static void PaintBindings()
        {
            bool searching = query.Trim().Length > 0;
            for (int i = 0; i < bindGroupBtns.Count; i++) PaintGroup(bindGroupBtns[i], !searching && i == bindGroup);

            foreach (BindRowUi u in bindRows)
            {
                if (u.row == null) continue;
                bool sel = u.row == selected;
                u.bg.color = sel ? MenuKit.A(MenuKit.Blue, 0.12f) : u.hit.hover ? MenuKit.A(MenuKit.Text, 0.04f) : Color.clear;
                u.bar.color = sel ? MenuKit.Blue : Color.clear;
                for (int i = 0; i < 2; i++)
                {
                    SlotUi s = u.slots[i];
                    BindSlot b = i < u.row.Slots.Count ? u.row.Slots[i] : null;
                    bool listening = KeyCapture.Active && listeningBind.row == u.row && listeningBind.slot == i;
                    bool clash = b != null && BindModel.Clashes(u.row, b).Count > 0;
                    bool disabled = u.row.IsNowt && i > 0;
                    string txt = listening ? "PRESS A KEY…" : b != null ? b.Text : disabled ? "" : "—";
                    if (i == 1 && u.row.Slots.Count > 2 && !listening) txt += $"  +{u.row.Slots.Count - 2}";
                    Ui.SetText(s.text, txt);
                    Ui.SetText(s.flag, clash && !listening ? "!" : "");
                    s.text.color = listening ? MenuKit.Amber : b != null ? MenuKit.Text : MenuKit.Dim;
                    s.bg.color = disabled ? Color.clear : listening ? MenuKit.A(MenuKit.Amber, 0.16f)
                        : s.hit.hover ? MenuKit.A(MenuKit.Text, 0.14f) : b != null ? MenuKit.KeyBg : MenuKit.KeyEmpty;
                    s.edge.color = disabled ? Color.clear : MenuKit.KeyEdge;
                    s.frame.SetActive(listening || clash);
                    if (listening || clash) MenuKit.Recolor(s.frame, listening ? MenuKit.Amber : MenuKit.Orange);
                }
            }

            BindRow r = selected;
            if (r == null) return;
            bool listenHere = KeyCapture.Active && listeningBind.row == r;
            if (listenHere != dListen.gameObject.activeSelf) layoutDirty = true;
            for (int i = 0; i < 2; i++)
            {
                BindSlot b = i < r.Slots.Count ? r.Slots[i] : null;
                bool disabled = r.IsNowt && i > 0;
                Ui.SetText(dCapText[i], disabled ? "—" : b != null ? b.Text : "NOT SET");
                dCapText[i].color = b != null && BindModel.Clashes(r, b).Count > 0 ? MenuKit.Orange : b != null ? MenuKit.Text : MenuKit.Dim;
            }
        }
    }

    /// <summary>The game's Controls tab opens the NOWT controls screen instead.</summary>
    [HarmonyPatch(typeof(SettingsMenu), nameof(SettingsMenu.OpenMenu))]
    internal static class SettingsOpenMenuPatch
    {
        private static bool Prefix(SettingsMenu __instance, SettingsMenuButton button)
        {
            if (!SettingsScreen.Usable || button == null || button.MenuPrefab == null) return true;
            if (button.MenuPrefab.GetComponentInChildren<ControlsMenu>(true) == null) return true;
            SettingsScreen.Open(__instance);
            return !SettingsScreen.IsOpen; // failed to open: let the game's own tab open
        }
    }
}

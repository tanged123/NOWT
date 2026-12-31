using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using K = NOWT.UI.EncyclopediaKit;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The settings: Controls, Gameplay, Audio, Graphics, HUD, Social, Accessibility, Mods and key bindings, in one
    /// panel at the left. Opens in place of the game's settings menu wherever it is (main menu,
    /// pause menu, the NOWT menu world), on the tab the game asked for. Only options the game's own tabs show
    /// (screens/base-game-settings.md), plus NOWT's on Controls; changes are staged until Apply. A tab this
    /// screen doesn't know hands back to the game's settings menu.
    ///
    /// Key Bindings: the game's keyboard and mouse binds (Rewired) and NOWT's keys, see BindModel. Joystick
    /// and Gamepad open the game's binding editor. The tabs' option lists are in SettingsTabs.cs, the page that shows
    /// them in SettingsOptions.cs, the key bindings page in SettingsBindings.cs.
    /// </summary>
    internal static partial class SettingsScreen
    {
        // ---------- options ----------

        private enum Kind { Toggle, Slider, Key, Select, Button, Color, Text, Entry, Note, Heading }

        private abstract class Opt
        {
            public string Label, Desc;
            public bool DescInView;             // the description stands under the name; others show beside the panel when pointed at
            public bool Nowt;
            public Kind Kind;
            public float Min, Max, Step; public int Dec; public string Unit = "";
            public Func<float, string> Fmt;     // slider value text
            public string[] Options;
            public BindRow Row; // Key
            public bool Now;                    // acts at once instead of waiting for Apply (theme picker)
            public bool Indent;                 // sub-option of the row above
            public Action After;                // run once on Apply when any option with it was changed
            public Action<object> OnStage;      // stage linked options (VSync and the FPS limit)
            public Action<object> Live;         // preview while staged (volumes); undone on discard
            public Func<bool> Enabled;
            public string BtnText; public Action Click; public bool Twice; // Button: Twice asks again first
            public Action<string> Commit;       // Text
            public bool AllowEmpty;             // Text: an empty value is allowed
            public Action Remove, Profile;      // Entry (block lists)
            public bool On => Enabled == null || Enabled();
            public abstract object Read();
            public abstract object Default { get; }
            public abstract void Write(object v);
        }

        private sealed class PrefOpt : Opt
        {
            public string Key; public object Def;
            public bool Int; // a slider stored as an int
            public override object Read()
            {
                if (Kind == Kind.Toggle) return PlayerPrefs.GetInt(Key, (bool)Def ? 1 : 0) != 0;
                if (Kind == Kind.Select) return PlayerPrefs.GetInt(Key, (int)Def);
                if (Int) return (float)PlayerPrefs.GetInt(Key, Mathf.RoundToInt((float)Def));
                return PlayerPrefs.GetFloat(Key, (float)Def);
            }
            public override object Default => Def;
            public override void Write(object v)
            {
                if (Kind == Kind.Toggle) PlayerPrefs.SetInt(Key, (bool)v ? 1 : 0);
                else if (Kind == Kind.Select) PlayerPrefs.SetInt(Key, (int)v);
                else if (Int) PlayerPrefs.SetInt(Key, Mathf.RoundToInt((float)v));
                else PlayerPrefs.SetFloat(Key, (float)v);
            }
        }

        /// <summary>An option read and written through the game's own code (graphics, volumes, themes).</summary>
        private sealed class FuncOpt : Opt
        {
            public Func<object> Get; public Action<object> Set; public object Def;
            public override object Read() => Get?.Invoke();
            public override object Default => Def;
            public override void Write(object v) => Set?.Invoke(v);
        }

        /// <summary>A row with no value: a button, a note, a block-list entry, a text field.</summary>
        private sealed class ActOpt : Opt
        {
            public Func<string> Text; // Text kind: current text
            public override object Read() => Text?.Invoke();
            public override object Default => null;
            public override void Write(object v) { }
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
            public int Slot; // which of the row's keys (game binds have two)
            public override object Read() => null;
            public override object Default => null;
            public override void Write(object v) { }
        }

        private sealed class Group
        {
            public string Label, Note;
            public List<Opt> Opts = new List<Opt>();
        }

        private enum STab { Controls, Gameplay, Audio, Graphics, Hud, Social, Accessibility, Mods }
        private static readonly string[] TabLabels = { "Controls", "Gameplay", "Audio", "Graphics", "HUD", "Social", "Accessibility", "Mods" };

        private static readonly Dictionary<STab, List<Group>> tabGroups = new Dictionary<STab, List<Group>>();
        private static readonly Dictionary<STab, GameObject> tabPrefabs = new Dictionary<STab, GameObject>();
        private static readonly int[] tabGroupIndex = new int[8];
        private static STab tab;
        private static List<Group> groups = new List<Group>();
        private static int groupIndex { get => tabGroupIndex[(int)tab]; set => tabGroupIndex[(int)tab] = value; }
        private static readonly Dictionary<Opt, object> staged = new Dictionary<Opt, object>();
        private static readonly Dictionary<Opt, object> liveOrig = new Dictionary<Opt, object>();

        private static object Value(Opt o) => staged.TryGetValue(o, out object v) ? v : o.Read();

        /// <summary>Change an option: staged until Apply, or at once for Now options.</summary>
        private static void Stage(Opt o, object v)
        {
            if (o == null || !o.On) return;
            if (o.Now)
            {
                o.Write(v);
                RebuildTab(tab);
                Changed();
                return;
            }
            staged[o] = v;
            o.OnStage?.Invoke(v);
            if (o.Live != null)
            {
                if (!liveOrig.ContainsKey(o)) liveOrig[o] = o.Read();
                o.Live(v);
            }
            confirmDiscard = false;
        }

        // NOWT's options, made with the Controls tab's and shown on the Mods tab
        private static List<Opt> nowtAim = new List<Opt>(), nowtThrCam = new List<Opt>(), nowtUi = new List<Opt>();

        private static void BuildOptions(GameObject controlsPrefab)
        {
            var groups = new List<Group>();
            tabGroups[STab.Controls] = groups;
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
                BindRow r = BindModel.Rows.FirstOrDefault(x => x.IsOurs && x.Label == label);
                return r != null ? new KeyOpt { Row = r, Label = r.Label == "Mouse aim on / off" ? "Mouse aim on / off" : label, Desc = desc, Nowt = true, Kind = Kind.Key } : null;
            }
            void Add(string label, string note, params Opt[] opts)
            {
                var g = new Group { Label = label, Note = note };
                g.Opts.AddRange(opts.Where(o => o != null));
                if (g.Opts.Count > 0) groups.Add(g);
            }
            string mf = NowtCfg.MouseFlight;

            // NOWT's own options live on the Mods tab (NOWT Mouse Aim, NOWT Throttle & Camera, NOWT UI); Controls
            // keeps only what the game's own Controls tab shows
            nowtAim = new List<Opt> {
                CB(mf, "1. General", "Enabled", "Mouse aim", "Point with the mouse and the plane flies there."),
                K("Mouse aim on / off", "Key that turns mouse aim on and off in flight."),
                CF(mf, "2. Mouse", "Sensitivity", 0.1f, 5f, 0.1f, 1, "", "Aim sensitivity", "How far the aim point moves per mouse movement."),
                CF(mf, "4. Flight Feel", "Roll Amount", 0f, 1f, 0.1f, 1, "", "Roll in turns: planes", "Lower turns more with the rudder; higher rolls the plane for smaller moves."),
                CF(mf, "5. Helicopter Tuning", "Roll Amount", 0f, 1f, 0.1f, 1, "", "Roll in turns: helicopters", "Lower spins on the rotor mast up to a higher speed; higher banks into turns sooner."),
                CB(mf, "2. Mouse", "Invert Y", "Invert aim Y", "Mouse up moves the aim point down."),
                CB(mf, "2. Mouse", "Keyboard Override", "Keyboard override", "Pitch, roll and yaw keys or a stick fly manually while held; mouse aim takes over on release."),
                K("Free look", "Hold to look around without moving the aim point."),
                CB(mf, "2. Mouse", "Free Look Release Aims", "Re-aim on free look release", "When you let go of free look, the aim point moves to where you were looking."),
                K("Zoom", "Hold to zoom the view in."),
                CF(mf, "2. Mouse", "Zoom Factor", 1.5f, 8f, 0.5f, 1, "x", "Zoom strength", "How much the zoom key magnifies."),
                CB(mf, "8. Crosshair", "Show Flight Path Marker", "Flight path marker", "The circle with wings: where the aircraft is actually going.") };
            nowtThrCam = new List<Opt> {
                CB(mf, "7. Throttle", "NOWT Throttle", "NOWT throttle", "Off: the game's own throttle, which goes up into afterburner."),
                K("Throttle up (stepped)", "Steps the throttle up: a wheel direction, a key or a mouse button (a held key keeps stepping). In auto-hover it climbs."),
                K("Throttle down (stepped)", "Steps the throttle down. Clear both to use the game's own throttle instead."),
                CF(mf, "7. Throttle", "Step", 1f, 10f, 1f, 0, "%", "Throttle step", "Throttle change per wheel notch or key press."),
                K("Afterburner", "Hold for afterburner."),
                CF(mf, "3. Camera", "Distance", 0.5f, 2f, 0.05f, 2, "x", "Chase camera distance", "How far behind the aircraft the chase camera sits."),
                CF(mf, "3. Camera", "Height", 0f, 0.6f, 0.01f, 2, "", "Chase camera height", "How high above the aircraft the chase camera sits."),
                CB(mf, "3. Camera", "Cockpit Mouse Aim", "Mouse aim in cockpit", "Use mouse aim in cockpit view too.") };
            nowtUi = new List<Opt> {
                CB(NowtCfg.Tweaks, "1. General", "Esc Closes Menus", "Esc goes back", "Esc closes the top menu or goes back one step.") };
            foreach (var l in new[] { nowtAim, nowtThrCam, nowtUi }) l.RemoveAll(o => o == null);

            Add("Throttle", "Jets and helicopters",
                GB("ThrottleUseNegative", true, "Throttle uses negative range", "The lower half of a throttle axis is reverse / below idle."),
                GB("ThrottleUseRelative", false, "Relative throttle", "A throttle axis or key changes the throttle rather than setting it."),
                GB("InvertCollective", false, "Invert collective", "Helicopters: flips the collective axis."));
            Add("View & Camera", "Free look and cockpit views",
                GF("ViewSensitivity", 0.5f, "viewSensitivitySlider", 0f, 1f, 0.05f, 1, "", "View motion sensitivity", "How fast the view turns with the mouse or a hat."),
                GF("ViewSmoothing", 0.5f, "viewSmoothingSlider", 0f, 1f, 0.05f, 1, "", "View smoothing", "Higher is smoother but slower to follow."),
                GB("ViewInvertPitch", false, "Invert view pitch", "Mouse up looks down in free view."));
            Add("Virtual Joystick", "The game's own mouse flying, used when NOWT mouse aim is off",
                GB("VirtualJoystickEnabled", false, "Use virtual joystick", "The mouse moves a virtual stick instead of an aim point."),
                GB("VirtualJoystickInvertPitch", false, "Invert pitch", "Mouse up pitches down."),
                GF("VirtualJoystickSensitivity", 0.25f, "sensitivitySlider", 0f, 1f, 0.05f, 2, "", "Sensitivity", "How far the stick moves per mouse movement."),
                GF("VirtualJoystickCentering", 0f, "centeringSlider", 0f, 1f, 0.05f, 1, "", "Centering force", "How fast the stick returns to centre on its own."));
            Add("Menus & Input", "Menus, pads and button timing",
                GB("ControllerMenuNavigation", true, "Controller menu navigation", "Move through menus with a pad or stick."),
                GB("MenuWeaponSafety", true, "Weapon safety in menus", "Weapons can't fire while a menu is open."),
                GF("PressDelay", 0.2f, "pressDelaySlider", 0f, 1f, 0.01f, 2, "s", "Button hold delay", "How long a press must last to count as a hold."));

            Add("Head Tracking", "TrackIR and OpenTrack",
                GB("UseTrackIR", false, "Use head tracker", "Move the cockpit view with your head.")); // the tracker type isn't on the game's menu

            conflictsGroup = new Group { Label = "Conflicts", Note = "Keys that do more than one job" };
            groups.Add(conflictsGroup);
            FillConflicts();
        }

        // ---------- Conflicts (Controls tab) ----------

        /// <summary>
        /// Every key that does more than one job, across the game's binds, NOWT's keys and other mods' keys
        /// (BindModel, the same check as Key Bindings). One heading per key, then each bind on it with a key
        /// button to move it. Refilled after every change, so a fixed conflict drops off the list.
        /// </summary>
        private static Group conflictsGroup;
        private static int conflictKeys;

        /// <summary>Open the Controls tab on Conflicts next time (the main menu's key clash card).</summary>
        public static bool OpenOnConflicts;

        /// <summary>Open the Mods tab on this mod's group next time (its label in the list), e.g. from the Aces screen.</summary>
        public static string OpenOnMod;

        private static void FillConflicts()
        {
            if (conflictsGroup == null) return;
            conflictsGroup.Opts.Clear();
            var byKey = new List<(BindSlot slot, List<(BindRow row, int i)> binds)>();
            foreach (BindRow r in BindModel.Rows)
                for (int i = 0; i < r.Slots.Count; i++)
                {
                    BindSlot sl = r.Slots[i];
                    if (BindModel.Clashes(r, sl).Count == 0) continue;
                    int at = byKey.FindIndex(x => x.slot.Id == sl.Id);
                    if (at < 0) { byKey.Add((sl, new List<(BindRow, int)>())); at = byKey.Count - 1; }
                    byKey[at].binds.Add((r, i));
                }
            conflictKeys = byKey.Count;
            if (byKey.Count == 0)
            {
                conflictsGroup.Opts.Add(new ActOpt { Kind = Kind.Note, Desc = "No key conflicts: every key does one job. Keys that are only used in different places (flying, the free camera, the chat box, the mission editor) don't count." });
                return;
            }
            conflictsGroup.Opts.Add(new ActOpt { Kind = Kind.Note, Desc = "Each of these keys does several jobs at once. Click a key and press a new one to move that job (Esc cancels), then Apply. Keep both on purpose from Key Bindings." });
            foreach (var (slot, binds) in byKey.OrderBy(x => x.slot.Text, StringComparer.OrdinalIgnoreCase))
            {
                conflictsGroup.Opts.Add(new ActOpt { Kind = Kind.Heading, Label = $"{slot.Text}: {binds.Count} jobs" });
                foreach (var (row, i) in binds)
                {
                    string src = row.Mod ?? (row.IsNowt ? "NOWT" : "Game");
                    string where = row.Group == BindModel.OtherMods || row.Group == "NOWT" ? "" : ", " + row.Group;
                    conflictsGroup.Opts.Add(new KeyOpt
                    {
                        Row = row, Slot = i, Kind = Kind.Key, Nowt = row.IsOurs, DescInView = true,
                        Label = row.Mod != null ? row.Label.Substring(row.Mod.Length + 2) + (row.Hold ? " (hold)" : "") : row.Label + (row.Hold ? " (hold)" : ""),
                        Desc = src + where + (row.Mod != null ? ", read straight from the keyboard" : ""),
                    });
                }
            }
        }

        private static bool IsConflictsGroup(int i) => conflictsGroup != null && i >= 0 && i < groups.Count && groups[i] == conflictsGroup;

        // ---------- state ----------

        private enum Page { Controls, Bindings }

        public static bool IsOpen => root != null && root.activeSelf;
        private static GameObject root;
        private static bool failed, suspended, confirmDiscard;
        private static Page page;
        private static SettingsMenu host;
        private static bool hadHost;
        private static readonly List<(SettingsMenuButton btn, string label, STab? tab)> hostTabs = new List<(SettingsMenuButton, string, STab?)>();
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

        /// <summary>Open in place of this settings menu, on the given tab.</summary>
        public static void Open(SettingsMenu settings, GameObject tabPrefab)
        {
            STab start = TabOf(tabPrefab) ?? STab.Controls;
            if (IsOpen && host == settings) { SetTab(start); return; }
            try
            {
                BindFixer.Restore(); // show and save the game's real binds, never the ones freed for flying
                host = settings;
                hadHost = settings != null;
                hostTabs.Clear();
                tabPrefabs.Clear();
                if (settings != null)
                {
                    foreach (SettingsMenuButton b in settings.GetComponentsInChildren<SettingsMenuButton>(true))
                    {
                        if (b == null || b.MenuPrefab == null) continue;
                        STab? t = TabOf(b.MenuPrefab);
                        if (t.HasValue && !tabPrefabs.ContainsKey(t.Value)) tabPrefabs[t.Value] = b.MenuPrefab;
                        hostTabs.Add((b, t.HasValue ? TabLabels[(int)t.Value] : b.MenuPrefab.name.Replace("Menu", ""), t));
                    }
                    hostTabs.Sort((a, b) => a.btn.transform.GetSiblingIndex().CompareTo(b.btn.transform.GetSiblingIndex()));
                    settings.gameObject.SetActive(false);
                }
                BindModel.Build();
                tabGroups.Clear();
                staged.Clear();
                liveOrig.Clear();
                hsvCache.Clear();
                BuildOptions(tabPrefabs.TryGetValue(STab.Controls, out GameObject cp) ? cp : null);
                tabsStale = true; // tab buttons belong to this settings menu
                confirmDiscard = false;
                query = "";
                selected = null;
                page = Page.Controls;
                if (MenuKit.Outdated(ref root)) Build();
                if (search != null) search.SetTextWithoutNotify("");
                root.SetActive(true);
                CursorManager.SetFlag(CursorFlags.GameMenu, value: true);
                SetTab(OpenOnMod != null ? STab.Mods : start);
                if (OpenOnMod != null)
                {
                    int mi = groups.FindIndex(x => x.Label == OpenOnMod);
                    if (mi >= 0) { groupIndex = mi; layoutDirty = true; }
                }
                OpenOnMod = null;
                if (OpenOnConflicts && tab == STab.Controls && conflictsGroup != null)
                {
                    int ci = groups.IndexOf(conflictsGroup);
                    if (ci >= 0) { groupIndex = ci; layoutDirty = true; }
                }
                OpenOnConflicts = false;
                Plugin.Log.LogInfo($"Settings screen opened on {start} ({BindModel.Rows.Count} binds, {BindModel.ClashTotal} conflicts).");
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Settings screen failed to open, using the game's: {e}");
                if (root != null) root.SetActive(false);
                if (settings != null) settings.gameObject.SetActive(true);
            }
        }

        /// <summary>Which of this screen's tabs a game settings tab is, by the menu component on its prefab.</summary>
        private static STab? TabOf(GameObject prefab)
        {
            if (prefab == null) return null;
            if (prefab.GetComponentInChildren<ControlsMenu>(true) != null) return STab.Controls;
            if (prefab.GetComponentInChildren<GameplayMenu>(true) != null) return STab.Gameplay;
            if (prefab.GetComponentInChildren<AudioMenu>(true) != null) return STab.Audio;
            if (prefab.GetComponentInChildren<GraphicsMenu>(true) != null) return STab.Graphics;
            if (prefab.GetComponentInChildren<HUDSettings>(true) != null) return STab.Hud;
            if (prefab.GetComponentInChildren<ChatSettings>(true) != null) return STab.Social;
            if (prefab.GetComponentInChildren<AccessibilityMenu>(true) != null) return STab.Accessibility;
            return null;
        }

        /// <summary>Whether this screen stands in for a game settings tab.</summary>
        public static bool Handles(GameObject tabPrefab) => TabOf(tabPrefab).HasValue;

        private static void SetTab(STab t)
        {
            KeyCapture.Cancel();
            try { EnsureTab(t); }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Settings tab {t} failed, using the game's: {e}");
                var hb = hostTabs.FirstOrDefault(h => h.tab == t).btn;
                if (hb != null) { failedTabs.Add(t); OpenHostTab(hb); return; }
                t = STab.Controls;
            }
            tab = t;
            groups = tabGroups.TryGetValue(t, out List<Group> g) ? g : new List<Group>();
            if (groupIndex >= groups.Count) groupIndex = 0;
            page = Page.Controls;
            armed = null;
            confirmDiscard = false;
            layoutDirty = true;
            ScrollTop();
            if (railScroll != null) { railScroll.StopMovement(); railContent.anchoredPosition = Vector2.zero; }
        }

        private static readonly HashSet<STab> failedTabs = new HashSet<STab>();
        public static bool TabFailed(GameObject tabPrefab) { STab? t = TabOf(tabPrefab); return t.HasValue && failedTabs.Contains(t.Value); }

        private static void EnsureTab(STab t)
        {
            if (tabGroups.ContainsKey(t)) return;
            tabPrefabs.TryGetValue(t, out GameObject p);
            var list = new List<Group>();
            switch (t)
            {
                case STab.Controls: BuildOptions(p); return;
                case STab.Gameplay: BuildGameplay(list, p); break;
                case STab.Audio: BuildAudio(list, p); break;
                case STab.Graphics: BuildGraphics(list, p); break;
                case STab.Hud: BuildHud(list, p); break;
                case STab.Social: BuildSocial(list, p); break;
                case STab.Accessibility: BuildAccessibility(list, p); break;
                case STab.Mods: BuildMods(list); break;
            }
            tabGroups[t] = list;
        }

        /// <summary>Rebuild a tab's options (a theme switched, a player unblocked); drops staged values of options that went away.</summary>
        private static void RebuildTab(STab t)
        {
            tabGroups.Remove(t);
            EnsureTab(t);
            var all = new HashSet<Opt>(tabGroups.Values.SelectMany(l => l).SelectMany(g => g.Opts));
            foreach (Opt o in staged.Keys.ToList()) if (!all.Contains(o)) staged.Remove(o);
            if (tab == t)
            {
                groups = tabGroups[t];
                if (groupIndex >= groups.Count) groupIndex = Mathf.Max(0, groups.Count - 1);
            }
            layoutDirty = true;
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
                if (hadHost && host == null) { Discard(); Close(false); return; } // its scene went away
                if (armed != null && Time.unscaledTime > armedUntil) armed = null;

                if (MenuKit.Outdated(ref root)) // the resolution was changed, most likely right here
                {
                    KeyCapture.Cancel();
                    Build();
                    search.text = query;
                    root.SetActive(true);
                }

                NowtCore.EscOwnedFrame = Time.frameCount;
                bool used = KeyCapture.Tick();
                if (!KeyCapture.Active) { listeningOpt = null; listeningBind = (null, -1); }
                if (!used && Input.GetKeyDown(KeyCode.Escape))
                {
                    OptRow fr = optRows.FirstOrDefault(x => x.field != null && x.field.isFocused);
                    if (search != null && search.isFocused) search.DeactivateInputField();
                    else if (fr != null) fr.field.DeactivateInputField();
                    else Back();
                    NowtCore.EscOwnedFrame = Time.frameCount;
                }
                if (!root.activeSelf) return;
                bool gameMenu = SceneManager.GetActiveScene().path == GameScenes.MainMenu;
                if (overMenu.enabled != gameMenu) overMenu.enabled = gameMenu;
                if (layoutDirty) { layoutDirty = false; Layout(); }
                Paint();
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Settings screen error, using the game's from now on: {e}");
                try { BindModel.Discard(); Close(false); } catch { /* ignore */ }
            }
        }

        private static void Changed()
        {
            BindModel.ComputeClashes();
            if (tabGroups.ContainsKey(STab.Controls)) FillConflicts();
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
                Say("Unsaved changes. Back again to discard", 4f);
                return;
            }
            Discard();
            Close(true);
        }

        private static void Apply()
        {
            KeyCapture.Cancel();
            if (search != null && search.isFocused) search.DeactivateInputField();
            bool prefs = false, theme = false;
            var after = new List<Action>();
            foreach (var kv in staged)
            {
                try { kv.Key.Write(kv.Value); }
                catch (Exception e) { Plugin.Log.LogWarning($"Setting {kv.Key.Label}: {e.Message}"); }
                if (kv.Key is PrefOpt) prefs = true;
                if (kv.Key.Kind == Kind.Color) theme = true;
                if (kv.Key.After != null && !after.Contains(kv.Key.After)) after.Add(kv.Key.After);
            }
            if (prefs)
            {
                PlayerSettings.LoadPrefs();
                PlayerSettings.ApplyPrefs();
            }
            foreach (Action a in after) // they read the staged values (theme colours), so before clearing them
            {
                try { a(); }
                catch (Exception e) { Plugin.Log.LogWarning($"Applying settings: {e}"); }
            }
            PlayerPrefs.Save();
            staged.Clear();
            liveOrig.Clear();
            hsvCache.Clear();
            BindModel.Apply();
            if (theme && tabGroups.ContainsKey(STab.Accessibility)) RebuildTab(STab.Accessibility);
            Changed();
            Say("Saved");
        }

        private static void Discard()
        {
            foreach (var kv in liveOrig) // undo previews (volumes)
            {
                try { kv.Key.Live(kv.Value); } catch { /* ignore */ }
            }
            liveOrig.Clear();
            staged.Clear();
            hsvCache.Clear();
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

        private static void ControlMapper()
        {
            var mapper = GameManager.controlMapper;
            if (mapper == null) { Say("The game's binding editor isn't loaded"); return; }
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
                else if (o.Default != null && !o.Now && o.On) { hsvCache.Remove(o); Stage(o, o.Default); }
            }
            Changed();
        }

        private static bool HasDefaults(Group g) => g != conflictsGroup && g.Opts.Any(o => o is KeyOpt || (o.Default != null && !o.Now));

        private static void ListenOpt(Opt o)
        {
            if (!o.On) return;
            listeningOpt = o;
            if (o.Row == null) // a mod's key (Mods tab)
            {
                KeyCapture.Begin(o, o.Read() is KeyboardShortcut, () => OverListening(), (k, m) => { Stage(o, CfgKeyValue(o, k, m)); Changed(); });
                return;
            }
            BindRow row = o.Row;
            int slot = o is KeyOpt ko ? ko.Slot : 0;
            KeyCapture.Begin(o, !row.IsNowt || row.Nowt.Shortcut, () => OverListening(), wheel: !row.IsNowt || row.Nowt.Text, onDone: (k, m) =>
            {
                BindModel.Assign(row, slot, k, m, out string err);
                if (err != null) Say(err);
                Changed();
            });
        }

        private static void ListenBind(BindRow r, int slot)
        {
            if (r.IsNowt && slot > 0) { Say("NOWT keys take one key"); return; }
            selected = r;
            listeningBind = (r, slot);
            KeyCapture.Begin(r, !r.IsNowt || r.Nowt.Shortcut, () => OverListening(), wheel: !r.IsNowt || r.Nowt.Text, onDone: (k, m) =>
            {
                BindModel.Assign(r, slot, k, m, out string err);
                if (err != null) Say(err);
                Changed();
            });
            layoutDirty = true;
        }

        private static Hit listenHit;
        private static bool OverListening() => listenHit != null && listenHit.hover;

        // ---------- building ----------

        // Both pages are one panel at the left: a column of groups, and what the picked group holds (sizes: Compact).
        private const float RailW = 420f, RailIn = RailW - 2f * Pad, ListX = RailW + Pad;
        private const float Lowest = PanelMost - Pad; // the lowest a panel's content reaches, inside the panel

        private static RectTransform controlsPage, bindingsPage;
        private static TextMeshProUGUI crumb, title, statusText;
        private static HangarScreen.SBtn applyB, resetB;
        private static KeyStrip keys;
        private static Image overMenu;
        private static TMP_InputField search;

        private class Tab { public K.Tab ui; public bool on; public STab? id; }
        private static readonly List<Tab> tabs = new List<Tab>(), devTabs = new List<Tab>();
        private static RectTransform tabRow, deviceRow;

        private static void Build()
        {
            // nothing of a page built before for another screen
            bindGroupRows.Clear();
            bindRows.Clear();
            groupRows.Clear();
            optRows.Clear();
            tabs.Clear();
            devTabs.Clear();
            tabsStale = layoutDirty = true;
            root = MenuKit.Canvas("NOWT.SettingsScreen", 210, Scale);
            Transform t = root.transform;
            MenuKit.Clicks(t); // the world stays clear behind the boxes
            // the game's own main menu is a picture full of text, not a world: only that is darkened
            overMenu = Ui.Image(t, "OverMenu", new Color(0f, 0f, 0f, OverMenuShade));
            Ui.Fill(overMenu.rectTransform);
            overMenu.raycastTarget = false;

            MenuKit.HeadStrip(t, Strip);
            crumb = S.Label(t, "Crumb", Fc.Text, Label, S.Dim, Edge, 0, 900, Strip);
            title = S.Label(t, "Title", Fc.TextMedium, Label, S.White, Edge, 0, 600, Strip);
            statusText = S.Label(t, "Status", Fc.Text, Compact.Caption, S.Dim, ScreenW - Edge - 700, 0, 700, Strip, 0f, TextAlignmentOptions.MidlineRight);
            tabRow = MenuKit.TL(t, "SettingsTabs", 0, 0, ScreenW, Strip);
            deviceRow = MenuKit.TL(t, "DeviceTabs", 0, 0, ScreenW, Strip);
            float dx = 0;
            foreach (string dev in new[] { "Keyboard and mouse", "Joystick", "Gamepad" })
            {
                bool here = devTabs.Count == 0;
                devTabs.Add(MakeTab(deviceRow, dev, ref dx, () => { if (!here) ControlMapper(); }));
                devTabs[devTabs.Count - 1].on = here;
            }

            controlsPage = MenuKit.TL(t, "OptionsPage", 0, 0, 10, 10);
            bindingsPage = MenuKit.TL(t, "BindingsPage", 0, 0, 10, 10);
            BuildOptionsPage(controlsPage);
            BuildBindings(bindingsPage);

            keys = new KeyStrip(t, "Back", Back);
            applyB = HangarScreen.MakeBtn(t, "Apply", 0, GoY, GoH, "APPLY", true, Apply, padding: 48f, loose: true);
            MenuKit.Move(applyB.rt, ScreenW - Edge - applyB.rt.sizeDelta.x, GoY, applyB.rt.sizeDelta.x, GoH);
            resetB = HangarScreen.MakeBtn(t, "Reset", 0, GoY, GoH, "Reset", false, ResetShown, padding: 48f, loose: true);

            root.SetActive(false);
            Plugin.Log.LogInfo("Settings screen built.");
        }

        private static void ResetShown()
        {
            if (page == Page.Controls)
            {
                if (groupIndex < groups.Count) StageDefault(groups[groupIndex]);
                return;
            }
            foreach (BindRow r in BindModel.Rows) BindModel.ResetRow(r);
            BindModel.KeepBoth.Clear();
            Changed();
            Say("All keys set to defaults. Apply to save");
        }

        /// <summary>A tab in the strip at the top, as wide as its word.</summary>
        private static Tab MakeTab(Transform parent, string label, ref float x, Action click)
        {
            var tb = new Tab { ui = K.MakeTab(parent, label, ref x, 0, Strip, click) };
            return tb;
        }

        // ---------- layout (on change) ----------

        private static void Layout()
        {
            bool options = page == Page.Controls;
            controlsPage.gameObject.SetActive(options);
            bindingsPage.gameObject.SetActive(!options);
            tabRow.gameObject.SetActive(options);
            deviceRow.gameObject.SetActive(!options);
            crumb.text = options ? "Menu /" : "Settings / Controls /";
            title.text = options ? "Settings" : "Key bindings";
            float x = Edge + S.Width(crumb) + 16f;
            title.rectTransform.anchoredPosition = new Vector2(x, 0);
            x += S.Width(title) + 48f;
            tabRow.anchoredPosition = deviceRow.anchoredPosition = new Vector2(x, 0);

            if (options) LayoutOptions(); else LayoutBindings();
        }

        private static void LayoutSettingsTabs()
        {
            if (!tabsStale) return;
            tabsStale = false;
            foreach (Tab tb in tabs) UnityEngine.Object.Destroy(tb.ui.bg.gameObject);
            tabs.Clear();
            float x = 0;
            var list = hostTabs.Count > 0 ? hostTabs.ToList()
                : Enumerable.Range(0, TabLabels.Length).Select(i => (btn: (SettingsMenuButton)null, label: TabLabels[i], tab: (STab?)(STab)i)).ToList();
            if (!list.Any(h => h.tab == STab.Mods)) list.Add((null, TabLabels[(int)STab.Mods], STab.Mods)); // NOWT's own tab, not one of the game's
            foreach (var ht in list)
            {
                SettingsMenuButton b = ht.btn;
                STab? st = ht.tab;
                Tab tb = MakeTab(tabRow, ht.label, ref x, () =>
                {
                    if (st.HasValue && !failedTabs.Contains(st.Value)) { if (st.Value != tab) SetTab(st.Value); }
                    else if (b != null) OpenHostTab(b);
                });
                tb.id = st;
                tabs.Add(tb);
            }
        }

        // ---------- paint (every frame: values, hover, listening) ----------

        private static void Paint()
        {
            bool options = page == Page.Controls;
            foreach (Tab tb in options ? tabs : devTabs) K.PaintTab(tb.ui, tb.on);

            Group cur = groups.Count > 0 ? groups[Mathf.Clamp(groupIndex, 0, groups.Count - 1)] : null;
            bool showReset = !options || (cur != null && HasDefaults(cur));
            if (resetB.rt.gameObject.activeSelf != showReset) resetB.rt.gameObject.SetActive(showReset);
            float rw = HangarScreen.Relabel(resetB, options ? "Reset this group" : "Reset all keys");
            resetB.rt.anchoredPosition = new Vector2(applyB.rt.anchoredPosition.x - Gap - rw, -GoY);
            keys.Paint();
            HangarScreen.Paint(resetB, true);
            HangarScreen.Paint(applyB, Dirty);
            Ui.SetText(statusText, StatusLine(options));

            if (options) PaintOptions(); else PaintBindings();
        }

        private static string StatusLine(bool options)
        {
            if (Time.unscaledTime < statusUntil) return Tinted(status, S.White);
            string saved = Dirty ? Tinted("Unsaved changes", S.White) : Tinted("All saved", S.Dim);
            if (options) return saved;
            int clashes = BindModel.ClashTotal;
            return (clashes > 0 ? Tinted($"{clashes} conflict{(clashes == 1 ? "" : "s")}", S.Red) : Tinted("No conflicts", S.Dim)) + "    " + saved;
        }

        private static string Tinted(string text, Color c) => $"<color={Ui.Hex(c)}>{text}</color>";
    }

    /// <summary>The game's settings tabs open the NOWT settings screen instead (also the default tab the menu opens on).</summary>
    [HarmonyPatch(typeof(SettingsMenu), nameof(SettingsMenu.OpenMenu))]
    internal static class SettingsOpenMenuPatch
    {
        private static bool Prefix(SettingsMenu __instance, SettingsMenuButton button)
        {
            if (!SettingsScreen.Usable || button == null || button.MenuPrefab == null) return true;
            if (!SettingsScreen.Handles(button.MenuPrefab) || SettingsScreen.TabFailed(button.MenuPrefab)) return true;
            SettingsScreen.Open(__instance, button.MenuPrefab);
            return !SettingsScreen.IsOpen; // failed to open: let the game's own tab open
        }
    }
}

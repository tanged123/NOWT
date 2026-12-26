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
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Style C Settings (design canvas "NOWT Main Menu": artboards Controls, Gameplay, Audio, Graphics, HUD,
    /// Social, Accessibility and Bindings). Opens in place of the game's settings menu wherever it is (main menu,
    /// pause menu, the NOWT menu world), on the tab the game asked for. Only options the game's own tabs show
    /// (screens/base-game-settings.md), plus NOWT's on Controls; changes are staged until Apply. A tab this
    /// screen doesn't know hands back to the game's settings menu.
    ///
    /// Key Bindings: the game's keyboard and mouse binds (Rewired) and NOWT's keys, see BindModel. Joystick
    /// and Gamepad open the game's binding editor. The tabs' option lists are in SettingsTabs.cs.
    /// </summary>
    internal static partial class SettingsScreen
    {
        // ---------- options ----------

        private enum Kind { Toggle, Slider, Key, Select, Button, Color, Text, Entry, Note, Heading }

        private abstract class Opt
        {
            public string Label, Desc;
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
        private static readonly string[] TabLabels = { "CONTROLS", "GAMEPLAY", "AUDIO", "GRAPHICS", "HUD", "SOCIAL", "ACCESSIBILITY", "MODS" };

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
            conflictsGroup.Opts.Add(new ActOpt { Kind = Kind.Note, Desc = "Each of these keys does several jobs at once. Click a key and press a new one to move that job (Esc cancels), then Apply. Keep both on purpose from Edit Key Bindings." });
            foreach (var (slot, binds) in byKey.OrderBy(x => x.slot.Text, StringComparer.OrdinalIgnoreCase))
            {
                conflictsGroup.Opts.Add(new ActOpt { Kind = Kind.Heading, Label = $"{slot.Text}  ·  {binds.Count} jobs" });
                foreach (var (row, i) in binds)
                {
                    string src = row.Mod ?? (row.IsNowt ? "NOWT" : "Game");
                    string where = row.Group == BindModel.OtherMods || row.Group == "NOWT" ? "" : " · " + row.Group;
                    conflictsGroup.Opts.Add(new KeyOpt
                    {
                        Row = row, Slot = i, Kind = Kind.Key, Nowt = row.IsOurs,
                        Label = row.Mod != null ? row.Label.Substring(row.Mod.Length + 2) + (row.Hold ? " (hold)" : "") : row.Label + (row.Hold ? " (hold)" : ""),
                        Desc = src + where + (row.Mod != null ? " · read straight from the keyboard" : ""),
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
                        hostTabs.Add((b, t.HasValue ? TabLabels[(int)t.Value] : b.MenuPrefab.name.Replace("Menu", "").ToUpperInvariant(), t));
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
                if (root == null) Build();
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
            if (groupScroll != null) { groupScroll.StopMovement(); groupContent.anchoredPosition = Vector2.zero; }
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
                Plugin.Log.LogError($"Controls screen error, using the game's from now on: {e}");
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
                Say("UNSAVED CHANGES · BACK AGAIN TO DISCARD", 4f);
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
            Say("SAVED");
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
                if (err != null) Say(err.ToUpperInvariant());
                Changed();
            });
        }

        private static void ListenBind(BindRow r, int slot)
        {
            if (r.IsNowt && slot > 0) { Say("NOWT KEYS TAKE ONE KEY"); return; }
            selected = r;
            listeningBind = (r, slot);
            KeyCapture.Begin(r, !r.IsNowt || r.Nowt.Shortcut, () => OverListening(), wheel: !r.IsNowt || r.Nowt.Text, onDone: (k, m) =>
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
        private static TextMeshProUGUI crumb, title, statusText;
        private static HangarScreen.SBtn backB, applyB, resetB;
        private static Hit headBackHit;
        private static Image headBack, overMenu;
        private static TMP_InputField search;

        private class Tab { public Image bg, bar; public TextMeshProUGUI label; public Hit hit; public bool on; public STab? id; }
        private static readonly List<Tab> tabs = new List<Tab>(), devTabs = new List<Tab>();

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.SettingsScreen", 210);
            Transform t = root.transform;
            MenuKit.Clicks(t); // the world stays clear behind the boxes
            // the game's own main menu is a picture full of text, not a world: only that is darkened
            overMenu = Ui.Image(t, "OverMenu", new Color(0f, 0f, 0f, OverMenuShade));
            Ui.Fill(overMenu.rectTransform);
            overMenu.raycastTarget = false;
            MenuKit.Strips(t, 166, 968);

            // header
            headBack = MenuKit.Box(t, "HeadBack", 80, 44, 44, 44, MenuKit.Card);
            Chevron(headBack.transform, 22, 22, true, S.White, 1f);
            headBackHit = MenuKit.Hit(headBack, Back);
            headBack.gameObject.SetActive(false); // the boards have none: the footer's back button and Esc
            crumb = W(t, "Crumb", 13, S.Dim, 80, 30, 400, 50);
            title = W(t, "Title", 13, S.Gold, 300, 30, 900, 50);

            tabLine = NeonRule.Add(t, 80, 164, MenuKit.Right - 80).rectTransform; // the lit rule under the tabs
            settingsTabs = MenuKit.TL(t, "SettingsTabs", 80, 112, MenuKit.Right - 80, 52);
            deviceTabs = MenuKit.TL(t, "DeviceTabs", 80, 112, MenuKit.Right - 80, 52);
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
            search = MenuKit.Field(deviceTabs, MenuKit.Right - 440, 6, 360, 40, "Find an action or key");
            NeonField(search);
            var lens = MenuKit.TL(search.transform, "Lens", 12, 12, 16, 16);
            Ui.Label(lens, "o", 18, S.Dim, TextAlignmentOptions.Center, true).rectTransform.sizeDelta = new Vector2(16, 16);
            search.onValueChanged.AddListener(s => { query = s ?? ""; layoutDirty = true; });

            controlsPage = MenuKit.TL(t, "ControlsPage", 0, 0, MenuKit.Wide, 1080);
            bindingsPage = MenuKit.TL(t, "BindingsPage", 0, 0, MenuKit.Wide, 1080);
            BuildControls(controlsPage);
            BuildBindings(bindingsPage);

            // footer: ‹ BACK on the left, ESC BACK in the middle, RESET and APPLY on the right
            backB = HangarScreen.MakeBtn(t, "Back", 80, 980, 56, "‹ BACK", false, Back, size: 15f, shape: HangarScreen.Shape.Back);
            applyB = HangarScreen.MakeBtn(t, "Apply", 0, 980, 56, "APPLY", true, Apply, size: 15f);
            applyB.padL = applyB.padR = 42f;
            HangarScreen.Relabel(applyB, "APPLY ");
            HangarScreen.Relabel(applyB, "APPLY");
            MenuKit.Move(applyB.rt, MenuKit.Right - applyB.rt.sizeDelta.x, 980, applyB.rt.sizeDelta.x, 56);
            resetB = HangarScreen.MakeBtn(t, "Reset", 0, 980, 56, "RESET", false, () =>
            {
                if (page == Page.Controls) { if (groupIndex < groups.Count) StageDefault(groups[groupIndex]); }
                else { foreach (BindRow r in BindModel.Rows) BindModel.ResetRow(r); BindModel.KeepBoth.Clear(); Changed(); Say("ALL KEYS SET TO DEFAULTS · APPLY TO SAVE"); }
            }, size: 15f);
            Image escKey = NBtn(t, "EscKey", 0, 993, 56, 30, out Neon escN);
            escN.SetTube(S.Edge, S.Edge, 0f);
            W(escKey.transform, "K", 11, S.White, 0, 0, 56, 30, TextAlignmentOptions.Center, 0.08f).text = "ESC";
            var escL = W(t, "EscLabel", 12, S.Dim, 0, 980, 200, 56, TextAlignmentOptions.MidlineLeft, 0.18f);
            escL.text = "BACK";
            float ew = 56 + 10 + S.Width(escL);
            MenuKit.Move(escKey.rectTransform, (MenuKit.Wide - ew) / 2, 993, 56, 30);
            MenuKit.Move(escL.rectTransform, (MenuKit.Wide - ew) / 2 + 66, 980, 200, 56);
            statusText = W(t, "Status", 12, S.Dim, MenuKit.Right - 800, 30, 800, 50, TextAlignmentOptions.MidlineRight);

            root.SetActive(false);
            Plugin.Log.LogInfo("Controls screen built.");
        }

        private static Tab MakeTab(Transform parent, string label, ref float x)
        {
            var tb = new Tab();
            tb.bg = MenuKit.Box(parent, "Tab", x, 0, 10, 52, Color.clear);
            tb.label = W(tb.bg.transform, "Label", 13, S.Dim, 0, 0, 10, 52, TextAlignmentOptions.Center);
            tb.label.text = label;
            float w = S.Width(tb.label) + 40;
            tb.bg.rectTransform.sizeDelta = new Vector2(w, 52);
            tb.label.rectTransform.sizeDelta = new Vector2(w, 52);
            tb.bar = MenuKit.Box(tb.bg.transform, "Bar", 0, 49, w, 3, Color.clear);
            tb.hit = MenuKit.Hit(tb.bg, null);
            x += w + 8;
            return tb;
        }

        private static void PaintTab(Tab tb)
        {
            tb.bg.color = Color.clear;
            tb.label.color = tb.on ? S.Gold : tb.hit.hover ? S.White : S.Dim;
            tb.bar.color = Color.clear;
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

        private class GroupBtn { public Image bg, bar, warn; public Neon neon; public TextMeshProUGUI label, count, warnText; public Hit hit; }
        private class OptRow
        {
            public RectTransform rt;
            public TextMeshProUGUI label, desc, state, value, keyText, selText, chipText, btnText, btn2Text;
            public Image chip, line, track, knob, sFill, sThumb, keyBg, selPrev, selNext, selMid, btn, btn2, swatch, segOff, segOn;
            public Neon segOffN, segOnN, keyNeon, selPrevN, selNextN, btnNeon, btn2Neon;
            public TextMeshProUGUI segOffT, segOnT;
            public Hit offHit, onHit;
            public RectTransform toggle, slider, key, select, sTrack, color;
            public Hit toggleHit, sliderHit, keyHit, prevHit, nextHit, midHit, btnHit, btn2Hit;
            public GameObject keyFrame;
            public TMP_InputField field;
            public Mini[] hsv = new Mini[3];
            public Opt opt;
        }
        private class Mini { public RectTransform track; public Image fill, thumb; public TextMeshProUGUI value; public Hit hit; }
        private static ScrollRect optScroll, groupScroll;
        private static RectTransform groupView, groupContent;
        private static Image groupFade;
        private const float GroupViewMax = 680; // the group list and its box end above the footer (182 + 680 + 14 + 56 = 932)
        private static RectTransform optViewport;
        private static Image optFade;
        private static bool optMore;
        private static Opt armed;
        private static float armedUntil;
        private static readonly Dictionary<Opt, Vector3> hsvCache = new Dictionary<Opt, Vector3>();

        private static void ScrollTop()
        {
            if (optScroll == null) return;
            optScroll.StopMovement();
            optRowsRoot.anchoredPosition = Vector2.zero;
        }
        private class KeyRef { public Image bg; public TextMeshProUGUI key, action; public Hit hit; public BindRow row; public GameObject frame; }

        private static readonly List<GroupBtn> optGroupBtns = new List<GroupBtn>();
        private static readonly List<OptRow> optRows = new List<OptRow>();
        private static readonly List<KeyRef> keyRefs = new List<KeyRef>();
        private static RectTransform optPanel, optRowsRoot, keyPanel, editBinds;
        private static TextMeshProUGUI optTitle, optNote, editBindsDesc;
        private static Image editBindsBg;
        private static Neon editBindsNeon;
        private static RectTransform groupFrame;
        private static Hit editBindsHit;

        private static void BuildControls(Transform t)
        {
            // the group list scrolls when it runs past the footer (a long Mods list)
            Image gv = MenuKit.Box(t, "GroupView", 80, 196, 300, GroupViewMax, Color.clear);
            gv.raycastTarget = true;
            gv.gameObject.AddComponent<RectMask2D>();
            groupView = gv.rectTransform;
            groupContent = MenuKit.TL(gv.transform, "Groups", 0, 0, 300, GroupViewMax);
            groupScroll = gv.gameObject.AddComponent<ScrollRect>();
            groupScroll.content = groupContent;
            groupScroll.viewport = groupView;
            groupScroll.horizontal = false;
            groupScroll.movementType = ScrollRect.MovementType.Clamped;
            groupScroll.scrollSensitivity = 46f;
            groupFade = MenuKit.Box(t, "GroupMore", 80, 0, 300, 3, Neon.Faint(0.5f));
            groupFrame = NBox(t, "GroupFrame", 64, 182, 332, 100, out _, Cut).rectTransform; // the cut box round the group list
            groupFrame.SetAsFirstSibling();
            for (int i = 0; i < 8; i++) optGroupBtns.Add(MakeGroupBtn(groupContent, i, 52, 56));
            editBindsBg = NBox(t, "EditBinds", 64, 0, 332, 110, out editBindsNeon);
            editBinds = editBindsBg.rectTransform;
            W(editBinds, "Label", 14, S.Gold, 20, 14, 300, 30).text = "KEY BINDINGS ›";
            editBindsHit = MenuKit.Hit(editBindsBg, () => SetPage(Page.Bindings));
            editBindsDesc = P(editBinds, "EditBindsDesc", 17, S.Dim, 20, 48, 292, 56);
            editBindsDesc.text = "Every key and mouse button, the game's and NOWT's, with conflicts flagged.";

            optPanel = NBox(t, "OptPanel", 424, 182, PW, 400, out _, Cut).rectTransform;
            optTitle = W(optPanel, "Title", 17, S.White, 30, 0, 700, 64);
            optNote = L(optPanel, "Note", 18, S.Dim, 30, 0, PW - 60, 64);
            Image vp = MenuKit.Box(optPanel, "Viewport", 0, 64, PW, 600, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            optViewport = vp.rectTransform;
            optRowsRoot = MenuKit.TL(vp.transform, "Rows", 0, 0, PW, 600);
            optScroll = vp.gameObject.AddComponent<ScrollRect>();
            optScroll.content = optRowsRoot;
            optScroll.viewport = optViewport;
            optScroll.horizontal = false;
            optScroll.movementType = ScrollRect.MovementType.Clamped;
            optScroll.scrollSensitivity = 46f;
            optFade = MenuKit.Box(optPanel, "More", 30, 0, PW - 60, 2, Neon.Faint(0.35f)); // "more below": only while the list can scroll further down
            for (int i = 0; i < 10; i++) optRows.Add(MakeOptRow(optRowsRoot));

            keyPanel = MenuKit.Box(t, "KeyPanel", MenuKit.Right - 512, 196, 512, 470, S.BoxBg).rectTransform;
            MenuKit.Box(keyPanel, "Bar", 0, 0, 4, 48, S.Gold);
            MenuKit.Box(keyPanel, "Rule", 0, 46, 512, 2, Neon.Line);
            L(keyPanel, "Title", 20, S.White, 14, 0, 200, 48).text = Spaced("IN FLIGHT", 0.1f);
            L(keyPanel, "Hint", 11, S.Dim, 200, 0, 296, 48, TextAlignmentOptions.MidlineRight).text = "CLICK A KEY TO REBIND";
            for (int i = 0; i < 14; i++)
            {
                var k = new KeyRef();
                k.bg = MenuKit.Box(keyPanel, "Key", 0, 0, 40, 28, MenuKit.KeyBg);
                k.key = L(k.bg.transform, "Text", 12, S.White, 0, 0, 40, 28, TextAlignmentOptions.Center);
                MenuKit.Box(k.bg.transform, "Edge", 0, 26, 400, 2, MenuKit.KeyEdge).rectTransform.anchorMax = new Vector2(1, 1);
                k.frame = MenuKit.Frame(k.bg.transform, S.Gold);
                k.action = L(keyPanel, "Action", 19, S.White, 158, 0, 340, 40, TextAlignmentOptions.MidlineLeft, false);
                KeyRef kk = k;
                k.hit = MenuKit.Hit(k.bg, () => { if (kk.row != null) { listenHit = kk.hit; ListenBind(kk.row, 0); } });
                keyRefs.Add(k);
            }
        }

        private static GroupBtn MakeGroupBtn(Transform t, int i, float h, float pitch)
        {
            var g = new GroupBtn();
            g.bg = MenuKit.Box(t, "Group", 80, 196 + i * pitch, 300, h, Color.clear);
            g.neon = Neon.Add(g.bg.transform, true, behind: true); // gold tube round the open group
            g.neon.enabled = false;
            g.bar = MenuKit.Box(g.bg.transform, "Bar", 0, 0, 4, h, Color.clear);
            g.label = L(g.bg.transform, "Label", 21, S.Body, 16, 0, 244, h);
            g.count = L(g.bg.transform, "Count", 17, S.Dim, 258, 0, 30, h, TextAlignmentOptions.MidlineRight);
            g.warn = MenuKit.Box(g.bg.transform, "Warn", 220, (h - 18) / 2, 28, 18, S.Red);
            g.warnText = L(g.warn.transform, "N", 11, S.Black, 0, 0, 28, 18, TextAlignmentOptions.Center);
            g.warn.gameObject.SetActive(false);
            g.hit = MenuKit.Hit(g.bg, null);
            return g;
        }

        private static OptRow MakeOptRow(Transform parent)
        {
            var r = new OptRow();
            r.rt = MenuKit.TL(parent, "Row", 0, 0, PW, 66);
            r.label = L(r.rt, "Label", 21, S.White, 30, 6, CX - 54, 36);
            r.chip = MenuKit.Box(r.rt, "Chip", 0, 14, 44, 16, MenuKit.A(S.Gold, 0.16f));
            r.chipText = L(r.chip.transform, "T", 10, S.Gold, 0, 0, 44, 16, TextAlignmentOptions.Center);
            r.chipText.text = Spaced("NOWT", 0.08f);
            r.desc = P(r.rt, "Desc", 17, S.Dim, 30, 37, CX - 54, 40);
            r.line = MenuKit.Box(r.rt, "Line", 30, 65, PW - 60, 1, RowLine);

            // toggle: OFF and ON segments, the picked one in a tube (gold for ON)
            r.toggle = MenuKit.TL(r.rt, "Toggle", PW - 30 - 152, 11, 152, 44);
            r.segOff = NBtn(r.toggle, "Off", 0, 4, 72, 36, out r.segOffN);
            r.segOffT = W(r.segOff.transform, "T", 11, S.Dim, 0, 0, 72, 36, TextAlignmentOptions.Center);
            r.segOffT.text = "OFF";
            r.segOn = NBtn(r.toggle, "On", 80, 4, 72, 36, out r.segOnN, true);
            r.segOnT = W(r.segOn.transform, "T", 11, S.Dim, 0, 0, 72, 36, TextAlignmentOptions.Center);
            r.segOnT.text = "ON";
            r.offHit = MenuKit.Hit(r.segOff, () => { if (r.opt != null && (bool)Value(r.opt)) { Stage(r.opt, false); Changed(); } });
            r.onHit = MenuKit.Hit(r.segOn, () => { if (r.opt != null && !(bool)Value(r.opt)) { Stage(r.opt, true); Changed(); } });

            // slider
            r.slider = MenuKit.TL(r.rt, "Slider", CX, 0, 300, 24);
            Image sh = MenuKit.Box(r.slider, "Hit", 0, 0, 190, 24, Color.clear);
            r.sTrack = sh.rectTransform;
            MenuKit.Box(r.slider, "Track", 0, 11, 190, 3, S.Edge);
            r.sFill = MenuKit.Box(r.slider, "Fill", 0, 10, 0, 4, S.Gold);
            r.sThumb = MenuKit.Box(r.slider, "Thumb", 0, 5, 14, 14, S.Gold);
            r.value = L(r.slider, "Value", 21, S.White, 200, -4, 108, 32, TextAlignmentOptions.MidlineRight);
            r.value.enableAutoSizing = true; r.value.fontSizeMin = 13; r.value.fontSizeMax = 21;
            r.sliderHit = MenuKit.Hit(sh, null);
            r.sliderHit.drag = e => SlideTo(r, e);

            // key
            r.keyBg = NBtn(r.rt, "Key", 0, 0, 64, 40, out r.keyNeon);
            r.key = r.keyBg.rectTransform;
            r.keyText = W(r.key, "Text", 12, S.White, 0, 0, 64, 40, TextAlignmentOptions.Center, 0.08f);
            r.keyFrame = MenuKit.Frame(r.key, S.Gold);
            r.keyFrame.SetActive(false);
            r.keyHit = MenuKit.Hit(r.keyBg, () => { if (r.opt != null) { listenHit = r.keyHit; ListenOpt(r.opt); } });

            // select
            r.select = MenuKit.TL(r.rt, "Select", CX, 0, 300, 44);
            r.selPrev = NBtn(r.select, "Prev", 2, 4, 36, 36, out r.selPrevN, true);
            Chevron(r.selPrev.transform, 18, 18, true, S.Gold, 0.8f);
            r.selMid = MenuKit.Box(r.select, "Mid", 44, 0, 212, 44, Color.clear);
            r.selText = L(r.selMid.transform, "Text", 21, S.White, 0, 0, 212, 44, TextAlignmentOptions.Center);
            r.selText.enableAutoSizing = true; r.selText.fontSizeMin = 13; r.selText.fontSizeMax = 21;
            r.selNext = NBtn(r.select, "Next", 262, 4, 36, 36, out r.selNextN, true);
            Chevron(r.selNext.transform, 18, 18, false, S.Gold, 0.8f);
            r.prevHit = MenuKit.Hit(r.selPrev, () => Cycle(r, -1));
            r.nextHit = MenuKit.Hit(r.selNext, () => Cycle(r, 1));
            r.midHit = MenuKit.Hit(r.selMid, () => Cycle(r, 1));

            // button (also the two block-list buttons: btn2 is PROFILE, btn is REMOVE)
            r.btn = NBtn(r.rt, "Button", CX, 0, 300, 44, out r.btnNeon);
            r.btnText = W(r.btn.transform, "Text", 12, S.White, 0, 0, 300, 44, TextAlignmentOptions.Center);
            r.btnHit = MenuKit.Hit(r.btn, () => Press(r));
            r.btn2 = NBtn(r.rt, "Button2", CX, 0, 140, 44, out r.btn2Neon);
            r.btn2Text = W(r.btn2.transform, "Text", 12, S.White, 0, 0, 140, 44, TextAlignmentOptions.Center);
            r.btn2Text.text = "PROFILE";
            r.btn2Hit = MenuKit.Hit(r.btn2, () => { if (r.opt?.Profile != null) r.opt.Profile(); });

            // text field (theme name, colour hex)
            r.field = MenuKit.Field(r.rt, CX, 0, 300, 44, "");
            NeonField(r.field);
            r.field.textViewport.offsetMin = new Vector2(14, 4);
            r.field.onEndEdit.AddListener(s => FieldDone(r, s));

            // colour: swatch, hex field (r.field) and hue / saturation / value sliders, 0-255 like the game's
            r.color = MenuKit.TL(r.rt, "Color", CX, 0, 300, 130);
            r.swatch = MenuKit.Box(r.color, "Swatch", 0, 0, 64, 36, Color.white);
            MenuKit.Frame(r.swatch.transform, MenuKit.A(S.White, 0.3f), 1f);
            string[] hsvNames = { "H", "S", "V" };
            for (int i = 0; i < 3; i++)
            {
                var m = new Mini();
                float y = 48 + i * 28;
                W(r.color, "N", 11, S.Dim, 0, y, 16, 24).text = hsvNames[i];
                Image mh = MenuKit.Box(r.color, "Hit", 20, y, 214, 24, Color.clear);
                m.track = mh.rectTransform;
                MenuKit.Box(r.color, "Track", 20, y + 11, 214, 3, S.Edge);
                m.fill = MenuKit.Box(r.color, "Fill", 20, y + 10, 0, 4, S.Gold);
                m.thumb = MenuKit.Box(r.color, "Thumb", 20, y + 5, 14, 14, S.Gold);
                m.value = L(r.color, "Value", 18, S.White, 240, y - 4, 60, 32, TextAlignmentOptions.MidlineRight);
                m.hit = MenuKit.Hit(mh, null);
                int c = i; Mini mm = m;
                m.hit.drag = e => SlideHsv(r, mm, c, e);
                r.hsv[i] = m;
            }
            return r;
        }

        private static void SlideTo(OptRow r, PointerEventData e)
        {
            Opt o = r.opt;
            if (o == null || !o.On || !RectTransformUtility.ScreenPointToLocalPointInRectangle(r.sTrack, e.position, e.pressEventCamera, out Vector2 p)) return;
            Rect rect = r.sTrack.rect;
            float f = Mathf.Clamp01((p.x - rect.xMin) / rect.width);
            float v = Mathf.Lerp(o.Min, o.Max, f);
            if (o.Step > 0) v = Mathf.Round((v - o.Min) / o.Step) * o.Step + o.Min;
            v = Mathf.Clamp(v, o.Min, o.Max);
            v = (float)Math.Round(v, 4);
            if (staged.TryGetValue(o, out object old) && old is float of && Mathf.Approximately(of, v)) return;
            Stage(o, v);
        }

        private static void Cycle(OptRow r, int d)
        {
            Opt o = r.opt;
            if (o == null || o.Options == null || o.Options.Length == 0) return;
            int v = ((int)Value(o) + d + o.Options.Length) % o.Options.Length;
            Stage(o, v);
            Changed();
        }

        private static void Press(OptRow r)
        {
            Opt o = r.opt;
            if (o == null || !o.On) return;
            if (o.Kind == Kind.Entry) { o.Remove?.Invoke(); return; }
            if (o.Twice && armed != o) { armed = o; armedUntil = Time.unscaledTime + 4f; return; }
            armed = null;
            try { o.Click?.Invoke(); }
            catch (Exception e) { Plugin.Log.LogWarning($"{o.Label}: {e}"); Say("THAT DIDN'T WORK · SEE THE LOG"); }
            layoutDirty = true;
        }

        private static void FieldDone(OptRow r, string s)
        {
            Opt o = r.opt;
            if (o == null || !o.On) return;
            if (o.Kind == Kind.Text)
            {
                s = (s ?? "").Trim();
                if ((s.Length > 0 || o.AllowEmpty) && s != (Value(o) as string ?? "")) { try { o.Commit?.Invoke(s); } catch (Exception e) { Plugin.Log.LogWarning($"{o.Label}: {e}"); } }
                layoutDirty = true;
                return;
            }
            if (o.Kind == Kind.Color)
            {
                string hex = (s ?? "").Trim().TrimStart('#');
                if (ColorUtility.TryParseHtmlString("#" + hex, out Color c) && (hex.Length == 6 || hex.Length == 8))
                {
                    if (hex.Length == 6) c.a = ((Color)Value(o)).a;
                    hsvCache.Remove(o);
                    Stage(o, c);
                    Changed();
                }
            }
        }

        private static Vector3 Hsv(Opt o)
        {
            if (hsvCache.TryGetValue(o, out Vector3 v)) return v;
            Color.RGBToHSV((Color)Value(o), out float h, out float s, out float b);
            return new Vector3(h, s, b);
        }

        private static void SlideHsv(OptRow r, Mini m, int comp, PointerEventData e)
        {
            Opt o = r.opt;
            if (o != null && !o.On) { Say("BUILT-IN THEME · PRESS NEW THEME TO EDIT A COPY"); return; }
            if (o == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(m.track, e.position, e.pressEventCamera, out Vector2 p)) return;
            Rect rect = m.track.rect;
            float f = Mathf.Round(Mathf.Clamp01((p.x - rect.xMin) / rect.width) * 255f) / 255f;
            Vector3 hsv = Hsv(o);
            hsv[comp] = f;
            hsvCache[o] = hsv;
            Color c = Color.HSVToRGB(hsv.x, hsv.y, hsv.z);
            c.a = ((Color)Value(o)).a;
            Stage(o, c);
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
            NBox(t, "GroupFrame", 64, 182, 332, 14 + BindModel.Groups.Length * 52 + 10, out _); // behind the group buttons
            for (int i = 0; i < BindModel.Groups.Length; i++) bindGroupBtns.Add(MakeGroupBtn(t, i, 48, 52));

            RectTransform panel = NBox(t, "List", 404, 196, BindW, 752, out _).rectTransform;
            listTitle = L(panel, "Title", 28, S.White, 22, 0, 500, 60);
            listNote = L(panel, "Note", 16, S.Dim, BindW - 440, 0, 418, 60, TextAlignmentOptions.MidlineRight, false);
            MenuKit.Box(panel, "Rule", 0, 58, BindW, 1, RowLine);
            L(panel, "ColA", 10, S.Dim, 22, 60, 300, 32).text = Spaced("ACTION", 0.1f);
            L(panel, "ColB", 10, S.Dim, BindW - 414, 60, 190, 32).text = Spaced("PRIMARY", 0.1f);
            L(panel, "ColC", 10, S.Dim, BindW - 212, 60, 190, 32).text = Spaced("SECONDARY", 0.1f);
            MenuKit.Box(panel, "Rule2", 0, 91, BindW, 1, MenuKit.A(S.White, 0.12f));

            Image vp = MenuKit.Box(panel, "Viewport", 0, 92, BindW, 660, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            bindContent = MenuKit.TL(vp.transform, "Content", 0, 0, BindW, 660);
            bindScroll = vp.gameObject.AddComponent<ScrollRect>();
            bindScroll.content = bindContent;
            bindScroll.viewport = vp.rectTransform;
            bindScroll.horizontal = false;
            bindScroll.movementType = ScrollRect.MovementType.Clamped;
            bindScroll.scrollSensitivity = 46f;
            emptyText = L(bindContent, "Empty", 20, S.Dim, 22, 30, 900, 40, TextAlignmentOptions.MidlineLeft, false);

            // detail
            detail = NBox(t, "Detail", MenuKit.Right - 452, 196, 452, 500, out _).rectTransform;
            MenuKit.Box(detail, "Rule", 0, 58, 452, 1, RowLine);
            dTitle = L(detail, "Title", 26, S.White, 14, 0, 300, 60);
            dCat = L(detail, "Cat", 11, S.Dim, 300, 0, 136, 60, TextAlignmentOptions.MidlineRight);
            dNote = P(detail, "Note", 17, S.Body, 18, 74, 416, 80);

            dListen = MenuKit.Box(detail, "Listen", 18, 0, 416, 120, MenuKit.A(S.Gold, 0.12f));
            MenuKit.Frame(dListen.transform, S.Gold);
            L(dListen.transform, "Big", 34, S.Gold, 0, 18, 416, 40, TextAlignmentOptions.Center).text = Spaced("PRESS A KEY", 0.1f);
            dListen1 = L(dListen.transform, "L1", 17, S.Body, 0, 60, 416, 22, TextAlignmentOptions.Center, false);
            dListen2 = L(dListen.transform, "L2", 11, S.Dim, 0, 88, 416, 18, TextAlignmentOptions.Center);
            dListen2.text = "ESC CANCELS";

            dCapsRow = MenuKit.TL(detail, "Caps", 18, 0, 416, 76);
            for (int i = 0; i < 2; i++)
            {
                dCapName[i] = L(dCapsRow, "Name", 10, S.Dim, i * 213, 0, 203, 16);
                dCapName[i].text = Spaced(i == 0 ? "PRIMARY" : "SECONDARY", 0.1f);
                dCaps[i] = MenuKit.Box(dCapsRow, "Cap", i * 213, 20, 203, 56, MenuKit.KeyBg);
                MenuKit.Box(dCaps[i].transform, "Edge", 0, 52, 203, 4, MenuKit.KeyEdge);
                dCapText[i] = L(dCaps[i].transform, "Text", 20, S.White, 0, 0, 203, 52, TextAlignmentOptions.Center);
            }

            dConflictBox = MenuKit.Box(detail, "Conflict", 18, 0, 416, 140, MenuKit.A(S.Red, 0.12f));
            MenuKit.Frame(dConflictBox.transform, MenuKit.A(S.Red, 0.6f), 1f);
            L(dConflictBox.transform, "Head", 11, S.Red, 14, 10, 300, 16).text = Spaced("KEY CONFLICT", 0.1f);
            dConflict = P(dConflictBox.transform, "Text", 18, S.White, 14, 30, 388, 60);
            dUnbind = MenuKit.Box(dConflictBox.transform, "Unbind", 14, 0, 250, 44, S.Red);
            dUnbindText = L(dUnbind.transform, "T", 18, S.Black, 12, 0, 230, 44);
            dKeep = MenuKit.Box(dConflictBox.transform, "Keep", 272, 0, 130, 44, MenuKit.KeyBg);
            L(dKeep.transform, "T", 18, S.White, 0, 0, 130, 44, TextAlignmentOptions.Center).text = "Keep both";
            MenuKit.Hit(dUnbind, UnbindOther);
            MenuKit.Hit(dKeep, KeepBoth);

            dButtons = MenuKit.TL(detail, "Buttons", 18, 0, 416, 44);
            dClear = MenuKit.Box(dButtons, "Clear", 0, 0, 204, 44, MenuKit.A(S.White, 0.06f));
            L(dClear.transform, "T", 18, S.Body, 14, 0, 180, 44).text = "Clear keys";
            dDefault = MenuKit.Box(dButtons, "Default", 212, 0, 204, 44, MenuKit.A(S.White, 0.06f));
            L(dDefault.transform, "T", 18, S.Body, 14, 0, 80, 44).text = "Default";
            dDefaultText = L(dDefault.transform, "V", 12, S.Dim, 80, 0, 112, 44, TextAlignmentOptions.MidlineRight);
            MenuKit.Hit(dClear, () => { if (selected != null) { KeyCapture.Cancel(); BindModel.Clear(selected); Changed(); } });
            MenuKit.Hit(dDefault, () => { if (selected != null) { KeyCapture.Cancel(); BindModel.ResetRow(selected); Changed(); } });
        }

        private static BindRowUi MakeBindRow()
        {
            var u = new BindRowUi();
            u.bg = MenuKit.Box(bindContent, "Row", 0, 0, BindW, 46, Color.clear);
            u.rt = u.bg.rectTransform;
            u.bar = MenuKit.Box(u.rt, "Bar", 0, 0, 4, 46, Color.clear);
            u.bar.rectTransform.anchorMin = new Vector2(0, 0); u.bar.rectTransform.anchorMax = new Vector2(0, 1);
            u.bar.rectTransform.offsetMin = new Vector2(0, 0); u.bar.rectTransform.offsetMax = new Vector2(4, 0);
            u.hit = MenuKit.Hit(u.bg, () => { KeyCapture.Cancel(); selected = u.row; layoutDirty = true; });
            u.label = L(u.rt, "Label", 20, S.White, 22, 4, 400, 38);
            u.holdChip = MenuKit.Box(u.rt, "Hold", 0, 15, 40, 16, MenuKit.A(S.White, 0.1f));
            L(u.holdChip.transform, "T", 10, S.Dim, 0, 0, 40, 16, TextAlignmentOptions.Center).text = Spaced("HOLD", 0.08f);
            u.nowtChip = MenuKit.Box(u.rt, "Nowt", 0, 15, 44, 16, MenuKit.A(S.Gold, 0.16f));
            L(u.nowtChip.transform, "T", 10, S.Gold, 0, 0, 44, 16, TextAlignmentOptions.Center).text = Spaced("NOWT", 0.08f);
            u.cat = L(u.rt, "Cat", 10, S.Faint, 0, 4, 200, 38);
            u.warn = L(u.rt, "Warn", 15, S.Red, 22, 36, BindW - 450, 20, TextAlignmentOptions.MidlineLeft, false);
            for (int i = 0; i < 2; i++)
            {
                var s = new SlotUi();
                s.bg = MenuKit.Box(u.rt, "Slot", BindW - (i == 0 ? 414 : 212), 5, 190, 36, MenuKit.KeyBg);
                s.edge = MenuKit.Box(s.bg.transform, "Edge", 0, 33, 190, 3, MenuKit.KeyEdge);
                s.text = L(s.bg.transform, "Text", 14, S.White, 12, 0, 150, 36);
                s.flag = L(s.bg.transform, "Flag", 15, S.Red, 160, 0, 20, 36, TextAlignmentOptions.MidlineRight);
                s.frame = MenuKit.Frame(s.bg.transform, S.Gold);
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
            crumb.text = ctl ? "MENU /" : "SETTINGS / CONTROLS /";
            title.text = ctl ? "SETTINGS" : "KEY BINDINGS";
            float cw = S.Width(crumb);
            MenuKit.Move(crumb.rectTransform, 80, 30, cw + 4, 50);
            MenuKit.Move(title.rectTransform, 80 + cw + 14, 30, 900, 50);

            if (ctl) LayoutControls(); else LayoutBindings();
        }

        private static void LayoutSettingsTabs()
        {
            if (!tabsStale) return;
            tabsStale = false;
            foreach (Tab tb in tabs) UnityEngine.Object.Destroy(tb.bg.gameObject);
            tabs.Clear();
            float x = 0;
            var list = hostTabs.Count > 0 ? hostTabs.ToList()
                : Enumerable.Range(0, TabLabels.Length).Select(i => (btn: (SettingsMenuButton)null, label: TabLabels[i], tab: (STab?)(STab)i)).ToList();
            if (!list.Any(h => h.tab == STab.Mods)) list.Add((null, TabLabels[(int)STab.Mods], STab.Mods)); // NOWT's own tab, not one of the game's
            foreach (var ht in list)
            {
                Tab tb = MakeTab(settingsTabs, ht.label, ref x);
                SettingsMenuButton b = ht.btn;
                STab? st = ht.tab;
                tb.id = st;
                tb.hit.click = () =>
                {
                    if (st.HasValue && !failedTabs.Contains(st.Value)) { if (st.Value != tab) SetTab(st.Value); }
                    else if (b != null) OpenHostTab(b);
                };
                tabs.Add(tb);
            }
        }

        private const float OptViewMax = 670; // the panel ends above the footer (182 + 64 + 670 + 48 = 964)

        private static void LayoutControls()
        {
            LayoutSettingsTabs();
            foreach (Tab tb in tabs) tb.on = tb.id.HasValue && tb.id.Value == tab;
            bool ctlTab = tab == STab.Controls;
            // groups
            float y = 0; // inside the scrolling group list
            while (optGroupBtns.Count < groups.Count) optGroupBtns.Add(MakeGroupBtn(groupContent, optGroupBtns.Count, 52, 56));
            for (int i = 0; i < optGroupBtns.Count; i++)
            {
                GroupBtn g = optGroupBtns[i];
                bool on = i < groups.Count;
                g.bg.gameObject.SetActive(on);
                if (!on) continue;
                g.label.text = Spaced(groups[i].Label, 0.04f);
                g.count.text = groups[i].Opts.Count(o => o.Kind != Kind.Note && o.Kind != Kind.Button && o.Kind != Kind.Heading).ToString();
                bool cg = IsConflictsGroup(i);
                if (cg) g.count.text = conflictKeys > 0 ? "" : "0";
                g.warn.gameObject.SetActive(cg && conflictKeys > 0);
                if (cg) g.warnText.text = conflictKeys.ToString();
                int idx = i;
                g.hit.click = () => { KeyCapture.Cancel(); armed = null; groupIndex = idx; layoutDirty = true; ScrollTop(); };
                MenuKit.Move(g.bg.rectTransform, 0, y, 300, 52);
                y += 56;
            }
            float listH = Mathf.Max(0, y - 4);
            float gvh = Mathf.Min(listH, GroupViewMax);
            groupContent.sizeDelta = new Vector2(300, listH);
            groupView.sizeDelta = new Vector2(300, gvh);
            groupFade.rectTransform.anchoredPosition = new Vector2(80, -(196 + gvh + 5));
            groupFade.gameObject.SetActive(listH > GroupViewMax + 1);
            MenuKit.Move(groupFrame, 64, 182, 332, gvh + 14 + Cut);
            y = 182 + gvh + 14 + Cut; // the Key Bindings box sits under the list
            editBinds.gameObject.SetActive(ctlTab);
            MenuKit.Move(editBinds, 64, y + 22, 332, 110);

            // options
            Group grp = groups.Count > 0 ? groups[Mathf.Clamp(groupIndex, 0, groups.Count - 1)] : null;
            optTitle.text = Spaced(grp?.Label.ToUpperInvariant() ?? TabLabels[(int)tab], 0.08f);
            optNote.text = grp?.Note ?? "";
            float tw = S.Width(optTitle);
            MenuKit.Move(optNote.rectTransform, 30 + tw + 24, 0, Mathf.Max(10, PW - 60 - tw - 24), 64);
            int n = grp?.Opts.Count ?? 0;
            while (optRows.Count < n) optRows.Add(MakeOptRow(optRowsRoot));
            float ry = 0;
            for (int i = 0; i < optRows.Count; i++)
            {
                OptRow r = optRows[i];
                Opt o = i < n ? grp.Opts[i] : null;
                r.opt = o;
                r.rt.gameObject.SetActive(o != null);
                if (o == null) continue;
                ry += LayoutRow(r, o, ry);
            }
            optRowsRoot.sizeDelta = new Vector2(PW, ry);
            float vh = Mathf.Min(ry, OptViewMax);
            optViewport.sizeDelta = new Vector2(PW, vh);
            optPanel.sizeDelta = new Vector2(PW, 64 + vh + Cut - 8);
            optFade.rectTransform.anchoredPosition = new Vector2(30, -(64 + vh + 4));
            optMore = ry > OptViewMax + 1;

            keyPanel.gameObject.SetActive(false); // the boards have no in-flight key list: NOWT's keys are on Mods
        }

        /// <summary>Place one option row at y; returns its height.</summary>
        private static float LayoutRow(OptRow r, Opt o, float y)
        {
            if (o.Kind == Kind.Heading) return LayoutHeading(r, o, y);
            r.label.fontSize = 21;
            bool note = o.Kind == Kind.Note;
            float lx = o.Indent ? 58 : 30;
            bool hasLabel = !string.IsNullOrEmpty(o.Label);
            r.label.gameObject.SetActive(hasLabel);
            float lw = 0;
            if (hasLabel)
            {
                r.label.text = o.Label;
                lw = Mathf.Min(r.label.GetPreferredValues(o.Label).x + 4, CX - 24 - lx);
                MenuKit.Move(r.label.rectTransform, lx, 6, lw, 36);
            }
            r.chip.gameObject.SetActive(false); // no NOWT chips: NOWT's options have their own groups on Mods
            r.chip.rectTransform.anchoredPosition = new Vector2(lx + lw + 8, -14);
            float dw = note ? PW - 30 - lx : CX - 24 - lx;
            string desc = o.Desc ?? "";
            r.desc.text = desc;
            float dh = MenuKit.Height(r.desc, desc, dw);
            float dy = hasLabel ? 40 : 16;
            MenuKit.Move(r.desc.rectTransform, lx, dy, dw, dh + 4);
            r.desc.color = note ? S.Body : S.Dim;
            float h = note ? dy + dh + 16 : Mathf.Max(72, dy + dh + 12);
            if (o.Kind == Kind.Color) h = Mathf.Max(h, 156);
            MenuKit.Move(r.rt, 0, y, PW, h);
            MenuKit.Move(r.line.rectTransform, 30, h - 1, PW - 60, 1);

            r.toggle.gameObject.SetActive(o.Kind == Kind.Toggle);
            r.slider.gameObject.SetActive(o.Kind == Kind.Slider);
            r.key.gameObject.SetActive(o.Kind == Kind.Key);
            r.select.gameObject.SetActive(o.Kind == Kind.Select);
            r.btn.gameObject.SetActive(o.Kind == Kind.Button || o.Kind == Kind.Entry);
            r.btn2.gameObject.SetActive(o.Kind == Kind.Entry && o.Profile != null);
            r.field.gameObject.SetActive(o.Kind == Kind.Text || o.Kind == Kind.Color);
            r.color.gameObject.SetActive(o.Kind == Kind.Color);
            float my = (h - 44) / 2;
            MenuKit.Move(r.toggle, PW - 30 - 152, my, 152, 44);
            MenuKit.Move(r.slider, CX - 8, (h - 24) / 2, 300, 24);
            MenuKit.Move(r.select, CX - 8, my, 300, 44);
            r.key.anchoredPosition = new Vector2(r.key.anchoredPosition.x, -(h - 40) / 2);
            if (o.Kind == Kind.Entry)
            {
                MenuKit.Move(r.btn2.rectTransform, CX - 8, my, 146, 44);
                MenuKit.Move(r.btn2Text.rectTransform, 0, 0, 146, 44);
                MenuKit.Move(r.btn.rectTransform, CX + 146, my, 146, 44);
                MenuKit.Move(r.btnText.rectTransform, 0, 0, 146, 44);
            }
            else
            {
                MenuKit.Move(r.btn.rectTransform, CX - 8, my, 300, 44);
                MenuKit.Move(r.btnText.rectTransform, 0, 0, 300, 44);
            }
            if (o.Kind == Kind.Text)
            {
                MenuKit.Move((RectTransform)r.field.transform, CX - 8, my, 300, 44);
                if (!r.field.isFocused) r.field.SetTextWithoutNotify(Value(o) as string ?? "");
                r.field.interactable = o.On;
            }
            if (o.Kind == Kind.Color)
            {
                MenuKit.Move(r.color, CX - 8, 14, 300, 130);
                MenuKit.Move((RectTransform)r.field.transform, CX + 66, 14, 226, 36);
                r.field.interactable = o.On;
            }
            return h;
        }

        /// <summary>A section heading inside a group (a mod's cfg sections on the Mods tab).</summary>
        private static float LayoutHeading(OptRow r, Opt o, float y)
        {
            const float h = 48;
            r.label.gameObject.SetActive(true);
            r.label.fontSize = 16;
            r.label.text = Spaced((o.Label ?? "").ToUpperInvariant(), 0.12f);
            MenuKit.Move(r.label.rectTransform, 30, 16, PW - 60, 32);
            r.chip.gameObject.SetActive(false);
            r.desc.text = "";
            r.toggle.gameObject.SetActive(false);
            r.slider.gameObject.SetActive(false);
            r.key.gameObject.SetActive(false);
            r.select.gameObject.SetActive(false);
            r.btn.gameObject.SetActive(false);
            r.btn2.gameObject.SetActive(false);
            r.field.gameObject.SetActive(false);
            r.color.gameObject.SetActive(false);
            MenuKit.Move(r.rt, 0, y, PW, h);
            MenuKit.Move(r.line.rectTransform, 30, h - 1, PW - 60, 1);
            return h;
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
                u.label.rectTransform.sizeDelta = new Vector2(lw, 38);
                float cx = 22 + lw + 8;
                u.holdChip.gameObject.SetActive(r.Hold);
                if (r.Hold) { u.holdChip.rectTransform.anchoredPosition = new Vector2(cx, -15); cx += 48; }
                u.nowtChip.gameObject.SetActive(r.IsOurs);
                if (r.IsOurs) { u.nowtChip.rectTransform.anchoredPosition = new Vector2(cx, -15); cx += 52; }
                u.cat.gameObject.SetActive(q.Length > 0);
                u.cat.text = r.Group.ToUpperInvariant();
                MenuKit.Move(u.cat.rectTransform, cx, 4, Mathf.Max(10, BindW - 426 - cx), 38);
                string warn = WarnText(r);
                u.warn.gameObject.SetActive(warn != null);
                u.warn.text = warn ?? "";
                float h = warn != null ? 62 : 46;
                MenuKit.Move(u.rt, 0, y, BindW, h);
                MenuKit.Move(u.label.rectTransform, 22, warn != null ? 0 : 4, lw, 38);
                u.holdChip.rectTransform.anchoredPosition = new Vector2(u.holdChip.rectTransform.anchoredPosition.x, warn != null ? -9 : -15);
                u.nowtChip.rectTransform.anchoredPosition = new Vector2(u.nowtChip.rectTransform.anchoredPosition.x, warn != null ? -9 : -15);
                foreach (SlotUi s in u.slots) s.bg.rectTransform.anchoredPosition = new Vector2(s.bg.rectTransform.anchoredPosition.x, -(h - 36) / 2);
                y += h;
            }
            bindContent.sizeDelta = new Vector2(BindW, Mathf.Max(660, y + 8));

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
            note += r.Mod != null ? $" Set by {r.Mod}; saved in its cfg file." : r.IsNowt ? " Set by NOWT; saved in its cfg file." : " Saved in the game's own bindings.";
            if (r.IsNowt) note += " One key.";
            dNote.text = note;
            float y = 74 + MenuKit.Height(dNote, note, 416) + 16;
            MenuKit.Move(dNote.rectTransform, 18, 74, 416, y - 74);

            bool listening = KeyCapture.Active && listeningBind.row == r;
            dListen.gameObject.SetActive(listening);
            if (listening)
            {
                dListen1.text = $"for the {(listeningBind.slot == 0 ? "primary" : "secondary")} key · a mouse button or the wheel works too";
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
                bool gameVsNowt = ((r.IsOurs && !other.IsNowt) || (other.IsOurs && !r.IsNowt)) && BindFixer.Frees(cs.Key);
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

            Group cur = groups.Count > 0 ? groups[Mathf.Clamp(groupIndex, 0, groups.Count - 1)] : null;
            bool showReset = !ctl || (cur != null && HasDefaults(cur));
            if (resetB.rt.gameObject.activeSelf != showReset) resetB.rt.gameObject.SetActive(showReset);
            string rl = ctl ? "RESET " + (cur?.Label.ToUpperInvariant() ?? "") : "RESET ALL TO DEFAULTS";
            float rw = HangarScreen.Relabel(resetB, rl);
            float rx = applyB.rt.anchoredPosition.x - 17 - rw;
            if (resetB.rt.anchoredPosition.x != rx) resetB.rt.anchoredPosition = new Vector2(rx, resetB.rt.anchoredPosition.y);
            HangarScreen.Paint(backB, true);
            HangarScreen.Paint(resetB, true);
            applyB.fill = Dirty ? 0.12f : 0f;
            HangarScreen.Paint(applyB, true);

            // status line
            int clashes = BindModel.ClashTotal;
            string s;
            if (Time.unscaledTime < statusUntil) s = $"<color={Ui.Hex(S.Gold)}>{status}</color>";
            else
            {
                string c = clashes > 0 ? $"<color={Ui.Hex(S.Red)}>{clashes} CONFLICT{(clashes == 1 ? "" : "S")}</color>" : $"<color={Ui.Hex(S.Dim)}>NO CONFLICTS</color>";
                string d = Dirty ? $"<color={Ui.Hex(S.Gold)}>UNSAVED CHANGES</color>" : $"<color={Ui.Hex(S.Dim)}>ALL SAVED</color>";
                s = (ctl ? "" : c + "    ") + d;
            }
            Ui.SetText(statusText, s);

            if (ctl) PaintControls(); else PaintBindings();
        }

        private static void PaintGroup(GroupBtn g, bool on)
        {
            if (g.neon.enabled != on) g.neon.enabled = on;
            g.bg.color = !on && g.hit.hover ? MenuKit.A(S.White, 0.05f) : Color.clear;
            g.bar.color = Color.clear;
            g.label.color = on || g.hit.hover ? S.White : S.Body;
        }

        /// <summary>The Conflicts group is gold, a gold tube when open.</summary>
        private static void PaintConflictsGroup(GroupBtn g, bool on)
        {
            if (g.neon.enabled != on) g.neon.enabled = on;
            g.bg.color = MenuKit.A(S.Gold, on ? 0.12f : g.hit.hover ? 0.10f : 0.05f);
            g.bar.color = Color.clear;
            g.label.color = S.Gold;
        }

        private static void PaintControls()
        {
            bool more = optMore && optScroll.verticalNormalizedPosition > 0.005f;
            if (optFade.gameObject.activeSelf != more) optFade.gameObject.SetActive(more);
            for (int i = 0; i < optGroupBtns.Count && i < groups.Count; i++)
            {
                if (IsConflictsGroup(i)) PaintConflictsGroup(optGroupBtns[i], i == groupIndex);
                else PaintGroup(optGroupBtns[i], i == groupIndex);
            }
            editBindsNeon.SetGold(editBindsHit.hover);

            foreach (OptRow r in optRows)
            {
                Opt o = r.opt;
                if (o == null || !r.rt.gameObject.activeSelf) continue;
                bool en = o.On;
                r.label.color = en ? S.White : S.Faint;
                switch (o.Kind)
                {
                    case Kind.Heading:
                        r.label.color = S.Gold;
                        break;
                    case Kind.Button:
                    {
                        bool arm = armed == o;
                        Ui.SetText(r.btnText, arm ? "PRESS AGAIN" : (o.BtnText ?? o.Label).ToUpperInvariant());
                        r.btnText.color = !en ? S.Faint : o.Twice ? S.Red : S.White;
                        PaintNeon(r.btn, r.btnNeon, false, r.btnHit.hover, en, o.Twice ? S.Red : (Color?)null);
                        if (arm) r.btnNeon.SetFill(MenuKit.A(S.Red, 0.25f));
                        break;
                    }
                    case Kind.Entry:
                    {
                        Ui.SetText(r.btnText, "REMOVE");
                        r.btnText.color = S.Red;
                        PaintNeon(r.btn, r.btnNeon, false, r.btnHit.hover, true, S.Red);
                        PaintNeon(r.btn2, r.btn2Neon, false, r.btn2Hit.hover);
                        break;
                    }
                    case Kind.Color:
                    {
                        Color c = (Color)Value(o);
                        Color cs = c; cs.a = 1f;
                        r.swatch.color = cs;
                        if (!r.field.isFocused && r.field.text != "#" + ColorUtility.ToHtmlStringRGB(c)) r.field.SetTextWithoutNotify("#" + ColorUtility.ToHtmlStringRGB(c));
                        Vector3 hsv = Hsv(o);
                        for (int i = 0; i < 3; i++)
                        {
                            Mini m = r.hsv[i];
                            float f = hsv[i];
                            m.fill.rectTransform.sizeDelta = new Vector2(214 * f, 4);
                            m.thumb.rectTransform.anchoredPosition = new Vector2(20 + 214 * f - 7, m.thumb.rectTransform.anchoredPosition.y);
                            m.thumb.color = !en ? S.Faint : m.hit.hover ? Neon.GoldCore : S.Gold;
                            m.fill.color = en ? S.Gold : S.Faint;
                            Ui.SetText(m.value, Mathf.RoundToInt(f * 255f).ToString());
                        }
                        break;
                    }
                    case Kind.Text:
                        r.field.textComponent.color = en ? S.White : S.Faint;
                        break;
                    case Kind.Toggle:
                    {
                        bool v = (bool)Value(o);
                        // the picked segment is in a tube: green OFF, gold ON; the other is plain text
                        if (r.segOffN.enabled != !v) r.segOffN.enabled = !v;
                        if (r.segOnN.enabled != v) r.segOnN.enabled = v;
                        if (!en) { r.segOffN.SetTube(Neon.Dark, Neon.Dark, 0f); r.segOnN.SetTube(Neon.Dark, Neon.Dark, 0f); }
                        else { r.segOffN.SetGold(false); r.segOnN.SetGold(true); }
                        r.segOffT.color = !en ? S.Faint : !v ? S.White : r.offHit.hover ? S.White : S.Dim;
                        r.segOnT.color = !en ? S.Faint : v ? S.Gold : r.onHit.hover ? S.White : S.Dim;
                        break;
                    }
                    case Kind.Slider:
                    {
                        float v = Convert.ToSingle(Value(o));
                        float f = o.Max > o.Min ? Mathf.Clamp01((v - o.Min) / (o.Max - o.Min)) : 0f;
                        r.sFill.rectTransform.sizeDelta = new Vector2(190 * f, 4);
                        r.sThumb.rectTransform.anchoredPosition = new Vector2(190 * f - 7, -5);
                        r.sThumb.color = !en ? S.Faint : r.sliderHit.hover ? Neon.GoldCore : S.Gold;
                        r.sFill.color = en ? S.Gold : S.Faint;
                        Ui.SetText(r.value, o.Fmt != null ? o.Fmt(v) : v.ToString("F" + o.Dec) + o.Unit);
                        break;
                    }
                    case Kind.Key:
                    {
                        bool listening = KeyCapture.Active && listeningOpt == o;
                        string keyName = o.Row != null ? o.Row.Slots.ElementAtOrDefault((o as KeyOpt)?.Slot ?? 0)?.Text : CfgKeyText(Value(o));
                        string txt = listening ? "PRESS A KEY…" : keyName ?? "—";
                        Ui.SetText(r.keyText, txt);
                        r.keyText.color = listening ? S.Gold : keyName != null && en ? S.White : S.Dim;
                        float w = Mathf.Max(106, r.keyText.GetPreferredValues(txt).x + 32);
                        r.key.sizeDelta = new Vector2(w, 40);
                        r.keyText.rectTransform.sizeDelta = new Vector2(w, 40);
                        r.key.anchoredPosition = new Vector2(PW - 30 - w, r.key.anchoredPosition.y);
                        PaintNeon(r.keyBg, r.keyNeon, listening, r.keyHit.hover, en);
                        break;
                    }
                    case Kind.Select:
                    {
                        int v = (int)Value(o);
                        Ui.SetText(r.selText, o.Options != null && v >= 0 && v < o.Options.Length ? o.Options[v] : v.ToString());
                        r.selText.color = en ? S.White : S.Faint;
                        PaintNeon(r.selPrev, r.selPrevN, true, r.prevHit.hover, en);
                        PaintNeon(r.selNext, r.selNextN, true, r.nextHit.hover, en);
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
                k.key.color = listening ? S.Gold : S.White;
                k.bg.color = listening ? MenuKit.A(S.Gold, 0.16f) : k.hit.hover && k.row != null ? MenuKit.A(S.White, 0.14f) : MenuKit.KeyBg;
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
                u.bg.color = sel ? Neon.Faint(0.12f) : u.hit.hover ? MenuKit.A(S.White, 0.04f) : Color.clear;
                u.bar.color = sel ? S.Gold : Color.clear;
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
                    s.text.color = listening ? S.Gold : b != null ? S.White : S.Faint;
                    s.bg.color = disabled ? Color.clear : listening ? MenuKit.A(S.Gold, 0.16f)
                        : s.hit.hover ? MenuKit.A(S.White, 0.14f) : b != null ? MenuKit.KeyBg : MenuKit.KeyEmpty;
                    s.edge.color = disabled ? Color.clear : MenuKit.KeyEdge;
                    s.frame.SetActive(listening || clash);
                    if (listening || clash) MenuKit.Recolor(s.frame, listening ? S.Gold : S.Red);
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
                dCapText[i].color = b != null && BindModel.Clashes(r, b).Count > 0 ? S.Red : b != null ? S.White : S.Faint;
            }
        }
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

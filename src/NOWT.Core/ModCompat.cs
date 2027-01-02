using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// Compatibility with other people's mods, all in one place. Each mod gets its own section below: what it is,
    /// how we find it, and what NOWT does differently while it is there. Mods are found by name at run time (no
    /// reference to their DLLs), so nothing changes when one isn't installed.
    /// To add a mod: a nested class with a <see cref="Plugin"/> for it and the properties the modules check.
    /// </summary>
    internal static class ModCompat
    {
        // ---------- key clashes ----------

        /// <summary>One of our keys that another mod also listens for.</summary>
        internal struct KeyClash
        {
            public KeyCode Key;
            public string Ours, Theirs; // "NOWT-MouseFlight: Free Look Key", "CNO-EVIL: Program2Key"
            public ConfigEntryBase OursEntry, TheirsEntry; // the settings, so a screen can rebind either
        }

        /// <summary>Mods whose own keys (read straight from the keyboard, so the game's Controls can't see them) we check against ours.</summary>
        private static IEnumerable<Plugin> KeyCheckedMods()
        {
            yield return CnoEvil.Mod;
            if (Overwatch.Installed) yield return Overwatch.Mod;
        }

        /// <summary>
        /// Our keys (every nowt.* plugin's KeyCode and shortcut settings) that a checked mod also binds. Nothing
        /// is changed: the player decides which to move. A shortcut counts by its main key, since the other mod
        /// fires on that key whatever modifiers are held.
        /// </summary>
        public static List<KeyClash> KeyClashes()
        {
            var clashes = new List<KeyClash>();
            var ours = new List<(KeyCode key, string name, ConfigEntryBase entry)>();
            foreach (var kv in Chainloader.PluginInfos)
                if (kv.Key.StartsWith("nowt.", StringComparison.OrdinalIgnoreCase))
                    ours.AddRange(Keys(kv.Value));
            if (ours.Count == 0) return clashes;
            foreach (Plugin mod in KeyCheckedMods())
            {
                if (!mod.Installed) continue;
                foreach (var theirs in Keys(mod.Info))
                    foreach (var mine in ours)
                        if (mine.key == theirs.key && !Overwatch.Settles(mine.entry, theirs.entry))
                            clashes.Add(new KeyClash { Key = mine.key, Ours = mine.name, Theirs = theirs.name, OursEntry = mine.entry, TheirsEntry = theirs.entry });
            }
            return clashes;
        }

        /// <summary>
        /// Every key setting (KeyCode or shortcut) of the checked mods that are installed, bound or not, so a
        /// screen can list and rebind them next to ours.
        /// </summary>
        public static IEnumerable<(string mod, ConfigEntryBase entry)> OtherModKeys()
        {
            foreach (Plugin mod in KeyCheckedMods())
            {
                if (!mod.Installed) continue;
                ConfigFile cfg = (mod.Info?.Instance as BaseUnityPlugin)?.Config;
                if (cfg == null) continue;
                foreach (var kv in cfg)
                    if (kv.Value.SettingType == typeof(KeyCode) || kv.Value.SettingType == typeof(KeyboardShortcut))
                        yield return (mod.Label, kv.Value);
            }
        }

        private static IEnumerable<(KeyCode key, string name, ConfigEntryBase entry)> Keys(BepInEx.PluginInfo info)
        {
            ConfigFile cfg = (info?.Instance as BaseUnityPlugin)?.Config;
            if (cfg == null) yield break;
            string mod = info.Metadata.Name;
            foreach (var kv in cfg)
            {
                KeyCode k = kv.Value is ConfigEntry<KeyCode> kc ? kc.Value
                    : kv.Value is ConfigEntry<KeyboardShortcut> ks ? ks.Value.MainKey
                    : KeyCode.None;
                if (k != KeyCode.None) yield return (k, $"{mod}: {kv.Key.Key}", kv.Value);
            }
        }

        // ---------- finding a mod ----------

        /// <summary>
        /// Another mod's BepInEx plugin, looked up on first use. Use it in a mission (not in Awake), so every
        /// plugin has loaded by then whatever the load order. Matches the GUID, the plugin name or the DLL name,
        /// in case a later version changes one. Logs once when the mod is found.
        /// </summary>
        internal sealed class Plugin
        {
            private readonly string guid, name, dll, label;
            private readonly Func<string> onFound;
            private bool looked;
            private BepInEx.PluginInfo info;

            /// <param name="onFound">The log line saying what NOWT does about it (read when the mod is found).</param>
            public Plugin(string guid, string name, string dll, string label, Func<string> onFound)
            {
                this.guid = guid; this.name = name; this.dll = dll; this.label = label; this.onFound = onFound;
            }

            public bool Installed => Info != null;

            /// <summary>The mod's name as players know it ("CNO-EVIL").</summary>
            public string Label => label;

            /// <summary>The plugin, or null when it isn't installed.</summary>
            public BepInEx.PluginInfo Info
            {
                get
                {
                    if (looked) return info;
                    looked = true;
                    try
                    {
                        foreach (var kv in Chainloader.PluginInfos)
                        {
                            var i = kv.Value;
                            string file = i?.Location != null ? Path.GetFileNameWithoutExtension(i.Location) : null;
                            if (Same(kv.Key, guid) || Same(i?.Metadata?.Name, name) || Same(file, dll))
                            {
                                info = i;
                                NowtCore.Log.LogInfo($"{label} {i?.Metadata?.Version} found: {onFound()}");
                                break;
                            }
                        }
                    }
                    catch (Exception e) { NowtCore.Log.LogWarning($"{label} check failed: {e.Message}"); }
                    return info;
                }
            }

            /// <summary>A type from the mod's own assembly, or null.</summary>
            public Type GetType(string fullName)
            {
                Assembly asm = Info?.Instance != null ? Info.Instance.GetType().Assembly : null;
                return asm?.GetType(fullName);
            }

            private static bool Same(string a, string b) => b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // =====================================================================================================

        /// <summary>
        /// UI Plus (github.com/deworadityapanji-ai/UIPlus) is a full HUD overhaul. When it is installed it owns
        /// the HUD: ours never builds, the game's HUD is left alone for UI Plus to restyle, and our message
        /// filters and throttle readout stand down. Mouse aim's crosshair stays, since UI Plus has nothing that
        /// shows the mouse-aim point.
        /// </summary>
        internal static class UiPlus
        {
            /// <summary>UI Plus's plugin ID (its assembly name; the project sets no other GUID).</summary>
            public const string Guid = "UIPlus";

            private static readonly Plugin plugin = new Plugin(Guid, "UI Plus", "UIPlus", "UI Plus", () =>
                NowtCore.Cfg.DeferToUiPlus.Value
                    ? "it runs the HUD; NOWT's HUD, game-HUD hiding, message filters and throttle readout are off. The mouse-aim crosshair stays."
                    : "'Defer To UI Plus' is off, so both HUDs may draw.");

            public static bool Installed => plugin.Installed;

            /// <summary>True when UI Plus is loaded and "Defer To UI Plus" is on.</summary>
            public static bool OwnsHud => NowtCore.Cfg.DeferToUiPlus.Value && Installed;
        }

        // =====================================================================================================

        /// <summary>
        /// Ground Control (RTS) adds a Commander view: a free RTS camera over the battle, entered and left with its
        /// Toggle Commander key (F8 by default) also while flying, with the player's aircraft holding its course
        /// meanwhile. Two things collide with NOWT:
        ///  - In the Commander view NOWT must not fly the aircraft, draw its HUD or take Esc, map or camera input.
        ///    Every NOWT module checks <see cref="CommanderActive"/> and stands down while it is true.
        ///  - Keys. Its Toggle Commander key works in flight and is F8 by default, the same as NOWT's mouse-aim
        ///    toggle; <see cref="ClaimsKey"/> tells NOWT to leave such a key to Ground Control (and logs it once).
        ///    Its in-RTS keys (H UI cycle, N night vision) only act in the Commander view, where NOWT stands down.
        /// Its CommanderModeController.IsActive and CommanderSettings.ToggleCommander are read by reflection, so a
        /// Ground Control update that renames one only turns the integration off (logged once).
        /// Off with "Ground Control Integration" (nowt.core.cfg).
        /// </summary>
        internal static class GroundControl
        {
            public const string Guid = "com.groundcontrol.rts";

            /// <summary>Theater Command, this modpack's fork: another name, the same classes.</summary>
            public const string TheaterCommandGuid = "com.theatercommand.rts";

            private static readonly Func<string> found = () => "NOWT stands down in its Commander view and leaves its Toggle Commander key to it.";
            private static readonly Plugin original = new Plugin(Guid, "Ground Control (RTS)", "GroundControlRts", "Ground Control", found);
            private static readonly Plugin fork = new Plugin(TheaterCommandGuid, "Theater Command", "TheaterCommand", "Theater Command", found);

            private static Plugin plugin => fork.Installed ? fork : original;

            private static bool looked, broken;
            private static Type controllerType;
            private static PropertyInfo isActiveProp, toggleKeyProp, missionProp;
            private static MethodInfo toggleMethod;
            private static UnityEngine.Object controller;
            private static float nextFind;
            private static int activeFrame = -1;
            private static bool active;
            private static string lastClaimLogged;

            /// <summary>Ground Control is loaded, readable, and the integration is on in settings.</summary>
            public static bool Enabled
            {
                get
                {
                    if (!NowtCore.Cfg.GroundControlIntegration.Value || !plugin.Installed) return false;
                    if (!looked) Look();
                    return !broken;
                }
            }

            /// <summary>True while Ground Control's Commander view is up (read once per frame).</summary>
            public static bool CommanderActive
            {
                get
                {
                    if (!Enabled) return false;
                    int f = Time.frameCount;
                    if (f == activeFrame) return active;
                    activeFrame = f;
                    active = ReadActive();
                    return active;
                }
            }

            /// <summary>The Commander view was just opened or closed: read it again this frame.</summary>
            public static void Refresh() => activeFrame = -1;

            /// <summary>This is the RTS mod's own code.</summary>
            public static bool Owns(Assembly a) => Enabled && a == controllerType.Assembly;

            /// <summary>This mission is made for the RTS mod: it has bases to build and an enemy commander.</summary>
            public static bool CommandMission
            {
                get
                {
                    if (!Enabled || missionProp == null || toggleMethod == null) return false;
                    try { return missionProp.GetValue(null) is bool b && b; }
                    catch (Exception e) { Fail("reading whether this is one of its missions", e); return false; }
                }
            }

            /// <summary>Opens or closes the Commander view, as its key does.</summary>
            public static void ToggleCommander()
            {
                if (!Enabled || toggleMethod == null) return;
                ReadActive(); // finds the controller
                if (controller == null) return;
                try { toggleMethod.Invoke(controller, null); }
                catch (Exception e) { Fail("opening its Commander view", e); }
            }

            /// <summary>Ground Control's Toggle Commander shortcut, or Empty if it can't be read.</summary>
            public static KeyboardShortcut ToggleCommanderKey
            {
                get
                {
                    if (!Enabled || toggleKeyProp == null) return KeyboardShortcut.Empty;
                    try { return toggleKeyProp.GetValue(null) is KeyboardShortcut k ? k : KeyboardShortcut.Empty; }
                    catch (Exception e) { Fail("reading its Toggle Commander key", e); return KeyboardShortcut.Empty; }
                }
            }

            /// <summary>
            /// True if this NOWT shortcut is also Ground Control's Toggle Commander key, which works in flight, so
            /// NOWT should leave it to Ground Control. Logs a hint once per clashing key.
            /// </summary>
            public static bool ClaimsKey(KeyboardShortcut nowtKey, string nowtAction)
            {
                if (nowtKey.MainKey == KeyCode.None || !Enabled) return false;
                KeyboardShortcut gc = ToggleCommanderKey;
                if (!SameShortcut(nowtKey, gc)) return false;
                string id = nowtAction + "|" + nowtKey;
                if (lastClaimLogged != id)
                {
                    lastClaimLogged = id;
                    NowtCore.Log.LogWarning($"{nowtKey} is Ground Control's Commander view key, so NOWT's {nowtAction} doesn't use it. " +
                        $"Give {nowtAction} another key in the NOWT settings (or F1), or change Ground Control's Toggle Commander key.");
                }
                return true;
            }

            private static bool SameShortcut(KeyboardShortcut a, KeyboardShortcut b)
            {
                if (a.MainKey == KeyCode.None || a.MainKey != b.MainKey) return false;
                return a.Modifiers.OrderBy(k => k).SequenceEqual(b.Modifiers.OrderBy(k => k));
            }

            private static void Look()
            {
                looked = true;
                controllerType = LoadedTypes.Find("GroundControlRts.CommanderModeController");
                isActiveProp = controllerType != null ? AccessTools.Property(controllerType, "IsActive") : null;
                toggleMethod = controllerType != null ? AccessTools.Method(controllerType, "Toggle") : null;
                Type gate = LoadedTypes.Find("GroundControlRts.CommanderFeatureGate");
                missionProp = gate != null ? AccessTools.Property(gate, "AdvancedFeaturesEnabled") : null;
                Type settings = LoadedTypes.Find("GroundControlRts.CommanderSettings");
                toggleKeyProp = settings != null ? AccessTools.Property(settings, "ToggleCommander") : null;
                if (controllerType == null || isActiveProp == null)
                {
                    broken = true;
                    NowtCore.Log.LogWarning($"Ground Control {plugin.Info?.Metadata?.Version} found, but its Commander view can't be read (renamed in an update?): " +
                        "NOWT won't stand down in the Commander view.");
                }
            }

            /// <summary>
            /// The mode controller, from the plugin's own field. A scene search comes second and must see hidden objects:
            /// it sits on BepInEx's manager object, which FindObjectOfType skips when BepInEx hides it (HideManagerGameObject).
            /// </summary>
            private static UnityEngine.Object FindController()
            {
                object instance = plugin.Info?.Instance;
                FieldInfo field = instance != null ? AccessTools.GetDeclaredFields(instance.GetType()).Find(f => f.FieldType == controllerType) : null;
                if (field?.GetValue(field.IsStatic ? null : instance) is UnityEngine.Object own && own != null) return own;
                UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(controllerType);
                return all.Length > 0 ? all[0] : null;
            }

            private static bool ReadActive()
            {
                try
                {
                    if (controller == null)
                    {
                        if (Time.unscaledTime < nextFind) return false;
                        nextFind = Time.unscaledTime + 1f; // it lives on its own object; look again at most once a second
                        controller = FindController();
                        if (controller == null) return false;
                    }
                    return isActiveProp.GetValue(controller) is bool b && b;
                }
                catch (Exception e) { Fail("reading whether its Commander view is up", e); return false; }
            }

            private static void Fail(string what, Exception e)
            {
                if (broken) return;
                broken = true;
                NowtCore.Log.LogWarning($"Ground Control integration off for this session: failed {what}: {e.Message}");
            }
        }

        // =====================================================================================================

        /// <summary>
        /// Overwatch (github.com/tommad/OVERWATCH) puts a voiced radio in the game: tower, AWACS, ground units and
        /// wingmen on four channels, which you answer by voice or with its radio menu. Its panel and captions become part
        /// of NOWT's HUD (OverwatchPanel, OverwatchCaptions), it stays quiet behind NOWT's main menu, and it makes way for
        /// NO Aces High's recorded lines (OverwatchMix). Its keys are checked against ours; the one that clashes out of
        /// the box, F10 (its radio menu, our flight telemetry recorder), is left to it.
        /// Off with "Overwatch Integration" (nowt.core.cfg).
        /// </summary>
        internal static class Overwatch
        {
            public const string Guid = "com.tommad.overwatch";

            private static readonly Plugin plugin = new Plugin(Guid, "Overwatch | Dynamic Radio Network", "Overwatch", "Overwatch", () =>
                "its captions and radio panel are part of NOWT's HUD, and it stays quiet behind NOWT's main menu.");

            private const string TelemetryKey = "Telemetry Key"; // NOWT-MouseFlight's setting
            private static KeyCode claimLogged;

            public static Plugin Mod => plugin;

            /// <summary>Overwatch is loaded and the integration is on in settings.</summary>
            public static bool Installed => NowtCore.Cfg.OverwatchIntegration.Value && plugin.Installed;

            /// <summary>One of its settings, or the fallback if it isn't there (it only binds them once its radio starts).</summary>
            public static T Option<T>(string section, string key, T fallback)
            {
                ConfigFile cfg = (plugin.Info?.Instance as BaseUnityPlugin)?.Config;
                return cfg != null && cfg.TryGetEntry(section, key, out ConfigEntry<T> e) ? e.Value : fallback;
            }

            private static KeyCode MenuKey => Option("DigitalRadio", "Open", KeyboardShortcut.Empty).MainKey;

            /// <summary>True if this NOWT key also opens Overwatch's radio menu, so NOWT leaves it alone. Logs that once per key.</summary>
            public static bool ClaimsKey(KeyCode ours, string action)
            {
                if (ours == KeyCode.None || !Installed || ours != MenuKey) return false;
                if (claimLogged != ours)
                {
                    claimLogged = ours;
                    NowtCore.Log.LogInfo($"{ours} opens Overwatch's radio menu, so NOWT's {action} doesn't use it. Give {action} another key in the NOWT settings to have both.");
                }
                return true;
            }

            /// <summary>A clash <see cref="ClaimsKey"/> already takes care of, so the player needn't be told.</summary>
            public static bool Settles(ConfigEntryBase ours, ConfigEntryBase theirs) =>
                ours.Definition.Key == TelemetryKey && theirs.Definition.Section == "DigitalRadio" && theirs.Definition.Key == "Open";
        }

        // =====================================================================================================

        /// <summary>
        /// NO Aces High (plugin NOAcesHigh) draws two HUD pieces of its own when UI Plus isn't there to host them:
        /// squadron health bars along the bottom of the screen and an ace threat gauge near the top centre, at
        /// spots set in its config (fractions of the screen). By default the bars run under NOWT's weapons panel,
        /// action log and minimap, and the gauge sits on NOWT's target camera. The gauge can be moved anywhere; placed
        /// along the bottom (over the minimap, say) it counts as a bottom piece like the bars. While a piece is showing, NOWT
        /// moves its own panels clear of it (see HudRoot's docks); NO Aces High's settings are never changed.
        ///
        /// It also plays an intro for each ace squadron. In single player (or with its multiplayer cinematic option)
        /// that intro cuts the camera away to the aces behind a title card; <see cref="IntroCinematic"/> is true for
        /// that stretch, and NOWT's HUD, crosshair and throttle readout stand down for it.
        ///
        /// Read by reflection only (HudLayoutBridge.Health / Threat places, SquadronHealth.Current, ThreatBar.Read,
        /// IntroDirector.Playing / CameraCut, and the camera on its nested camera state); a renamed member turns that part
        /// of the integration off with one warning.
        /// </summary>
        internal static class AcesHigh
        {
            public const string Guid = "NOAcesHigh";

            private static readonly Plugin plugin = new Plugin(Guid, "NO Aces High", "NOAcesHigh", "NO Aces High", () =>
                "its Aces menu is on NOWT's main menu, its threat gauge and health bars are part of NOWT's HUD, and that HUD stands down during its squadron intros.");

            /// <summary>NO Aces High is loaded and the integration is on in settings.</summary>
            public static bool Installed => NowtCore.Cfg.AcesHighIntegration.Value && plugin.Installed;

            /// <summary>Its version ("1.6.0"), or null.</summary>
            public static string Version => plugin.Info?.Metadata?.Version?.ToString();

            /// <summary>Only pieces in these bands (fraction of the screen height) can touch NOWT's panels.</summary>
            public const float BottomBand = 0.25f, TopBand = 0.3f;

            private static bool looked, broken;
            private static PropertyInfo healthPlace, threatPlace;
            private static MethodInfo healthCurrent, threatRead;
            private static FieldInfo placeX, placeY, placeScale, readingShow;
            private static PropertyInfo introPlaying, introCut;
            private static Type introDirector;
            private static bool introBroken;
            private static int introFrame = -1;
            private static bool introCinematic;

            private static int frame = -1;
            private static float healthTop, threatTop, threatBottom = 1f;

            public static bool Enabled
            {
                get
                {
                    if (!NowtCore.Cfg.AcesHighIntegration.Value || !plugin.Installed) return false;
                    if (!looked) Look();
                    return !broken;
                }
            }

            /// <summary>Top of the health bars while they show (fraction of screen height from the bottom), else 0.</summary>
            public static float HealthTop { get { Refresh(); return healthTop; } }

            /// <summary>Top of the threat gauge while it shows in the bottom band, anywhere across (fraction of screen
            /// height from the bottom), else 0. NOWT's bottom panels rise above it as they do for the health bars.</summary>
            public static float ThreatTop { get { Refresh(); return threatTop; } }

            /// <summary>Bottom of the threat gauge while it shows near the top centre (fraction from the bottom), else 1.</summary>
            public static float ThreatBottom { get { Refresh(); return threatBottom; } }

            /// <summary>True while a NO Aces High intro has the camera cut away to the aces (see
            /// <see cref="ForeignHudMath.AcesIntroCovers"/>). False without the mod or with the integration off.</summary>
            public static bool IntroCinematic
            {
                get
                {
                    int f = Time.frameCount;
                    if (f == introFrame) return introCinematic;
                    introFrame = f;
                    introCinematic = false;
                    if (!NowtCore.Cfg.AcesHighIntegration.Value || !plugin.Installed) return false;
                    if (!looked) Look();
                    if (introBroken) return false; // independent of the HUD-placement part
                    try
                    {
                        if (!(bool)introPlaying.GetValue(null) || !(bool)introCut.GetValue(null)) return false;
                        // The intro's camera state is a class nested in IntroDirector (IntroCameraState).
                        Type state = SceneSingleton<CameraStateManager>.i?.currentState?.GetType();
                        introCinematic = ForeignHudMath.AcesIntroCovers(true, true, state != null && state.DeclaringType == introDirector);
                    }
                    catch (Exception e)
                    {
                        introBroken = true;
                        NowtCore.Log.LogWarning($"NO Aces High intro can't be read ({e.Message}): NOWT's HUD stays up during its intros.");
                    }
                    return introCinematic;
                }
            }

            private static void Refresh()
            {
                int f = Time.frameCount;
                if (f == frame) return;
                frame = f;
                healthTop = 0f;
                threatTop = 0f;
                threatBottom = 1f;
                if (!Enabled) return;
                try
                {
                    if (healthCurrent.Invoke(null, null) != null)
                    {
                        object p = healthPlace.GetValue(null);
                        healthTop = ForeignHudMath.AcesHealthTop((float)placeY.GetValue(p), (float)placeScale.GetValue(p), rows: 1);
                    }
                    object reading = threatRead.Invoke(null, null);
                    if (reading != null && (bool)readingShow.GetValue(reading))
                    {
                        object p = threatPlace.GetValue(null);
                        float x = (float)placeX.GetValue(p), y = (float)placeY.GetValue(p), scale = (float)placeScale.GetValue(p);
                        if (y < BottomBand) // along the bottom, anywhere across: the bottom panels span the width
                            threatTop = ForeignHudMath.AcesThreatTop(y, scale);
                        else if (Mathf.Abs(x - 0.5f) < 0.2f) // only the centre of the top edge holds NOWT panels (target camera)
                            threatBottom = ForeignHudMath.AcesThreatBottom(y, scale);
                    }
                }
                catch (Exception e) { Fail(e); }
            }

            private static void Look()
            {
                looked = true;
                var info = plugin.Info;

                Type bridge = LoadedTypes.Find("NOAcesHigh.HudLayoutBridge");
                Type place = LoadedTypes.Find("NOAcesHigh.HudPlace");
                Type health = LoadedTypes.Find("NOAcesHigh.SquadronHealth");
                Type threat = LoadedTypes.Find("NOAcesHigh.ThreatBar");
                Type reading = threat != null ? AccessTools.Inner(threat, "Reading") : null;
                healthPlace = bridge != null ? AccessTools.Property(bridge, "Health") : null;
                threatPlace = bridge != null ? AccessTools.Property(bridge, "Threat") : null;
                healthCurrent = health != null ? AccessTools.Method(health, "Current") : null;
                threatRead = threat != null ? AccessTools.Method(threat, "Read") : null;
                placeX = place != null ? AccessTools.Field(place, "X") : null;
                placeY = place != null ? AccessTools.Field(place, "Y") : null;
                placeScale = place != null ? AccessTools.Field(place, "Scale") : null;
                readingShow = reading != null ? AccessTools.Field(reading, "Show") : null;

                Type director = LoadedTypes.Find("NOAcesHigh.IntroDirector");
                introDirector = director;
                introPlaying = director != null ? AccessTools.Property(director, "Playing") : null;
                introCut = director != null ? AccessTools.Property(director, "CameraCut") : null;
                if (introPlaying == null || introCut == null)
                {
                    introBroken = true;
                    NowtCore.Log.LogWarning($"NO Aces High {info.Metadata?.Version} found, but its intro can't be read (renamed in an update?): " +
                        "NOWT's HUD stays up during its intros.");
                }

                if (healthPlace == null || threatPlace == null || healthCurrent == null || threatRead == null ||
                    placeX == null || placeY == null || placeScale == null || readingShow == null)
                {
                    broken = true;
                    NowtCore.Log.LogWarning($"NO Aces High {info.Metadata?.Version} found, but its HUD placement can't be read (renamed in an update?): " +
                        "NOWT's panels won't move clear of its health bars and threat gauge.");
                }
            }

            private static void Fail(Exception e)
            {
                if (broken) return;
                broken = true;
                NowtCore.Log.LogWarning($"NO Aces High integration off for this session: {e.Message}");
            }
        }

        // =====================================================================================================

        /// <summary>
        /// CNO-EVIL (github.com/croezus/CNO-EVIL) is a radar, sensor and EW overhaul: radar physics, faction
        /// tracks, warnings from sensor knowledge, chaff and DRFM decoys. While it is active it owns radar: our
        /// radar lock warning stands down. It can be switched off in a mission (F10, single player / host); then
        /// ours comes back.
        /// </summary>
        internal static class CnoEvil
        {
            public const string Guid = "com.cnoevil.nuclearoption.overhaul";

            internal static Plugin Mod => plugin;

            private static readonly Plugin plugin = new Plugin(Guid, null, "CNOEVIL", "CNO-EVIL", () =>
                "while it is active, NOWT's radar lock warning is off (it handles radar).");

            private static bool flagLooked;
            private static Func<bool> isModActive;

            public static bool Installed => plugin.Installed;

            /// <summary>True while CNO-EVIL is installed and switched on (in multiplayer it follows the host).</summary>
            public static bool Active
            {
                get
                {
                    if (!Installed) return false;
                    if (!flagLooked) { flagLooked = true; isModActive = FindActiveFlag(); }
                    if (isModActive == null) return true; // couldn't read its switch: assume on
                    try { return isModActive(); }
                    catch (Exception e)
                    {
                        NowtCore.Log.LogWarning($"CNO-EVIL on/off check failed, treating it as on: {e.Message}");
                        isModActive = null;
                        return true;
                    }
                }
            }

            /// <summary>Its static CnoEvil.Config.CnoEvilConfig.IsModActive, or null if it isn't there.</summary>
            private static Func<bool> FindActiveFlag()
            {
                try
                {
                    Type t = plugin.GetType("CnoEvil.Config.CnoEvilConfig");
                    MethodInfo getter = t != null ? AccessTools.PropertyGetter(t, "IsModActive") : null;
                    if (getter != null && getter.IsStatic && getter.ReturnType == typeof(bool))
                        return (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), getter);
                }
                catch (Exception e) { NowtCore.Log.LogWarning($"CNO-EVIL: reading its on/off switch failed: {e.Message}"); }
                NowtCore.Log.LogWarning("CNO-EVIL: its on/off switch (CnoEvilConfig.IsModActive) wasn't found; treating it as always on.");
                return null;
            }

            // ---------- its tactical display (TSD) on our HUD ----------
            // CNO-EVIL's "PortalMFD" cockpit screens (TacScreenPortalMFD) draw pages as uGUI. Its own HMD windows
            // get a second copy of a page with TacScreenPortalMFD.CreateHmdPage(id, parent, w, h) and tick it
            // themselves (Tick every 0.1 s, FrameTick every frame); we do the same to show the TSD in our HUD.

            private static bool tsdLooked, tsdBroken;
            private static MethodInfo mForAircraft, mCreatePage, mTryGetSlot, mTick, mFrameTick, mSetVisible, mOnShow, mDispose, mTakeState;
            private static PropertyInfo pRangeState;
            private static FieldInfo fRoot, fId;
            private static object tsdId;
            private static Array slots; // CnoEvilConfig.HMDPortalSlot values

            private static bool FindTsdApi()
            {
                if (tsdLooked) return !tsdBroken;
                tsdLooked = true;
                try
                {
                    Type portal = plugin.GetType("CnoEvil.Components.TacScreenPortalMFD");
                    Type page = plugin.GetType("CnoEvil.Components.PortalPage");
                    Type pageId = plugin.GetType("CnoEvil.Config.CnoEvilConfig+PortalMFDPage");
                    Type slot = plugin.GetType("CnoEvil.Config.CnoEvilConfig+HMDPortalSlot");
                    if (portal == null || page == null || pageId == null || slot == null) throw new Exception("its display types weren't found");
                    mForAircraft = AccessTools.Method(portal, "ForAircraft", new[] { typeof(Aircraft) });
                    mCreatePage = AccessTools.Method(portal, "CreateHmdPage", new[] { pageId, typeof(Transform), typeof(float), typeof(float) });
                    mTryGetSlot = AccessTools.Method(portal, "TryGetSlotPage");
                    mTick = AccessTools.Method(page, "Tick", new[] { typeof(float) });
                    mFrameTick = AccessTools.Method(page, "FrameTick", Type.EmptyTypes);
                    mSetVisible = AccessTools.Method(page, "SetVisible", new[] { typeof(bool) });
                    mOnShow = AccessTools.Method(page, "OnShow", Type.EmptyTypes);
                    mDispose = AccessTools.Method(page, "Dispose", Type.EmptyTypes);
                    mTakeState = AccessTools.Method(page, "TakeState", new[] { page });
                    pRangeState = AccessTools.Property(page, "RangeState");
                    fRoot = AccessTools.Field(page, "Root");
                    fId = AccessTools.Field(page, "Id");
                    tsdId = Enum.Parse(pageId, "TSD");
                    slots = Enum.GetValues(slot);
                    if (mForAircraft == null || mCreatePage == null || mTick == null || mFrameTick == null || mSetVisible == null || fRoot == null)
                        throw new Exception("a display method wasn't found");
                }
                catch (Exception e)
                {
                    tsdBroken = true;
                    NowtCore.Log.LogWarning($"CNO-EVIL: can't show its TSD on the HUD ({e.Message}); the missile radar stays.");
                }
                return !tsdBroken;
            }

            /// <summary>
            /// The aircraft's CNO-EVIL portal screens, or null when there are none to copy from: CNO-EVIL off, its
            /// TacScreenDisplayPreset isn't PortalMFD, or the aircraft has no tactical screen.
            /// </summary>
            public static object PortalFor(Aircraft ac)
            {
                if (ac == null || !Active || !FindTsdApi()) return null;
                try
                {
                    object p = mForAircraft.Invoke(null, new object[] { ac });
                    return p is UnityEngine.Object o && o != null ? p : null;
                }
                catch (Exception e) { Fail("finding its screens", e); return null; }
            }

            /// <summary>A copy of its TSD page, built under parent at width x height. Null if that fails.</summary>
            public static TsdPage CreateTsd(object portal, Transform parent, float width, float height)
            {
                if (portal == null || !FindTsdApi()) return null;
                try
                {
                    object page = mCreatePage.Invoke(portal, new object[] { tsdId, parent, width, height });
                    return page == null ? null : new TsdPage(portal, page);
                }
                catch (Exception e) { Fail("building its TSD", e); return null; }
            }

            private static void Fail(string what, Exception e)
            {
                if (tsdBroken) return;
                tsdBroken = true;
                NowtCore.Log.LogWarning($"CNO-EVIL: {what} failed, the missile radar comes back: {(e as TargetInvocationException)?.InnerException?.Message ?? e.Message}");
            }

            /// <summary>Our copy of CNO-EVIL's TSD page. Every call is safe: a failure logs once and Broken turns true.</summary>
            internal sealed class TsdPage
            {
                public readonly object Portal;
                private readonly object page;
                public readonly RectTransform Root;

                public TsdPage(object portal, object page)
                {
                    Portal = portal;
                    this.page = page;
                    Root = fRoot.GetValue(page) as RectTransform;
                }

                public bool Broken => tsdBroken;

                public void Show()
                {
                    Call(mSetVisible, true);
                    Call(mOnShow);
                    FollowCockpitRange();
                }

                /// <summary>Ten times a second: contacts, threats, range.</summary>
                public void Tick(float now) { FollowCockpitRange(); Call(mTick, now); }

                /// <summary>Every frame: its EM scan ring.</summary>
                public void FrameTick() => Call(mFrameTick);

                public void Dispose()
                {
                    Call(mDispose);
                    if (Root != null) UnityEngine.Object.Destroy(Root.gameObject);
                }

                /// <summary>Take the range of a cockpit screen showing the TSD, so its range keys change ours too.</summary>
                private void FollowCockpitRange()
                {
                    if (mTryGetSlot == null || mTakeState == null || pRangeState == null || fId == null || slots == null || tsdBroken) return;
                    try
                    {
                        foreach (object slot in slots)
                        {
                            var args = new object[] { slot, null };
                            if (!(bool)mTryGetSlot.Invoke(Portal, args) || args[1] == null) continue;
                            object shown = args[1];
                            if (!Equals(fId.GetValue(shown), tsdId)) continue;
                            if (!Equals(pRangeState.GetValue(shown), pRangeState.GetValue(page))) mTakeState.Invoke(page, new[] { shown });
                            return;
                        }
                    }
                    catch (Exception e) { Fail("reading its cockpit range", e); }
                }

                private void Call(MethodInfo m, params object[] args)
                {
                    if (m == null || tsdBroken) return;
                    try { m.Invoke(page, args.Length == 0 ? null : args); }
                    catch (Exception e) { Fail($"{m.Name} on its TSD", e); }
                }
            }
        }
        // =====================================================================================================

        /// <summary>
        /// KaceyTronic RWR (github.com/KcTries/KaceyTronic-RWR) is a radar warning receiver: a round scope with
        /// emitter symbols by type and threat, plus a "billboard" of TGT / MSL / SEEN / HI-LO lights, and its own
        /// warning sound packs. NOWT's missile radar already is an RWR and carries the same ideas in NOWT's style
        /// (emitter labels on threat rings, beam lines, the light row), so while NOWT's HUD is up the RWR's
        /// display is hidden and its sounds keep playing (UI: KaceyRwrHider). Its scope controller
        /// (TraditionalRWR.RwrScopeController, a component on its plugin object) and the three panels it builds
        /// (_scopeRoot, _warningPanelRoot, _compactBillboardRoot) are read by reflection, so an update that renames
        /// them only turns the integration off (logged once) and its display shows again.
        /// Off with "Hide KaceyTronic RWR Display" (nowt.ui.cfg).
        /// </summary>
        internal static class KaceyTronic
        {
            public const string Guid = "pavehog727.traditionalrwr";

            // The DLL name carries the version (KaceyTronic-RWR-1.6.0), so match on the GUID and plugin name.
            private static readonly Plugin plugin = new Plugin(Guid, "KaceyTronic-RWR", null, "KaceyTronic RWR", () =>
                "its display hides while NOWT's HUD is up (NOWT's missile radar shows the same threats); its sounds stay (setting 'Hide KaceyTronic RWR Display').");

            private static bool looked, broken;
            private static Type controllerType;
            private static FieldInfo fScope, fBillboard, fCompact;
            private static Component controller;
            private static float nextFind;

            public static bool Installed => plugin.Installed;

            /// <summary>The RWR's panels on the game's HUD canvas, each null until it has built them.</summary>
            internal struct Panels
            {
                public RectTransform Scope, Billboard, CompactBillboard;
            }

            /// <summary>Its panels this frame; false when it isn't installed, hasn't built yet, or can't be read.</summary>
            public static bool TryGetPanels(out Panels panels)
            {
                panels = default;
                if (!Installed || !FindApi()) return false;
                if (controller == null)
                {
                    // It adds its controller to its own plugin object at start-up; look again at most once a second.
                    if (Time.unscaledTime < nextFind) return false;
                    nextFind = Time.unscaledTime + 1f;
                    controller = (plugin.Info?.Instance as Component)?.GetComponent(controllerType);
                    if (controller == null) return false;
                }
                try
                {
                    panels.Scope = fScope.GetValue(controller) as RectTransform;
                    panels.Billboard = fBillboard?.GetValue(controller) as RectTransform;
                    panels.CompactBillboard = fCompact?.GetValue(controller) as RectTransform;
                }
                catch (Exception e)
                {
                    broken = true;
                    NowtCore.Log.LogWarning($"KaceyTronic RWR: reading its panels failed, its display stays on: {e.Message}");
                    return false;
                }
                return panels.Scope != null;
            }

            private static bool FindApi()
            {
                if (looked) return !broken;
                looked = true;
                controllerType = plugin.GetType("TraditionalRWR.RwrScopeController");
                if (controllerType != null && typeof(Component).IsAssignableFrom(controllerType))
                {
                    fScope = AccessTools.Field(controllerType, "_scopeRoot");
                    fBillboard = AccessTools.Field(controllerType, "_warningPanelRoot");
                    fCompact = AccessTools.Field(controllerType, "_compactBillboardRoot");
                }
                broken = fScope == null || fScope.FieldType != typeof(RectTransform);
                if (broken)
                    NowtCore.Log.LogWarning("KaceyTronic RWR: its scope (RwrScopeController._scopeRoot) wasn't found; its display stays on.");
                return !broken;
            }
        }

        // =====================================================================================================

        /// <summary>
        /// Cargo CCIP / CCRP Reticle shows where dropped cargo will land, on a copy of the game's own bomb sight, for
        /// both the flat and the 3D HUD. With the 3D HUD its sight was missing from the chase view, like the game's
        /// (see ChaseFlatWeapons in NOWT-UI, which brings both back).
        /// </summary>
        internal static class CargoReticle
        {
            public const string Guid = "community.nuclearoption.cargoreticle";

            private static readonly Plugin plugin = new Plugin(Guid, "Cargo CCIP / CCRP Reticle", "CargoReticle", "Cargo Reticle", () =>
                "its sight also shows in the chase view with the 3D HUD.");

            public static bool Installed => plugin.Installed;
        }

        // =====================================================================================================

        /// <summary>
        /// Modpack Balance (the modpack's own balance plugin) knows each aircraft's home nation. The hangar shows
        /// it and filters by it, so it is kept in one place. Asked by reflection:
        /// ModpackBalance.HangarInfo.Of(aircraft key) gives { tier, tier label, home nation }, or null for an aircraft it
        /// doesn't know. The tiers are for balance only and no screen names them. Without it (or before its 1.9.0) the hangar has no tags and no such filters.
        /// </summary>
        internal static class ModpackBalance
        {
            public const string Guid = "tanged123.modpackbalance";

            private static readonly Plugin plugin = new Plugin(Guid, "Modpack Balance", "ModpackBalance", "Modpack Balance", () =>
                "the hangar shows its nations.");

            private static bool looked;
            private static Func<string, string[]> infoOf;
            private static readonly HashSet<string> unlistedSeen = new HashSet<string>();

            public static bool HasTags
            {
                get
                {
                    if (looked) return infoOf != null;
                    looked = true;
                    if (!plugin.Installed) return false;
                    infoOf = Ask<Func<string, string[]>>("ModpackBalance.HangarInfo", "Of");
                    if (infoOf == null) NowtCore.Log.LogInfo("Modpack Balance has no HangarInfo.Of (added in 1.9.0): the hangar shows no nations.");
                    return infoOf != null;
                }
            }

            public static AircraftTags TagsOf(string aircraftKey)
            {
                if (!HasTags || string.IsNullOrEmpty(aircraftKey)) return default;
                try
                {
                    string[] info = infoOf(aircraftKey);
                    string unlisted = AircraftTags.Unlisted(info);
                    if (unlisted != null && unlistedSeen.Add(unlisted))
                        NowtCore.Log.LogWarning($"{aircraftKey} comes from \"{unlisted}\", which NOWT's list of nations (AircraftTags) lacks: no screen shows it.");
                    return AircraftTags.Read(info);
                }
                catch (Exception e)
                {
                    infoOf = null;
                    NowtCore.Log.LogWarning($"Modpack Balance's nations are off for this session: {e.Message}");
                    return default;
                }
            }

            private static bool lookedForGroups;
            private static Func<string, string> groupOf;

            /// <summary>The heading an aircraft stands under in the hangar by the pack's records. Null if they don't say.</summary>
            public static string GroupOf(string aircraftKey)
            {
                if (!lookedForGroups)
                {
                    lookedForGroups = true;
                    if (plugin.Installed) groupOf = Ask<Func<string, string>>("ModpackBalance.HangarInfo", "GroupOf");
                    if (groupOf == null) NowtCore.Log.LogInfo("No Modpack Balance 1.55.0 or later (GroupOf): the hangar sorts aircraft by its own list.");
                }
                if (groupOf == null || string.IsNullOrEmpty(aircraftKey)) return null;
                try { return groupOf(aircraftKey); }
                catch (Exception e)
                {
                    groupOf = null;
                    NowtCore.Log.LogWarning($"Modpack Balance's hangar groups are off for this session: {e.Message}");
                    return null;
                }
            }

            private static bool lookedForFamilies;
            private static Func<string, string[]> familyOf;

            /// <summary>The family of versions that the pack's records put an aircraft, a ship or a vehicle in. Its name is null if they don't say.</summary>
            public static FamilyPlace FamilyOf(string unitKey)
            {
                if (!lookedForFamilies)
                {
                    lookedForFamilies = true;
                    if (plugin.Installed) familyOf = Ask<Func<string, string[]>>("ModpackBalance.HangarInfo", "FamilyOf");
                    if (familyOf == null) NowtCore.Log.LogInfo("No Modpack Balance 1.88.32 or later (FamilyOf): every ship and vehicle has a row of its own in the lists.");
                }
                if (familyOf == null || string.IsNullOrEmpty(unitKey)) return default;
                try { return FamilyPlace.Read(familyOf(unitKey)); }
                catch (Exception e)
                {
                    familyOf = null;
                    NowtCore.Log.LogWarning($"Modpack Balance's families are off for this session: {e.Message}");
                    return default;
                }
            }

            /// <summary>One question of ModpackBalance.HangarInfo's to the pack guide, looked up once. Null for what it doesn't know.</summary>
            private sealed class Guide
            {
                private readonly string method, since;
                private bool looked;
                private Func<string, string[]> ask;

                public Guide(string method, string since) { this.method = method; this.since = since; }

                public string[] Of(string key)
                {
                    if (!looked)
                    {
                        looked = true;
                        if (plugin.Installed) ask = Ask<Func<string, string[]>>("ModpackBalance.HangarInfo", method);
                        if (ask == null) NowtCore.Log.LogInfo($"No Modpack Balance {since} or later ({method}): the encyclopedia shows the game's own figures only.");
                    }
                    if (ask == null || string.IsNullOrEmpty(key)) return null;
                    try { return ask(key); }
                    catch (Exception e)
                    {
                        ask = null;
                        NowtCore.Log.LogWarning($"Modpack Balance's guide facts ({method}) are off for this session: {e.Message}");
                        return null;
                    }
                }
            }

            private static readonly Guide aircraftGuide = new Guide("FactsOf", "1.11.0"), unitGuide = new Guide("UnitFactsOf", "1.15.0"),
                weaponGuide = new Guide("WeaponFactsOf", "1.15.0");

            /// <summary>What the pack guide says about an aircraft, for the encyclopedia.</summary>
            public static AircraftFacts FactsOf(string aircraftKey) => AircraftFacts.Read(aircraftGuide.Of(aircraftKey));
            /// <summary>The same for a ship or vehicle.</summary>
            public static UnitFacts UnitFactsOf(string unitKey) => UnitFacts.ReadUnit(unitGuide.Of(unitKey));
            /// <summary>The same for a weapon, by the name the game shows.</summary>
            public static UnitFacts WeaponFactsOf(string weaponName) => UnitFacts.ReadWeapon(weaponGuide.Of(weaponName));

            private static bool lookedForLoadouts;
            private static Func<AircraftDefinition, StandardLoadout[]> loadoutsOf;

            /// <summary>
            /// The ready-made loadouts Modpack Balance (1.31.0 or later) picked for this aircraft, named by their job, the
            /// aircraft's strength first. Empty without it, or for an aircraft it has none for.
            /// </summary>
            public static StandardLoadout[] ReadyLoadoutsOf(AircraftDefinition def)
            {
                if (!lookedForLoadouts)
                {
                    lookedForLoadouts = true;
                    if (plugin.Installed) loadoutsOf = Ask<Func<AircraftDefinition, StandardLoadout[]>>("ModpackBalance.ReadyLoadouts", "For");
                    if (loadoutsOf == null) NowtCore.Log.LogInfo("No Modpack Balance 1.31.0 or later: the hangar lists only the loadouts that come with each aircraft.");
                }
                if (loadoutsOf == null || def == null) return Array.Empty<StandardLoadout>();
                try { return loadoutsOf(def) ?? Array.Empty<StandardLoadout>(); }
                catch (Exception e)
                {
                    loadoutsOf = null;
                    NowtCore.Log.LogWarning($"Modpack Balance's ready-made loadouts are off for this session: {e.Message}");
                    return Array.Empty<StandardLoadout>();
                }
            }
        }

        // =====================================================================================================

        /// <summary>
        /// The F-35A mod fills its weapon bays' lists only when a hangar is asked for its aircraft, so the encyclopedia
        /// asks for it before the aircraft is spawned there.
        /// </summary>
        internal static class F35Bays
        {
            public static void Fill()
            {
                try { Ask<Action>("Vector2080.Bay", "Refill")?.Invoke(); }
                catch (Exception e) { NowtCore.Log.LogWarning($"The F-35A's bay weapons couldn't be listed: {e.Message}"); }
            }
        }

        // =====================================================================================================

        /// <summary>
        /// The FS-20 Vortex and KR-67 Ifrit families add up to ten variants each, with a switch for every one in their
        /// settings. A variant that is switched off stays in the game's list, because the mods hide it only in their own
        /// pop-ups. The hangar's family tile replaces those, so it asks the same questions they do.
        /// </summary>
        internal static class VariantSwitches
        {
            private static bool looked;
            private static Func<AircraftDefinition, Player, bool> vortex; // true also for one the player owns
            private static Func<AircraftDefinition, bool> ifrit;

            /// <summary>False for a variant that its mod's settings switch off. True for everything else. No player: nobody owns one.</summary>
            public static bool Offered(AircraftDefinition aircraft, Player player)
            {
                if (!looked)
                {
                    looked = true;
                    vortex = AskFamily<Func<AircraftDefinition, Player, bool>>("VortexConventional.Fs20VariantAvailability", "Selectable");
                    ifrit = AskFamily<Func<AircraftDefinition, bool>>("Kr67Family.IfritVariants", "Visible");
                }
                try
                {
                    return (vortex == null || vortex(aircraft, player))
                        && (ifrit == null || ifrit(aircraft) || (player != null && player.OwnsAirframe(aircraft, includeReserved: true))); // an owned one can still be flown or sold
                }
                catch (Exception e)
                {
                    vortex = null;
                    ifrit = null;
                    NowtCore.Log.LogWarning($"The variant switches of the Vortex and Ifrit mods can't be read; the hangar shows every variant: {e.Message}");
                    return true;
                }
            }

            /// <summary>The two mods' code moved from Japensou to JpT with Vortex 0.8.2 and Ifrit 0.1.15.</summary>
            private static T AskFamily<T>(string type, string method) where T : Delegate =>
                Ask<T>("JpT.NuclearOption." + type, method) ?? Ask<T>("Japensou.NuclearOption." + type, method);
        }

        /// <summary>Another mod's static method as a delegate, or null if it isn't there or takes something else.</summary>
        private static T Ask<T>(string type, string method) where T : Delegate
        {
            Type t = LoadedTypes.Find(type);
            MethodInfo m = t != null ? AccessTools.Method(t, method) : null;
            return m != null ? (T)Delegate.CreateDelegate(typeof(T), m, throwOnBindFailure: false) : null;
        }
    }
}

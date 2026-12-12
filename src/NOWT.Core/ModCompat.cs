using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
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
                        if (mine.key == theirs.key)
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
        /// UI Plus (github.com/deworadityapanji-ai/UIPlus) is a full HUD overhaul. With "Defer To UI Plus" on it
        /// owns the HUD: ours never builds, the game's HUD is left alone for UI Plus to restyle, and our message
        /// filters and throttle readout stand down. With "Share HUD With UI Plus" also on, UI Plus styles the game's
        /// HUD and NOWT keeps only the parts picked under NOWT-UI's "With UI Plus" settings. Mouse aim's crosshair
        /// stays either way, since UI Plus has nothing that shows the mouse-aim point.
        /// </summary>
        internal static class UiPlus
        {
            /// <summary>UI Plus's plugin ID (its assembly name; the project sets no other GUID).</summary>
            public const string Guid = "UIPlus";

            private static readonly Plugin plugin = new Plugin(Guid, "UI Plus", "UIPlus", "UI Plus", () =>
                !NowtCore.Cfg.DeferToUiPlus.Value ? "'Defer To UI Plus' is off, so both HUDs may draw."
                : NowtCore.Cfg.ShareHudWithUiPlus.Value ? "sharing the HUD: UI Plus styles the game's HUD, NOWT keeps the parts picked under 'With UI Plus'."
                : "it runs the HUD; NOWT's HUD, game-HUD hiding, message filters and throttle readout are off. The mouse-aim crosshair stays.");

            public static bool Installed => plugin.Installed;

            /// <summary>How the HUD is split between NOWT and UI Plus now.</summary>
            public static UiPlusSplit Split =>
                !NowtCore.Cfg.DeferToUiPlus.Value ? UiPlusSplit.NowtRunsAll // don't even look UI Plus up
                : UiPlusRules.Split(Installed, deferToUiPlus: true, NowtCore.Cfg.ShareHudWithUiPlus.Value);

            /// <summary>True when UI Plus runs the whole HUD: NOWT's HUD and screens stay off.</summary>
            public static bool OwnsHud => Split == UiPlusSplit.UiPlusRunsAll;

            /// <summary>True when UI Plus styles the game's HUD and NOWT keeps only the parts the player picked.</summary>
            public static bool Shared => Split == UiPlusSplit.Shared;
        }

        // =====================================================================================================

        /// <summary>
        /// CNO-EVIL (github.com/croezus/CNO-EVIL) is a radar, sensor and EW overhaul: radar physics, faction
        /// tracks, warnings from sensor knowledge, chaff and DRFM decoys. While it is active it owns radar: our
        /// radar missile lock and radar lock warning stand down (the heat-seeker lock stays, it has nothing like
        /// it). It can be switched off in a mission (F10, single player / host); then ours come back.
        /// </summary>
        internal static class CnoEvil
        {
            public const string Guid = "com.cnoevil.nuclearoption.overhaul";

            internal static Plugin Mod => plugin;

            private static readonly Plugin plugin = new Plugin(Guid, null, "CNOEVIL", "CNO-EVIL", () =>
                "while it is active, NOWT's radar missile lock and radar lock warning are off (it handles radar). The heat-seeker lock stays.");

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
    }
}

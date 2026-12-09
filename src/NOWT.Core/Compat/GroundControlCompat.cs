using System;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// Ground Control (RTS) (plugin com.groundcontrol.rts) adds a Commander view: a free RTS camera over the
    /// battle, entered and left with its Toggle Commander key (F8 by default) also while flying, with the
    /// player's aircraft holding its course meanwhile. Two things collide with NOWT:
    ///  - In the Commander view NOWT must not fly the aircraft, draw its HUD or take Esc, map or camera input.
    ///    Every NOWT module checks CommanderActive and stands down while it is true.
    ///  - Keys. Its Toggle Commander key works in flight and is F8 by default, the same as NOWT's mouse-aim
    ///    toggle; ClaimsKey tells NOWT to leave such a key to Ground Control (and logs it once). Its in-RTS
    ///    keys (H UI cycle, N night vision) only act in the Commander view, where NOWT stands down anyway.
    /// Everything here is read by reflection, so NOWT needs nothing from Ground Control to build or run, and
    /// a Ground Control update that renames something only turns the integration off (logged once).
    /// </summary>
    internal static class GroundControlCompat
    {
        public const string Guid = "com.groundcontrol.rts";

        private static bool looked, installed, broken;
        private static Type controllerType;
        private static PropertyInfo isActiveProp, toggleKeyProp;
        private static UnityEngine.Object controller;
        private static float nextFind;
        private static int activeFrame = -1;
        private static bool active;

        /// <summary>Ground Control is loaded and the integration is on in settings.</summary>
        public static bool Enabled
        {
            get
            {
                if (!NowtCore.Cfg.GroundControlIntegration.Value) return false;
                if (!looked) Look();
                return installed && !broken;
            }
        }

        /// <summary>True while Ground Control's Commander view is up (checked once per frame).</summary>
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

        private static string lastClaimLogged;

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
            var info = Mods.Find(Guid, "Ground Control (RTS)", "GroundControlRts");
            installed = info != null;
            if (!installed) return;

            controllerType = AccessTools.TypeByName("GroundControlRts.CommanderModeController");
            isActiveProp = controllerType != null ? AccessTools.Property(controllerType, "IsActive") : null;
            Type settings = AccessTools.TypeByName("GroundControlRts.CommanderSettings");
            toggleKeyProp = settings != null ? AccessTools.Property(settings, "ToggleCommander") : null;
            if (controllerType == null || isActiveProp == null)
            {
                broken = true;
                NowtCore.Log.LogWarning($"Ground Control {info.Metadata?.Version} found, but its Commander view can't be read (renamed in an update?): " +
                    "NOWT won't stand down in the Commander view.");
                return;
            }
            NowtCore.Log.LogInfo($"Ground Control {info.Metadata?.Version} found: NOWT stands down in its Commander view" +
                (toggleKeyProp != null ? $" and leaves its Toggle Commander key ({ToggleCommanderKey}) to it." : "."));
        }

        private static bool ReadActive()
        {
            try
            {
                if (controller == null)
                {
                    if (Time.unscaledTime < nextFind) return false;
                    nextFind = Time.unscaledTime + 1f; // it lives on its own object; look again at most once a second
                    controller = UnityEngine.Object.FindObjectOfType(controllerType);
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
}

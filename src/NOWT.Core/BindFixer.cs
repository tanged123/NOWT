using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using Rewired;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// Frees the mod's keys (free look, afterburner, zoom) and the mouse wheel from any game action that
    /// also uses them, so pressing them only does the NOWT thing. Each module registers the keys it uses (Register).
    ///
    /// The game's binds are switched off in memory only (ActionElementMap.enabled = false) and are
    /// restored whenever the game's controls menu opens, so they can never be saved as removed.
    /// Every bind that gets switched off is written to the log by name.
    ///
    /// Should one be saved while switched off all the same (the game's input library can save on its own), the game would
    /// load it switched off for good: the key does nothing, yet the controls pages still show it. No page can switch a
    /// bind off, so one that is off and that NOWT isn't holding is switched back on (SwitchOnLeftovers).
    /// </summary>
    internal static class BindFixer
    {
        private static readonly List<ActionElementMap> disabled = new List<ActionElementMap>();

        /// <summary>
        /// Game actions never switched off, even on a NOWT key. "Zoom View": the big map zooms with the wheel.
        /// "Free Look": the free, controlled and selection cameras only turn while it is held (right mouse);
        /// NOWT-MouseFlight blocks it itself while mouse aim is flying.
        /// </summary>
        private static readonly HashSet<string> keepBound = new HashSet<string> { "Zoom View", "Free Look" };

        private static bool KeepBound(ActionElementMap aem) => keepBound.Contains(ReInput.mapping.GetAction(aem.actionId)?.name ?? "");
        private static bool applied;

        private sealed class Claim
        {
            public string Owner;
            public Func<IEnumerable<KeyCode>> Keys;
            public Func<bool> Wheel;
        }

        private static readonly List<Claim> claims = new List<Claim>();

        public static void Init(CoreSettings cfg)
        {
            cfg.FixBindConflicts.SettingChanged += (s, e) => Restore();
        }

        /// <summary>
        /// A module's keys. keys: the keys (keyboard or mouse buttons) it uses right now, given its settings;
        /// wheel: true while it uses the mouse wheel. When one of the watched settings in file changes, the
        /// game's binds are restored and checked again the next time the player flies.
        /// </summary>
        public static void Register(string owner, ConfigFile file, Func<IEnumerable<KeyCode>> keys, Func<bool> wheel, params ConfigEntryBase[] watch)
        {
            claims.Add(new Claim { Owner = owner, Keys = keys, Wheel = wheel });
            var watched = new HashSet<ConfigEntryBase>(watch);
            file.SettingChanged += (s, e) => { if (watched.Contains(e.ChangedSetting)) Restore(); };
            Restore();
        }

        /// <summary>True if a NOWT module uses this key now and Fix Bind Conflicts frees it from game actions while flying.</summary>
        public static bool Frees(KeyCode key)
        {
            if (!NowtCore.Cfg.FixBindConflicts.Value || key == KeyCode.None) return false;
            foreach (Claim c in claims)
            {
                try
                {
                    if (InputBind.IsWheel(key)) { if (c.Wheel != null && c.Wheel()) return true; continue; }
                    foreach (KeyCode k in c.Keys()) if (k == key) return true;
                }
                catch { /* a module's settings are mid-change */ }
            }
            return false;
        }

        /// <summary>Called while the player is flying; does the work once per session.</summary>
        public static void Apply()
        {
            if (applied || !ReInput.isReady) return;
            applied = true;
            Player player = ReInput.players.GetPlayer(0);
            if (player == null) return;
            SwitchOnLeftovers(player);

            var keys = new HashSet<KeyCode>();
            bool wheel = false;
            foreach (Claim c in claims)
            {
                try
                {
                    foreach (KeyCode k in c.Keys()) if (k != KeyCode.None) keys.Add(k);
                    if (c.Wheel != null && c.Wheel()) wheel = true;
                }
                catch (Exception e) { NowtCore.Log.LogWarning($"Binds: couldn't read {c.Owner}'s keys: {e.Message}"); }
            }

            int found = 0;
            foreach (ControllerMap map in player.controllers.maps.GetAllMaps(ControllerType.Keyboard))
            {
                if (!map.enabled) continue;
                foreach (ActionElementMap aem in map.AllMaps)
                {
                    if (aem.enabled && aem.modifierKey1 == ModifierKey.None && keys.Contains(aem.keyCode) && !KeepBound(aem))
                    {
                        Handle(aem, aem.keyCode.ToString());
                        found++;
                    }
                }
            }

            var buttons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyCode k in keys) { string b = MouseButtonName(k); if (b != null) buttons.Add(b); }
            if (buttons.Count > 0)
            {
                foreach (ControllerMap map in player.controllers.maps.GetAllMaps(ControllerType.Mouse))
                {
                    if (!map.enabled) continue;
                    foreach (ActionElementMap aem in map.AllMaps)
                    {
                        if (aem.enabled && aem.modifierKey1 == ModifierKey.None && aem.elementIdentifierName != null
                            && buttons.Contains(aem.elementIdentifierName) && !KeepBound(aem))
                        {
                            Handle(aem, "Mouse " + aem.elementIdentifierName);
                            found++;
                        }
                    }
                }
            }

            if (wheel)
            {
                foreach (ControllerMap map in player.controllers.maps.GetAllMaps(ControllerType.Mouse))
                {
                    if (!map.enabled) continue;
                    foreach (ActionElementMap aem in map.AllMaps)
                    {
                        string el = aem.elementIdentifierName ?? "";
                        // "Zoom View" stays bound: the big map zooms with it. The wheel throttle
                        // zeroes it while flying instead.
                        if (aem.enabled && el.IndexOf("wheel", StringComparison.OrdinalIgnoreCase) >= 0 && !KeepBound(aem))
                        {
                            Handle(aem, "Mouse " + el);
                            found++;
                        }
                    }
                }
            }

            // Diagnostics: the game's single-player Slow Motion toggle (5% speed) is easy to hit by
            // accident and makes everything (hangar doors, spawning) crawl. Say where it's bound.
            try
            {
                InputAction slow = ReInput.mapping.GetAction("Slow Motion");
                if (slow != null)
                {
                    var where = new List<string>();
                    foreach (ControllerType ct in new[] { ControllerType.Keyboard, ControllerType.Mouse, ControllerType.Joystick })
                        foreach (ControllerMap map in player.controllers.maps.GetAllMaps(ct))
                            if (map.enabled)
                                foreach (ActionElementMap aem in map.AllMaps)
                                    if (aem.enabled && aem.actionId == slow.id)
                                        where.Add($"{ct}: {aem.elementIdentifierName}" + (aem.modifierKey1 != ModifierKey.None ? $" (+{aem.modifierKey1})" : ""));
                    NowtCore.Log.LogInfo(where.Count == 0
                        ? "Binds: 'Slow Motion' is not bound."
                        : "Binds: 'Slow Motion' (single-player 5% speed toggle) is on " + string.Join(", ", where));
                }
            }
            catch (Exception e) { NowtCore.Log.LogWarning($"Binds: couldn't list Slow Motion binds: {e.Message}"); }

            NowtCore.Log.LogInfo(found == 0
                ? "Binds: no game actions share the NOWT keys."
                : NowtCore.Cfg.FixBindConflicts.Value
                    ? $"Binds: freed {found} game bind(s) for NOWT (restored when you open the game's controls menu)."
                    : $"Binds: {found} clash(es) found but 'Fix Bind Conflicts' is off.");
        }

        /// <summary>Rewired's name for a mouse button KeyCode, or null if it isn't one.</summary>
        private static string MouseButtonName(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.Mouse0: return "Left Mouse Button";
                case KeyCode.Mouse1: return "Right Mouse Button";
                case KeyCode.Mouse2: return "Mouse Button 3";
                case KeyCode.Mouse3: return "Mouse Button 4";
                case KeyCode.Mouse4: return "Mouse Button 5";
                case KeyCode.Mouse5: return "Mouse Button 6";
                case KeyCode.Mouse6: return "Mouse Button 7";
                default: return null;
            }
        }

        private static string ActionName(ActionElementMap aem)
        {
            InputAction action = ReInput.mapping.GetAction(aem.actionId);
            if (action == null) return $"#{aem.actionId}";
            return string.IsNullOrEmpty(action.descriptiveName) ? action.name : action.descriptiveName;
        }

        private static void Handle(ActionElementMap aem, string key)
        {
            string name = ActionName(aem);
            if (NowtCore.Cfg.FixBindConflicts.Value)
            {
                aem.enabled = false;
                disabled.Add(aem);
                NowtCore.Log.LogInfo($"Binds: {key} was also '{name}' in the game; unbound while flying.");
            }
            else
            {
                NowtCore.Log.LogWarning($"Binds: {key} is also '{name}' in the game; both will happen.");
            }
        }

        /// <summary>Turn the game's binds back on (and check again next time the player flies).</summary>
        public static void Restore()
        {
            foreach (ActionElementMap aem in disabled)
            {
                try { aem.enabled = true; } catch { /* map was unloaded */ }
            }
            if (disabled.Count > 0) NowtCore.Log.LogInfo($"Binds: restored {disabled.Count} game bind(s).");
            disabled.Clear();
            applied = false;
            if (ReInput.isReady && ReInput.players.GetPlayer(0) is Player player) SwitchOnLeftovers(player);
        }

        /// <summary>Switch on the binds that were loaded switched off. Only call while none are held off for flying.</summary>
        private static void SwitchOnLeftovers(Player player)
        {
            foreach (ControllerType type in new[] { ControllerType.Keyboard, ControllerType.Mouse })
                foreach (ControllerMap map in player.controllers.maps.GetAllMaps(type))
                    foreach (ActionElementMap aem in map.AllMaps)
                    {
                        if (aem.enabled) continue;
                        aem.enabled = true;
                        NowtCore.Log.LogInfo($"Binds: '{ActionName(aem)}' on {aem.elementIdentifierName} was saved switched off; switched back on.");
                    }
        }
    }

    /// <summary>Check the binds once the player is flying (the game's throttle code runs every frame then).</summary>
    [HarmonyPatch(typeof(PilotPlayerState), "PlayerThrottleAxis1Controls")]
    internal static class BindApplyPatch
    {
        private static readonly AccessTools.FieldRef<PilotBaseState, Pilot> PilotRef =
            AccessTools.FieldRefAccess<PilotBaseState, Pilot>("pilot");

        private static void Postfix(PilotPlayerState __instance)
        {
            Aircraft ac = PilotRef(__instance)?.aircraft;
            if (ac != null && GameManager.IsLocalAircraft(ac) && NowtCore.AllowedHere()) BindFixer.Apply();
        }
    }

    [HarmonyPatch(typeof(ControlsMenu), "OnEnable")]
    internal static class ControlsMenuOpenPatch
    {
        private static void Prefix() => BindFixer.Restore();
    }
}

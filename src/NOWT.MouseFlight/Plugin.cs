using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// NOWT-MouseFlight: mouse aim (chase and cockpit), the flight instructor, chase and
    /// cockpit cameras, hold-to-zoom, mouse-wheel throttle, and the mouse-aim crosshair (its only UI).
    /// </summary>
    [BepInPlugin(Guid, Name, NowtCore.Version)]
    [BepInDependency(NowtCore.Guid)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "nowt.mouseflight";
        public const string Name = "NOWT-MouseFlight";

        internal static ManualLogSource Log;
        internal static Settings Cfg;

        /// <summary>False while the module is switched off on the Mods tab.</summary>
        internal static bool On => NowtCore.MouseFlight.On;

        internal static bool AllowedHere() => On && NowtCore.AllowedHere();

        /// <summary>
        /// 0.27 replaced the "Mouse Wheel Throttle" on/off with the Throttle Up / Down binds, which default to the
        /// wheel. Someone who had turned the wheel throttle off keeps it off: both binds become None.
        /// </summary>
        private static void CarryOverWheelThrottle(ConfigUpdater upd)
        {
            const string t = "7. Throttle";
            string wheel = upd.OldValue(t, "Mouse Wheel Throttle");
            if (wheel == null || upd.OldValue(t, "Throttle Up") != null) return; // never had it, or already moved over
            if (!string.Equals(wheel.Trim(), "false", StringComparison.OrdinalIgnoreCase)) return;
            Cfg.ThrottleUpKey.Value = InputBind.NoneText;
            Cfg.ThrottleDownKey.Value = InputBind.NoneText;
            Log.LogInfo("Mouse Wheel Throttle was off: Throttle Up and Throttle Down set to None.");
        }

        private void Awake()
        {
            Log = Logger;
            var upd = ConfigUpdater.Begin(Config, Name); // before binding: binding rewrites the file
            Cfg = new Settings(Config);
            CarryOverWheelThrottle(upd);
            upd.Finish();
            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);

            Bridge.MouseAimLive = () => MouseAim.IsLive;
            Bridge.MouseAimAircraft = () => MouseAim.Aircraft;
            Bridge.AimRingShown = () => MouseAim.IsLive && Cfg.ShowAimReticle.Value && !Cursor.visible;
            Bridge.NoseMarkerShown = () => MouseAim.IsLive && !Cursor.visible && CrosshairLayer.Visible && CrosshairUi.NoseShown;

            BindFixer.Register(Name, Config, Keys, () => WheelThrottle.UsesWheel,
                Cfg.FreeLookKey, Cfg.AfterburnerKey, Cfg.ThrottleUpKey, Cfg.ThrottleDownKey, Cfg.ZoomKey, Cfg.ZoomEnabled);

            Hooks.OnUpdate(Name, 0, HotkeysTick);
            Hooks.OnUpdate("Wheel throttle", 1, WheelThrottle.ReadWheel);
            Hooks.OnUpdate("Aircraft survey", 2, () => { if (On) AircraftSurvey.Tick(); });
            Hooks.OnUpdate("Start in chase view", 3, () => { if (On) SpawnViewPatch.Tick(); });
            Hooks.OnLateUpdate("Crosshair", 150, CrosshairLayer.LateUpdate); // after NOWT-UI's HUD (heli W, can't-fire state)
            Hooks.OnGUI("Flight debug overlay", 0, () => { if (On) Telemetry.DrawOverlay(); });
            Hooks.OnGUI("Throttle readout", 10, () => { if (!Bridge.HudVisible() && !HudCanvas.Hidden) WheelThrottle.Draw(); }); // the HUD has a throttle bar
            Hooks.OnQuit(Name, 0, () => { Telemetry.Stop("stopped (game closing)"); Learner.Save(); });

            Log.LogInfo($"{Name} {NowtCore.Version} loaded. Mouse aim toggle: {Cfg.ToggleKey.Value}.");
        }

        private static IEnumerable<KeyCode> Keys()
        {
            if (!On) yield break;
            yield return Cfg.FreeLookKey.Value;
            if (WheelThrottle.Enabled)
            {
                yield return Cfg.AfterburnerKey.Value;
                if (!InputBind.IsWheel(WheelThrottle.UpBind)) yield return WheelThrottle.UpBind;
                if (!InputBind.IsWheel(WheelThrottle.DownBind)) yield return WheelThrottle.DownBind;
            }
            if (Cfg.ZoomEnabled.Value) yield return Cfg.ZoomKey.Value;
        }

        /// <summary>Hotkeys. Not named Update: Unity would also call that on this MonoBehaviour.</summary>
        private static void HotkeysTick()
        {
            if (!On) return;
            var cfg = Cfg;
            if (cfg.ToggleKey.Value.IsDown() && !ModCompat.GroundControl.ClaimsKey(cfg.ToggleKey.Value, "mouse aim toggle"))
            {
                cfg.Enabled.Value = !cfg.Enabled.Value;
                Log.LogInfo($"Mouse aim {(cfg.Enabled.Value ? "enabled" : "disabled")}");
            }
            if (cfg.ResetLearned.Value) { cfg.ResetLearned.Value = false; Learner.Reset(); }
            if (cfg.TelemetryKey.Value != KeyCode.None && Input.GetKeyDown(cfg.TelemetryKey.Value)
                && !ModCompat.Overwatch.ClaimsKey(cfg.TelemetryKey.Value, "flight telemetry")) Telemetry.Toggle();
            if (cfg.DebugOverlayKey.Value != KeyCode.None && Input.GetKeyDown(cfg.DebugOverlayKey.Value))
            {
                Telemetry.OverlayOn = !Telemetry.OverlayOn;
                Log.LogInfo($"Flight debug overlay {(Telemetry.OverlayOn ? "on" : "off")}");
            }
        }
    }

    /// <summary>
    /// Hosts the mouse-aim crosshair on NOWT's HUD canvas. It shows whenever mouse aim is flying and no menu
    /// or big map is up and no NO Aces High intro has the camera, with or without NOWT-UI (and with UI Plus running the HUD).
    /// </summary>
    internal static class CrosshairLayer
    {
        private static RectTransform layer;
        private static CrosshairUi crosshair;
        private static bool failed;

        /// <summary>True while the crosshair layer is up (not hidden, and not turned off after an error).</summary>
        public static bool Visible => !failed && layer != null && layer.gameObject.activeInHierarchy;

        public static void LateUpdate()
        {
            if (failed) return;
            try
            {
                Aircraft ac = MouseAim.Aircraft;
                bool show = MouseAim.IsLive && ac != null && ac.cockpit != null
                            && !DynamicMap.mapMaximized && !GameplayUI.GameIsPaused && !ModCompat.AcesHigh.IntroCinematic;
                if (!show)
                {
                    if (layer != null && layer.gameObject.activeSelf) layer.gameObject.SetActive(false);
                    return;
                }
                if (layer == null)
                {
                    layer = HudCanvas.Layer("NOWT.Crosshair", 50); // above NOWT-UI's HUD layer
                    crosshair = new CrosshairUi(layer);
                }
                if (!layer.gameObject.activeSelf) layer.gameObject.SetActive(true);
                crosshair.Update(ac);
            }
            catch (System.Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Crosshair error, turning it off for this session: {e}");
                try { if (layer != null) layer.gameObject.SetActive(false); } catch { /* ignore */ }
            }
        }
    }
}

using System;
using HarmonyLib;
using Rewired;
using UnityEngine;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Wheel throttle: mouse wheel moves it in fixed steps between 0 and 100%, where
    /// 100% is the most thrust without afterburner. Holding the afterburner key (Shift) lights it.
    ///
    /// In the game, throttle 0..1 drives the engine, and each afterburner fades in between its own
    /// throttleStart and throttleEnd (JetNozzle.Afterburner). So "100%" here = just below the
    /// lowest throttleStart on the aircraft, and the afterburner key sends throttle 1.0.
    /// </summary>
    internal static class WheelThrottle
    {
        public static float Percent { get; private set; }
        public static bool AfterburnerOn { get; private set; }
        public static bool HasAfterburner { get; private set; }

        /// <summary>True while the game's auto-hover flies the throttle; the wheel then sets the climb rate.</summary>
        public static bool Hovering { get; private set; }

        /// <summary>Climb (+) / descent (-) rate in m/s the wheel is asking auto-hover for.</summary>
        public static float HoverClimb { get; private set; }

        // Auto-hover (ControlsFilter.AutoHover) reads the throttle lever as a climb command:
        // (throttle - 0.5) * 8 m/s, with 0.4..0.6 meaning "hold altitude", then writes its own
        // engine throttle into the same input. So while it runs, the wheel steps the lever around 0.5.
        private const float HoverBase = 0.5f, HoverDeadband = 0.1f, HoverClimbPerUnit = 8f;
        private static int hoverNotches;         // 0 = hold; each notch beyond the dead band climbs/descends a bit more
        private static float engineThrottle;     // the throttle the engine actually got last physics tick

        private static Aircraft current;
        private static float lastGameThrottle = -1f;
        private static int lastAppliedFrame = -100;
        private static int pendingNotches;
        private static float wheelRemainder;
        private static bool wheelSeen;

        /// <summary>True while the wheel is the throttle (so the game's wheel zoom is blocked).</summary>
        public static bool IsLive => Time.frameCount - lastAppliedFrame < 10;

        public static bool AppliesTo(Aircraft ac)
        {
            if (!Enabled || !Plugin.AllowedHere() || ac == null) return false;
            if (ModCompat.GroundControl.CommanderActive) return false; // its RTS camera owns the wheel
            if (!GameManager.IsLocalAircraft(ac)) return false;
            // Helicopters: the game's collective is the same throttle input (0..1, already
            // un-inverted by the game), and they have no afterburner, so the wheel just steps it.
            // In auto-hover the game reads it as a climb/descend command around its hover point (see ApplyHover).
            return true;
        }

        // --- The throttle binds (cfg text: WheelUp / WheelDown / a KeyCode name / None, see InputBind) ---
        private static string upText, downText;
        private static KeyCode upBind, downBind;

        public static KeyCode UpBind { get { string s = Plugin.Cfg.ThrottleUpKey.Value; if (s != upText) { upText = s; upBind = InputBind.Parse(s); } return upBind; } }
        public static KeyCode DownBind { get { string s = Plugin.Cfg.ThrottleDownKey.Value; if (s != downText) { downText = s; downBind = InputBind.Parse(s); } return downBind; } }

        /// <summary>NOWT steps the throttle: at least one throttle bind is set. Both None = the game's own throttle.</summary>
        public static bool Enabled => Plugin.Cfg.ThrottleOn.Value && (UpBind != KeyCode.None || DownBind != KeyCode.None);

        /// <summary>A throttle bind is a wheel direction.</summary>
        public static bool UsesWheel => InputBind.IsWheel(UpBind) || InputBind.IsWheel(DownBind);

        /// <summary>True while the mouse wheel steps the throttle (the game's wheel zoom is then blocked).</summary>
        public static bool WheelLive => IsLive && UsesWheel;

        private const float RepeatDelay = 0.35f, RepeatEvery = 0.1f; // held throttle key: first repeat, then every
        private static float upHeld, downHeld;

        /// <summary>Collect wheel notches and throttle key steps, every frame (the game's throttle code runs on physics ticks).</summary>
        public static void ReadWheel()
        {
            if (!IsLive) { pendingNotches = 0; wheelRemainder = 0f; upHeld = downHeld = 0f; return; }
            if (Cursor.visible || !GameManager.flightControlsEnabled || DynamicMap.mapMaximized) { upHeld = downHeld = 0f; return; }
            KeyCode up = UpBind, down = DownBind;
            if (InputBind.IsWheel(up) || InputBind.IsWheel(down))
            {
                wheelRemainder += Input.mouseScrollDelta.y;
                int notches = (int)wheelRemainder; // truncates toward zero; smooth-scroll mice add up
                wheelRemainder -= notches;
                pendingNotches += WheelSteps(up, notches) - WheelSteps(down, notches);
            }
            else wheelRemainder = 0f;
            pendingNotches += KeySteps(up, ref upHeld) - KeySteps(down, ref downHeld);
        }

        /// <summary>Steps a wheel bind gives for this many notches (+ = up).</summary>
        private static int WheelSteps(KeyCode bind, int notches) =>
            bind == InputBind.WheelUp ? Mathf.Max(notches, 0) : bind == InputBind.WheelDown ? Mathf.Max(-notches, 0) : 0;

        /// <summary>Steps from a throttle key this frame: one on press, then repeating while held.</summary>
        private static int KeySteps(KeyCode key, ref float held)
        {
            if (key == KeyCode.None || InputBind.IsWheel(key) || !Input.GetKey(key)) { held = 0f; return 0; }
            if (Input.GetKeyDown(key)) { held = 0f; return 1; }
            float before = held;
            held += Time.unscaledDeltaTime;
            if (held < RepeatDelay) return 0;
            int a = before < RepeatDelay ? 0 : Mathf.FloorToInt((before - RepeatDelay) / RepeatEvery) + 1;
            int b = Mathf.FloorToInt((held - RepeatDelay) / RepeatEvery) + 1;
            return b - a;
        }

        /// <summary>Before the game writes the throttle: what the engine got last tick (auto-hover's own setting).</summary>
        public static void BeforeGame(ControlInputs inputs) => engineThrottle = inputs.throttle;

        public static void Apply(Aircraft ac, ControlInputs inputs)
        {
            var cfg = Plugin.Cfg;
            float abStart = ThrottleInfo.AfterburnerStart(ac);
            HasAfterburner = abStart < 1f;
            float dryMax = HasAfterburner ? Mathf.Max(abStart - 0.01f, 0.05f) : 1f;

            if (ac != current)
            {
                current = ac;
                Percent = Mathf.Clamp(inputs.throttle / dryMax * 100f, 0f, 100f);
                lastGameThrottle = inputs.throttle;
                pendingNotches = 0;
                Hovering = false;
            }

            bool hover = ac.IsAutoHoverEnabled();
            if (hover != Hovering)
            {
                Hovering = hover;
                if (hover) hoverNotches = 0; // auto-hover on: hold altitude until the wheel says otherwise
                else Percent = Mathf.Clamp(engineThrottle / dryMax * 100f, 0f, 100f); // carry on from where auto-hover left the engine
                Plugin.Log.LogInfo(hover ? "Throttle: auto-hover on, the wheel sets climb/descent." : "Throttle: auto-hover off, the wheel is the throttle again.");
            }
            if (hover)
            {
                ApplyHover(inputs, dryMax);
                return;
            }

            // The game's own throttle keys/axis still work: if they moved the throttle, follow them.
            if (Mathf.Abs(inputs.throttle - lastGameThrottle) > 0.0005f)
                Percent = Mathf.Clamp(inputs.throttle / dryMax * 100f, 0f, 100f);
            lastGameThrottle = inputs.throttle;

            if (pendingNotches != 0)
            {
                if (!wheelSeen) { wheelSeen = true; Plugin.Log.LogInfo("Throttle: mouse wheel input received."); }
                Percent = Mathf.Clamp(Percent + pendingNotches * cfg.ThrottleStep.Value, 0f, 100f);
                pendingNotches = 0;
            }

            AfterburnerOn = HasAfterburner && GameManager.flightControlsEnabled && Input.GetKey(cfg.AfterburnerKey.Value);
            inputs.throttle = AfterburnerOn ? 1f : Percent / 100f * dryMax;
            lastAppliedFrame = Time.frameCount;
            ThrottleInfo.ReportWheel(Percent / 100f, AfterburnerOn); // what NOWT-UI's throttle bar shows
        }

        private static void ApplyHover(ControlInputs inputs, float dryMax)
        {
            float step = Mathf.Max(Plugin.Cfg.ThrottleStep.Value, 0.5f) / 100f;
            int maxNotches = Mathf.Max(1, Mathf.CeilToInt((HoverBase - HoverDeadband) / step));

            // The game's own throttle keys/axis still work: if they moved the lever, follow them.
            if (Mathf.Abs(inputs.throttle - lastGameThrottle) > 0.0005f)
            {
                float off = inputs.throttle - HoverBase;
                hoverNotches = Mathf.Abs(off) < HoverDeadband ? 0 : (int)Mathf.Sign(off) * Mathf.Max(1, Mathf.RoundToInt((Mathf.Abs(off) - HoverDeadband) / step));
            }
            lastGameThrottle = inputs.throttle;

            if (pendingNotches != 0)
            {
                hoverNotches = Mathf.Clamp(hoverNotches + pendingNotches, -maxNotches, maxNotches);
                pendingNotches = 0;
            }

            // First notch either way steps just past the dead band, so every notch does something.
            float lever = hoverNotches == 0 ? HoverBase
                : Mathf.Clamp01(HoverBase + Mathf.Sign(hoverNotches) * (HoverDeadband + 0.02f + (Mathf.Abs(hoverNotches) - 1) * step));
            inputs.throttle = lever;
            HoverClimb = hoverNotches == 0 ? 0f : (lever - HoverBase) * HoverClimbPerUnit;
            AfterburnerOn = false;
            lastAppliedFrame = Time.frameCount;
            Percent = Mathf.Clamp(engineThrottle / dryMax * 100f, 0f, 100f);
            ThrottleInfo.ReportWheel(Percent / 100f, false); // the HUD bar shows what auto-hover gives the engine
        }

        // --- On-screen readout ---

        private static GUIStyle style;

        public static void Draw()
        {
            if (Event.current.type != EventType.Repaint || !IsLive || !Plugin.Cfg.ShowThrottleReadout.Value || Cursor.visible || ModCompat.AcesHigh.IntroCinematic || ModCompat.UiPlus.OwnsHud) return;
            if (style == null)
                style = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            string text = Hovering
                ? (HoverClimb == 0f ? "HOVER  HOLD" : $"HOVER  {(HoverClimb > 0f ? "UP" : "DN")} {Mathf.Abs(HoverClimb):0.0} m/s")
                : AfterburnerOn ? "THR  AB" : $"THR  {Mathf.RoundToInt(Percent)}%";
            style.normal.textColor = AfterburnerOn ? new Color(1f, 0.55f, 0.1f) : new Color(0.75f, 1f, 0.75f);
            GUI.Label(new Rect(Screen.width * 0.5f - 260f, Screen.height - 120f, 220f, 30f), text, style);
        }
    }

    [HarmonyPatch(typeof(PilotPlayerState), "PlayerThrottleAxis1Controls")]
    internal static class ThrottlePatch
    {
        private static readonly AccessTools.FieldRef<PilotBaseState, ControlInputs> InputsRef =
            AccessTools.FieldRefAccess<PilotBaseState, ControlInputs>("controlInputs");
        private static readonly AccessTools.FieldRef<PilotBaseState, Pilot> PilotRef =
            AccessTools.FieldRefAccess<PilotBaseState, Pilot>("pilot");

        private static void Prefix(PilotPlayerState __instance)
        {
            ControlInputs inputs = InputsRef(__instance);
            if (inputs != null) WheelThrottle.BeforeGame(inputs);
        }

        private static void Postfix(PilotPlayerState __instance)
        {
            Aircraft ac = PilotRef(__instance)?.aircraft;
            if (!WheelThrottle.AppliesTo(ac)) return;
            ControlInputs inputs = InputsRef(__instance);
            if (inputs == null) return;
            WheelThrottle.Apply(ac, inputs);
            FirstThrottle(__instance, inputs);
        }

        // Game 0.35 cold start: a jet that spawns landed in cockpit view starts with its engine off (BootHandler), and
        // the game starts it the first time its own throttle reads above zero. Our throttle is written after that
        // check, so do the same here or the engine never lights.
        private static readonly AccessTools.FieldRef<PilotPlayerState, bool> UsedRef =
            AccessTools.FieldRefAccess<PilotPlayerState, bool>("hasUsedThrottle");
        private static readonly AccessTools.FieldRef<PilotPlayerState, Action<bool>> FirstUseRef =
            AccessTools.FieldRefAccess<PilotPlayerState, Action<bool>>("OnFirstThrottleUse");

        private static void FirstThrottle(PilotPlayerState state, ControlInputs inputs)
        {
            if (inputs.throttle <= 0f || UsedRef(state)) return;
            UsedRef(state) = true;
            FirstUseRef(state)?.Invoke(false);
        }
    }

    /// <summary>
    /// While the wheel is the throttle, the game's wheel zoom ("Zoom View") reads as zero, except
    /// with the big map open, where the wheel zooms the map (the throttle ignores it there).
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.GetAxis), new[] { typeof(string) })]
    internal static class BlockWheelZoomPatch
    {
        private static void Postfix(string actionName, ref float __result)
        {
            if (__result != 0f && actionName == "Zoom View" && WheelThrottle.WheelLive && !DynamicMap.mapMaximized) __result = 0f;
        }
    }
}

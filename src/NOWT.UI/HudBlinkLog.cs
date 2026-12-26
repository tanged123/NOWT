using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Blink telemetry for the game's world markers (setting "UI Stutter Log"). Eddie sees the friendly, target and
    /// objective markers blink every 2-3 s some flights, and the logs so far don't say why.
    ///
    /// Just before the canvases draw each frame (Canvas.willRenderCanvases, after every mod's LateUpdate), this counts
    /// what would show: the game's flight HUD canvas, the marker layer, unit markers with their image on, and objective
    /// overlays. When the count drops to half or less, or a layer goes off, and comes back within half a second, it logs one
    /// "HUD blink:" line: what went, for how many frames, the camera, and who switched the flight HUD canvas or the
    /// camera state in that window (FlightHud.EnableCanvas and CameraStateManager.SwitchState callers).
    /// Dec 26: the blinks Eddie sees are unit markers vanishing for a few frames in chase view with nothing switched,
    /// so each line also says what state the vanished markers were in on the blink's first frame (see Why), and
    /// CombatHUD.SetLegacyMarkersVisible(false) callers are recorded with the others.
    /// </summary>
    internal static class HudBlinkLog
    {
        private struct Sample
        {
            public bool Canvas, Layer;
            public int Units, Objectives;
        }

        private static readonly AccessTools.FieldRef<FlightHud, Canvas> FlightCanvas = AccessTools.FieldRefAccess<FlightHud, Canvas>("canvas");
        private static readonly AccessTools.FieldRef<CombatHUD, List<HUDUnitMarker>> Markers = AccessTools.FieldRefAccess<CombatHUD, List<HUDUnitMarker>>("markers");
        private static readonly AccessTools.FieldRef<ObjectiveOverlay, Image> Pointer = AccessTools.FieldRefAccess<ObjectiveOverlay, Image>("objectivePointer");
        private static readonly AccessTools.FieldRef<ObjectiveOverlay, Image> Dot = AccessTools.FieldRefAccess<ObjectiveOverlay, Image>("objectiveDot");
        private static readonly AccessTools.FieldRef<HUDUnitMarker, bool> Hidden = AccessTools.FieldRefAccess<HUDUnitMarker, bool>("hidden");

        private const int MaxLines = 600;
        private const float MaxBlink = 0.5f; // "so fast I can't screenshot it": a turn that hides markers behind the camera takes longer

        private static readonly List<KeyValuePair<float, string>> calls = new List<KeyValuePair<float, string>>();
        private static readonly List<ObjectiveOverlay> overlays = new List<ObjectiveOverlay>();
        private static bool hooked, broken, inDip;
        private static Sample last, before, worst;
        private static int dipFrame, lines;
        private static float dipTime, nextOverlayScan;
        private static readonly List<string> groupLines = new List<string>();
        private static readonly HashSet<HUDUnitMarker> shownLast = new HashSet<HUDUnitMarker>();
        private static readonly HashSet<HUDUnitMarker> shownNow = new HashSet<HUDUnitMarker>();
        private static string why;
        private static int markersUpdatedFrame = -1;

        /// <summary>Frame of the last CombatHUD.UpdateMarkers run (postfix), to tell a skipped update from a hiding one.</summary>
        internal static void MarkersUpdated() => markersUpdatedFrame = Time.frameCount;

        private static bool On => Plugin.Cfg.HudStutterLog.Value && !broken && lines < MaxLines;

        /// <summary>Called once from Plugin.Awake.</summary>
        internal static void Init()
        {
            if (hooked) return;
            hooked = true;
            Canvas.willRenderCanvases += OnWillRender;
        }

        /// <summary>Who called: the first few methods above the patched one, skipping Harmony's own frames.</summary>
        private static string Caller()
        {
            var sb = new StringBuilder();
            StackFrame[] frames = new StackTrace(2, false).GetFrames();
            int n = 0;
            if (frames != null)
                foreach (StackFrame f in frames)
                {
                    var m = f.GetMethod();
                    if (m == null) continue;
                    string type = m.DeclaringType?.FullName;
                    // Skip our own prefix and Harmony's patched copy of the method (it has no declaring type).
                    if (type == null || type.StartsWith("HarmonyLib", StringComparison.Ordinal) || type.StartsWith("NOWT.UI.Blink", StringComparison.Ordinal)) continue;
                    sb.Append(n == 0 ? "" : " < ").Append(type).Append('.').Append(m.Name);
                    if (++n == 4) break;
                }
            return sb.ToString();
        }

        internal static void Note(string what)
        {
            if (!On || SceneSingleton<CombatHUD>.i?.aircraft == null) return;
            float now = Time.unscaledTime;
            calls.Add(new KeyValuePair<float, string>(now, $"{what} by {Caller()} (frame {Time.frameCount})"));
            calls.RemoveAll(c => now - c.Key > MaxBlink + 1f);
        }

        private static void OnWillRender()
        {
            if (!On) return;
            try
            {
                CombatHUD hud = SceneSingleton<CombatHUD>.i;
                if (hud == null || hud.aircraft == null) { inDip = false; last = default; HudGroupBlinkLog.Reset(); return; }
                FlightHud fh = SceneSingleton<FlightHud>.i;
                groupLines.Clear();
                HudGroupBlinkLog.Tick(fh != null ? FlightCanvas(fh) : null, groupLines);
                foreach (string line in groupLines) LogLine(line);
                Sample s = Take(hud);
                bool down = Lost(last, s);
                if (!inDip && down)
                {
                    inDip = true;
                    before = last;
                    worst = s;
                    dipFrame = Time.frameCount;
                    dipTime = Time.unscaledTime;
                    why = Why(hud);
                }
                else if (inDip)
                {
                    if (Score(s) < Score(worst)) worst = s;
                    if (!Lost(before, s))
                    {
                        float secs = Time.unscaledTime - dipTime;
                        if (secs <= MaxBlink) Log(before, worst, Time.frameCount - dipFrame, secs);
                        inDip = false;
                    }
                    else if (Time.unscaledTime - dipTime > MaxBlink) inDip = false; // a real change, not a blink
                }
                last = s;
                shownLast.Clear();
                shownLast.UnionWith(shownNow);
            }
            catch (Exception e)
            {
                broken = true;
                Plugin.Log.LogWarning($"HUD blink log off: {e.Message}");
            }
        }

        private static Sample Take(CombatHUD hud)
        {
            var s = new Sample();
            FlightHud fh = SceneSingleton<FlightHud>.i;
            Canvas c = fh != null ? FlightCanvas(fh) : null;
            s.Canvas = c != null && c.isActiveAndEnabled;
            s.Layer = hud.iconLayer != null && hud.iconLayer.gameObject.activeInHierarchy;
            List<HUDUnitMarker> list = Markers(hud);
            shownNow.Clear();
            if (list != null)
                foreach (HUDUnitMarker m in list)
                    if (m?.image != null && m.image.enabled && m.image.gameObject.activeInHierarchy && m.image.color.a > 0.01f)
                    {
                        s.Units++;
                        shownNow.Add(m);
                    }
            if (Time.unscaledTime >= nextOverlayScan)
            {
                nextOverlayScan = Time.unscaledTime + 2f;
                overlays.Clear();
                overlays.AddRange(UnityEngine.Object.FindObjectsByType<ObjectiveOverlay>(FindObjectsSortMode.None));
            }
            foreach (ObjectiveOverlay o in overlays)
            {
                if (o == null) continue;
                Image p = Pointer(o), d = Dot(o);
                if ((p != null && p.enabled && p.gameObject.activeInHierarchy) || (d != null && d.enabled && d.gameObject.activeInHierarchy)) s.Objectives++;
            }
            return s;
        }

        /// <summary>
        /// For the unit markers that were showing last frame and aren't now: what state each is in, by count. Covers
        /// every way the game and NO_Optimisation hide one: drawUnitMarkers off (SetLegacyMarkersVisible), hidden,
        /// outdated with no known position (UpdatePosition returns early), behind the camera's forward plane, the
        /// image's object switched off (NO_Optimisation's distance cull), see-through, or plain image off.
        /// </summary>
        private static string Why(CombatHUD hud)
        {
            int gone = 0, offObject = 0, clear = 0, imageOff = 0, hiddenN = 0, outdatedN = 0, noKnown = 0, behind = 0, selectedN = 0, offScreen = 0;
            CameraStateManager csm = SceneSingleton<CameraStateManager>.i;
            Camera cam = csm != null ? csm.mainCamera : null;
            FactionHQ hq = hud.aircraft != null ? hud.aircraft.NetworkHQ : null;
            foreach (HUDUnitMarker m in shownLast)
            {
                if (m?.image == null || shownNow.Contains(m)) continue;
                gone++;
                if (!m.image.gameObject.activeInHierarchy) offObject++;
                else if (m.image.color.a <= 0.01f) clear++;
                else imageOff++;
                if (Hidden(m)) hiddenN++;
                if (m.selected) selectedN++;
                if (m.unit == null || cam == null) continue;
                GlobalPosition pos = m.unit.GlobalPosition();
                if (m.outdated)
                {
                    outdatedN++;
                    if (hq == null || !hq.TryGetKnownPosition(m.unit, out pos)) { noKnown++; continue; }
                }
                if (Vector3.Dot(pos - csm.transform.GlobalPosition(), csm.transform.forward) < 0f) behind++;
                Vector3 sp = cam.WorldToScreenPoint(pos.ToLocalPosition());
                if (sp.z > 0f && (sp.x < 0f || sp.y < 0f || sp.x > Screen.width || sp.y > Screen.height)) offScreen++;
            }
            int sinceUpdate = markersUpdatedFrame < 0 ? -1 : Time.frameCount - markersUpdatedFrame;
            return $" Markers gone {gone}: image off {imageOff}, object off {offObject}, see-through {clear};"
                   + $" hidden {hiddenN}, outdated {outdatedN} ({noKnown} with no known position), behind camera {behind}, off screen {offScreen}, selected {selectedN}."
                   + $" drawUnitMarkers {hud.drawUnitMarkers}, markers updated {sinceUpdate} frame(s) ago, camera state {csm?.currentState?.GetType().Name ?? "none"}.";
        }

        private static int Score(Sample s) => (s.Canvas ? 1000 : 0) + (s.Layer ? 1000 : 0) + s.Units + s.Objectives;

        /// <summary>A layer went off, or the unit markers or objectives dropped to half or less (from at least 2).</summary>
        private static bool Lost(Sample was, Sample now) =>
            (was.Canvas && !now.Canvas) || (was.Layer && !now.Layer)
            || (was.Units >= 2 && now.Units * 2 <= was.Units)
            || (was.Objectives >= 1 && now.Objectives == 0);

        private static void Log(Sample was, Sample low, int frames, float secs)
        {
            lines++;
            var sb = new StringBuilder();
            sb.Append($"HUD blink: {frames} frame(s), {secs * 1000f:F0} ms from frame {dipFrame}.");
            sb.Append($" Flight HUD canvas {OnOff(was.Canvas)}->{OnOff(low.Canvas)}, marker layer {OnOff(was.Layer)}->{OnOff(low.Layer)},");
            sb.Append($" unit markers {was.Units}->{low.Units}, objectives {was.Objectives}->{low.Objectives}; camera {CameraStateManager.cameraMode}.");
            sb.Append(why);
            float from = dipTime - 0.5f;
            bool any = false;
            foreach (var c in calls)
            {
                if (c.Key < from) continue;
                sb.Append(any ? " | " : " Calls: ").Append(c.Value);
                any = true;
            }
            if (!any) sb.Append(" No EnableCanvas, SwitchState or drawUnitMarkers-off call around it.");
            Plugin.Log.LogInfo(sb.ToString());
            if (lines == MaxLines) Plugin.Log.LogInfo("HUD blink: that's the limit for this session; no more blink lines.");
        }

        /// <summary>A fixed-HUD blink line (HudGroupBlinkLog), with the switch calls around it, under the same line limit.</summary>
        private static void LogLine(string line)
        {
            if (lines >= MaxLines) return;
            lines++;
            var sb = new StringBuilder(line);
            float from = Time.unscaledTime - MaxBlink - 0.5f;
            bool any = false;
            foreach (var c in calls)
            {
                if (c.Key < from) continue;
                sb.Append(any ? " | " : " Calls: ").Append(c.Value);
                any = true;
            }
            Plugin.Log.LogInfo(sb.ToString());
            if (lines == MaxLines) Plugin.Log.LogInfo("HUD blink: that's the limit for this session; no more blink lines.");
        }

        private static string OnOff(bool b) => b ? "on" : "off";
    }

    [HarmonyPatch(typeof(FlightHud), nameof(FlightHud.EnableCanvas))]
    internal static class BlinkEnableCanvasPatch
    {
        private static void Prefix(bool enable) => HudBlinkLog.Note($"FlightHud.EnableCanvas({enable})");
    }

    [HarmonyPatch(typeof(CombatHUD), nameof(CombatHUD.SetLegacyMarkersVisible))]
    internal static class BlinkLegacyMarkersPatch
    {
        private static void Prefix(bool visible)
        {
            if (!visible) HudBlinkLog.Note("CombatHUD.SetLegacyMarkersVisible(False)");
        }
    }

    [HarmonyPatch(typeof(CombatHUD), "UpdateMarkers")]
    internal static class BlinkMarkersUpdatedPatch
    {
        // Postfix runs even when NO_Optimisation's prefix replaces the original.
        private static void Postfix() => HudBlinkLog.MarkersUpdated();
    }

    [HarmonyPatch(typeof(CameraStateManager), nameof(CameraStateManager.SwitchState))]
    internal static class BlinkSwitchStatePatch
    {
        private static void Prefix(CameraBaseState state) => HudBlinkLog.Note($"SwitchState({state?.GetType().Name ?? "null"})");
    }
}

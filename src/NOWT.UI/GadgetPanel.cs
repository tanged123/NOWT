using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The moving parts only some aircraft have, in style B: a column under the damage diagram at (60, 616), one row per
    /// gadget the aircraft carries, for as long as it is flown (dimmed at rest). Each row is a reading and the control
    /// mode. The diagram itself shows the part moving (MovingGlyph); where it can't, the row has a small picture:
    /// • NOZZLE (Vortex, Vagrant, Medusa): side view, exhaust straight back at 0°, straight down at 90°;
    /// • TILT (Tarantula): side view, rotors up at 0°, forward at 90°, the game's own numbers;
    /// • SWEEP (Alkyon): top view, wings swept back;
    /// • PUSHER (Ibis) and other thrust on the extra control axis: a bar from the middle, up = forward;
    /// • ROTOR RPM (helicopters): a bar with a tick at the game's low RPM limit; inverse below it.
    /// With the damage diagram left where the game puts it (HudMoveDamage off) the column is under the speed block.
    /// The short tick on the pictures is where the part is told to go, while it is still moving. Nozzles and rotors turn
    /// inverse while their thrust points down. These replace the game's gauges, which GameHudHider hides.
    /// • REVERSE (Mercator) and AUTOHOVER only outside the cockpit, when the game shows them on the cockpit glass alone.
    /// Gadgets are found by the game's own interfaces and gauges, so modded aircraft get them too.
    /// </summary>
    internal class GadgetPanel
    {
        private const float X = 310, Y = 684, W = 220, RowH = 44, Pic = 36;
        private const float GlyphX = 60, GlyphY = 616; // under the damage diagram, whose bottom left is (60, 610)

        private readonly RectTransform root;
        private readonly Transform bySpeed, byGlyph;
        private readonly MovingGlyph glyph;
        private bool? under;
        private readonly List<Row> rows = new List<Row>();
        private int used;

        private Aircraft forAc;
        private HUDAppManager forApps;
        private Aircraft brokenFor;

        private INozzleGauge nozzle;
        private float nozzleLimit; // degrees at full deflection, 0 if unknown
        private IWingAngleGauge wing;
        private bool sweep;
        private FieldInfo nozzleMode, wingMode;
        private CompoundHeloController pusher;
        private CustomAxis1Gauge axisGauge;
        private float axisSplit, axisIdle;
        private string axisLabel;
        private RPMGauge rpmGauge;
        private float rpmMin, rpmMax;
        private ReverseThrustGauge reverseGauge;
        private AutopilotIndicator hoverIcon;

        private static readonly FieldInfo AxisSplitField = AccessTools.Field(typeof(CustomAxis1Gauge), "axisSplitPosition");
        private static readonly FieldInfo AxisIdleField = AccessTools.Field(typeof(CustomAxis1Gauge), "idleZone");
        private static readonly FieldInfo AxisLabelField = AccessTools.Field(typeof(CustomAxis1Gauge), "label");
        private static readonly FieldInfo RpmSourcesField = AccessTools.Field(typeof(RPMGauge), "sources");
        private static readonly FieldInfo RpmMinField = AccessTools.Field(typeof(RPMGauge), "warningThreshold");
        private static readonly FieldInfo RpmMaxField = AccessTools.Field(typeof(RPMGauge), "maxRPM");
        private static readonly FieldInfo PusherModeField = AccessTools.Field(typeof(CompoundHeloController), "thrustMode");
        private static readonly FieldInfo SwivelLimitField = AccessTools.Field(typeof(DuctedThrustSystem), "swivelLimit");

        /// <summary>Board y where the last reading ends; 0 without any.</summary>
        internal static float Bottom { get; private set; }

        /// <summary>The pusher's setting now, -1..1; 0 without one.</summary>
        public float Pusher { get; private set; }

        /// <param name="dock">What the damage diagram hangs in, so the readings move with it.</param>
        public GadgetPanel(Transform parent, Transform dock, MovingGlyph glyph)
        {
            bySpeed = parent;
            byGlyph = dock;
            this.glyph = glyph;
            root = HudB.ScreenBox(parent, "Gadgets", X, Y, W, RowH * 4);
        }

        public void Update(Aircraft ac)
        {
            if (ac == brokenFor) { Bottom = 0f; return; }
            Pusher = 0f;
            try
            {
                Place(Plugin.Cfg.HudMoveDamage.Value);
                HUDAppManager apps = SceneSingleton<HUDAppManager>.i;
                if (ac != forAc || apps != forApps) Find(ac, apps);
                used = 0;
                ControlInputs inputs = ac.GetInputs();
                Nozzle(inputs);
                Wing(inputs);
                Axis(inputs);
                RotorRpm();
                GlassOnly(ac, inputs);
            }
            catch (Exception e)
            {
                // A modded aircraft's part misbehaving mustn't take the whole HUD down.
                brokenFor = ac;
                used = 0;
                Plugin.Log.LogWarning($"HUD: aircraft gadgets turned off for this aircraft: {e}");
            }
            for (int i = used; i < rows.Count; i++) rows[i].Show(false);
            Bottom = used > 0 ? (under == true ? GlyphY : Y) + used * RowH : 0f;
        }

        private void Place(bool underGlyph)
        {
            if (under == underGlyph) return;
            under = underGlyph;
            root.SetParent(underGlyph ? byGlyph : bySpeed, false);
            // The diagram hangs from the middle of the left edge.
            root.anchorMin = root.anchorMax = new Vector2(0f, underGlyph ? 0.5f : 1f);
            root.anchoredPosition = underGlyph ? new Vector2(GlyphX, 540f - GlyphY) : new Vector2(X, -Y);
        }

        /// <summary>The small picture, unless the damage diagram is up and shows that part moving itself.</summary>
        private static Picture Unless(bool shown, Picture p) => shown && Plugin.Cfg.HudDamageAlwaysOn.Value ? Picture.None : p;

        private void Find(Aircraft ac, HUDAppManager apps)
        {
            forAc = ac;
            forApps = apps;

            nozzle = ac.GetComponentInChildren<INozzleGauge>(true);
            nozzleLimit = nozzle is SwivelDuctSystem ? 90f
                : nozzle is DuctedThrustSystem ? Convert.ToSingle(SwivelLimitField.GetValue(nozzle)) : 0f;
            nozzleMode = ModeField(nozzle);

            // On the aircraft's root, where the game looks: the Alkyon has a second swing wing controller, for its tail.
            wing = ac.GetComponent<IWingAngleGauge>() ?? ac.GetComponentInChildren<IWingAngleGauge>(true);
            // A mod's own swing wing has the game's gauge too, but isn't the game's class.
            sweep = wing is SwingWingController || wing != null && !(wing is TiltWingController) && wing.GetUpperAngleLimit() < 80f;
            wingMode = ModeField(wing);

            pusher = ac.GetComponentInChildren<CompoundHeloController>(true);
            axisGauge = apps != null ? apps.GetComponentInChildren<CustomAxis1Gauge>(true) : null;
            axisSplit = axisGauge != null ? (float)AxisSplitField.GetValue(axisGauge) : 0.5f;
            axisIdle = axisGauge != null ? (float)AxisIdleField.GetValue(axisGauge) : 0.03f;
            var label = axisGauge != null ? AxisLabelField.GetValue(axisGauge) as TextMeshProUGUI : null;
            axisLabel = GadgetText.AxisLabel(label != null ? label.text : null, pusher != null);

            rpmGauge = apps != null ? apps.GetComponentInChildren<RPMGauge>(true) : null;
            rpmMin = rpmGauge != null ? (float)RpmMinField.GetValue(rpmGauge) : 0f;
            rpmMax = rpmGauge != null ? (float)RpmMaxField.GetValue(rpmGauge) : 0f;

            reverseGauge = apps != null ? apps.GetComponentInChildren<ReverseThrustGauge>(true) : null;
            hoverIcon = apps != null ? apps.GetComponentInChildren<AutopilotIndicator>(true) : null;

            var found = new List<string>();
            if (nozzle != null) found.Add("nozzles");
            if (wing != null) found.Add(sweep ? "swing wing" : "tilt");
            if (pusher != null || axisGauge != null) found.Add(axisLabel.ToLowerInvariant());
            if (rpmGauge != null) found.Add("rotor RPM");
            if (reverseGauge != null) found.Add("thrust reverser");
            if (found.Count > 0) Plugin.Log.LogInfo($"HUD: {ac.definition?.name} has gadgets: {string.Join(", ", found)}.");
        }

        /// <summary>Where the game's systems (and mods copying them) keep their control mode; null if there is none.</summary>
        private static FieldInfo ModeField(object system)
        {
            if (system == null) return null;
            Type t = system.GetType();
            foreach (string name in new[] { "swivelDuctMode", "swingWingMode", "mode", "autoTilt" })
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null) return f;
            }
            return null;
        }

        /// <summary>An interface field doesn't see Unity's "destroyed" null.</summary>
        private static bool Alive(object component) => component is Component c && c != null;

        private void Nozzle(ControlInputs inputs)
        {
            if (!Alive(nozzle)) return;
            float a = nozzle.GetNozzleAngle();
            string mode = GadgetText.Mode(nozzleMode?.GetValue(nozzle)?.ToString());
            Row r = Next();
            r.Text("NOZZLE " + GadgetText.Degrees(a), mode, inverse: mode == "HOVER" || a >= 45f, rest: a < 1f && mode != "HOVER");
            r.Angle(Unless(glyph.ShowsNozzles, Picture.Nozzle), a, nozzleLimit > 0f ? (1f - inputs.customAxis1) * nozzleLimit : a);
        }

        private void Wing(ControlInputs inputs)
        {
            if (!Alive(wing)) return;
            float a = wing.GetWingAngle();
            float lo = wing.GetLowerAngleLimit(), hi = wing.GetUpperAngleLimit();
            if (Mathf.Approximately(lo, hi)) return; // nothing to read
            // Wings that sweep by themselves follow no axis.
            float told = sweep && !(wing is SwingWingController) ? a : Mathf.Lerp(lo, hi, inputs.customAxis1);
            string mode = GadgetText.Mode(wingMode?.GetValue(wing)?.ToString());
            Row r = Next();
            // At rest for forward flight: wings spread, or rotors facing forward.
            if (sweep) r.Text((glyph.Motion ?? "SWEEP") + " " + GadgetText.Degrees(a), mode, inverse: false, rest: a - lo < 1f);
            else r.Text("TILT " + GadgetText.Degrees(a), mode, inverse: a <= 45f, rest: hi - a < 1f);
            r.Angle(Unless(glyph.ShowsWings, sweep ? Picture.Sweep : Picture.Tilt), a, told);
        }

        private void Axis(ControlInputs inputs)
        {
            if (pusher == null && axisGauge == null) return;
            float s = GadgetText.AxisSetting(inputs.customAxis1, axisSplit, axisIdle);
            string mode = "";
            if (pusher != null)
            {
                Pusher = s;
                mode = PusherModeField.GetValue(pusher).ToString() == "failsafe" ? "FAIL-SAFE" : pusher.enabled ? "AUTO" : "MANUAL";
            }
            Row r = Next();
            r.Text(axisLabel + " " + GadgetText.Percent(s), mode, inverse: false, rest: s == 0f);
            bool twoWay = axisSplit > axisIdle;
            if (Unless(pusher != null && glyph.ShowsPusher, Picture.Bar) == Picture.None) r.NoPicture();
            else r.Bar(s, twoWay ? -1f : 0f, 1f, 0f);
        }

        private void RotorRpm()
        {
            if (rpmGauge == null || !(RpmSourcesField.GetValue(rpmGauge) is List<IEngine> sources)) return; // null until the gauge starts
            float sum = 0f;
            int n = 0;
            foreach (IEngine e in sources)
                if (Alive(e)) { sum += e.GetRPM(); n++; }
            if (n == 0) return;
            float rpm = sum / n;
            Row r = Next();
            r.Text("ROTOR " + Mathf.RoundToInt(rpm), "RPM", inverse: rpm < rpmMin, rest: false);
            r.Bar(rpm, 0f, Mathf.Max(rpmMax, rpmMin + 1f), rpmMin);
        }

        /// <summary>
        /// The game keeps these two itself. With its 3D HUD on, some aircraft have them on the cockpit glass only, so
        /// from outside there is nothing: say it here then.
        /// </summary>
        private void GlassOnly(Aircraft ac, ControlInputs inputs)
        {
            if (!ChaseMarkersPatch.FlatOverride) return;
            if (reverseGauge != null && !reverseGauge.isActiveAndEnabled && inputs.customAxis1 <= 0.5f)
                Next().TextOnly("REVERSE THRUST");
            if (hoverIcon != null && !hoverIcon.isActiveAndEnabled && ac.IsAutoHoverEnabled())
                Next().TextOnly("AUTOHOVER");
        }

        private Row Next()
        {
            if (used == rows.Count) rows.Add(new Row(root, used * RowH));
            Row r = rows[used++];
            r.Show(true);
            return r;
        }

        private enum Picture { None, Nozzle, Tilt, Sweep, Bar }

        /// <summary>One gadget: a 36 px picture, the reading beside it and the mode under that.</summary>
        private sealed class Row
        {
            private const float R = 22f, BarX = 14f, BarW = 10f;
            private static readonly Vector2 NozzlePivot = new Vector2(26, 10), TiltPivot = new Vector2(10, 27), WingRoot = new Vector2(18, 13);

            private readonly RectTransform root;
            private readonly CanvasGroup group;
            private readonly HudB.Tag main;
            private readonly TextMeshProUGUI sub;
            private readonly HudB.Lines still, moving, target;
            private readonly Image fill;
            private Picture drawn = Picture.None;
            private float textX = float.NaN;
            private float drawnValue = float.NaN, drawnTarget = float.NaN, barMin, barMax, barMark;

            public Row(Transform parent, float y)
            {
                root = HudB.Box(parent, "Gadget", 0, y, W, RowH);
                group = root.gameObject.AddComponent<CanvasGroup>();
                still = HudB.LinesAt(root, "Still", 0, 0, Pic, Pic, 1f);
                still.color = HudB.WithAlpha(HudB.Ink, 0.6f);
                moving = HudB.LinesAt(root, "Moving", 0, 0, Pic, Pic, 2.5f);
                target = HudB.LinesAt(root, "Target", 0, 0, Pic, Pic, 1.5f);
                fill = HudB.Fill(root, "Fill", BarX + 2, 0, BarW - 4, 0);
                main = new HudB.Tag(root, "Reading", 16, TextAlignmentOptions.MidlineLeft);
                HudB.At(main.Rect, Pic + 2, 0, 10, 22);
                sub = HudB.LabelAt(root, "Mode", 12, Pic + 8, 22, W - Pic - 8, alpha: 0.85f);
            }

            public void Show(bool on)
            {
                if (root.gameObject.activeSelf != on) root.gameObject.SetActive(on);
            }

            public void Text(string reading, string mode, bool inverse, bool rest)
            {
                main.Set(reading, inverse);
                Ui.SetText(sub, mode);
                float a = rest ? 0.65f : 1f;
                if (group.alpha != a) group.alpha = a;
            }

            public void TextOnly(string text)
            {
                Text(text, "", inverse: true, rest: false);
                NoPicture();
            }

            public void NoPicture() => Use(Picture.None);

            public void Angle(Picture p, float angle, float told)
            {
                Use(p);
                if (p == Picture.None) return;
                if (Changed(ref drawnValue, angle))
                {
                    moving.Clear();
                    Vector2 o = Pivot(p), d = Dir(p, angle);
                    moving.Add(false, o, o + d * R * Reach(p));
                    if (p == Picture.Sweep) moving.Add(false, o, o + new Vector2(-d.x, d.y) * R * Reach(p));
                }
                if (Mathf.Abs(told - angle) < 2f) told = float.NaN; // there already
                if (Changed(ref drawnTarget, told))
                {
                    target.Clear();
                    if (!float.IsNaN(told))
                    {
                        Vector2 o = Pivot(p), d = Dir(p, told);
                        float r = R * Reach(p);
                        target.Add(false, o + d * (r - 5f), o + d * (r + 3f));
                        if (p == Picture.Sweep)
                        {
                            d.x = -d.x;
                            target.Add(false, o + d * (r - 5f), o + d * (r + 3f));
                        }
                    }
                }
            }

            /// <summary>A thin upright bar from min to max, filled from zero, with a tick at mark.</summary>
            public void Bar(float value, float min, float max, float mark)
            {
                Use(Picture.Bar);
                if (barMin != min || barMax != max || barMark != mark || still.IsEmpty)
                {
                    barMin = min; barMax = max; barMark = mark;
                    drawnValue = float.NaN;
                    still.Clear();
                    still.Add(true, new Vector2(BarX, 0), new Vector2(BarX + BarW, 0), new Vector2(BarX + BarW, Pic), new Vector2(BarX, Pic));
                    if (mark > min) still.Add(false, new Vector2(BarX - 5, BarY(mark)), new Vector2(BarX + BarW + 5, BarY(mark)));
                }
                value = Mathf.Clamp(value, min, max);
                if (!Changed(ref drawnValue, value, (max - min) / 200f)) return;
                float a = BarY(value), b = BarY(Mathf.Max(0f, min));
                HudB.At(fill.rectTransform, BarX + 2, Mathf.Min(a, b), BarW - 4, Mathf.Abs(a - b));
            }

            private float BarY(float v) => Pic - Mathf.InverseLerp(barMin, barMax, v) * Pic;

            /// <summary>Switch the row to another picture: rows are shared, first come first served.</summary>
            private void Use(Picture p)
            {
                float x = p == Picture.None ? -6f : Pic + 2f; // without a picture the letters line up with the diagram
                if (x != textX)
                {
                    textX = x;
                    main.Rect.anchoredPosition = new Vector2(x, 0f);
                    sub.rectTransform.anchoredPosition = new Vector2(x + 6f, -22f);
                }
                if (p == drawn) return;
                drawn = p;
                drawnValue = drawnTarget = float.NaN;
                still.Clear(); moving.Clear(); target.Clear();
                fill.enabled = p == Picture.Bar;
                if (p == Picture.Nozzle) still.Add(false, Arc(p, 0f, 120f));
                else if (p == Picture.Tilt) still.Add(false, Arc(p, -20f, 90f));
                else if (p == Picture.Sweep) still.Add(false, new Vector2(18, 2), new Vector2(18, Pic - 2)); // the fuselage
            }

            private static Vector2[] Arc(Picture p, float from, float to)
            {
                const int n = 16;
                var pts = new Vector2[n + 1];
                for (int i = 0; i <= n; i++) pts[i] = Pivot(p) + Dir(p, Mathf.Lerp(from, to, i / (float)n)) * R;
                return pts;
            }

            private static Vector2 Pivot(Picture p) => p == Picture.Nozzle ? NozzlePivot : p == Picture.Tilt ? TiltPivot : WingRoot;
            private static float Reach(Picture p) => p == Picture.Sweep ? 0.75f : 1f;

            /// <summary>Unit vector in the picture (y down, nose to the right; from above with the nose up for SWEEP).</summary>
            private static Vector2 Dir(Picture p, float degrees)
            {
                float a = degrees * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
                return p == Picture.Nozzle ? new Vector2(-c, s) : p == Picture.Tilt ? new Vector2(s, -c) : new Vector2(c, s);
            }

            /// <summary>True, and remembers the value, when it moved enough to redraw. NaN means nothing drawn.</summary>
            private static bool Changed(ref float last, float now, float step = 0.25f)
            {
                if (float.IsNaN(last) && float.IsNaN(now)) return false;
                if (Mathf.Abs(now - last) < step) return false; // false with a NaN on either side
                last = now;
                return true;
            }
        }
    }
}

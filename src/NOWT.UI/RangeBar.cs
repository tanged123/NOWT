using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Missile range bar in style B (board "Flight HUD · B Collimated", left 1662 top 350, 150x320).
    /// Replaces the game's green range ladder and its big "no shoot" X (HUDMissileState), using the
    /// game's own numbers on a square-root scale: a dim spine, a bracket from MAX to MIN, a solid strip
    /// from NEZ to MIN, hatching below MIN, a caret at the target's range with its distance on the left,
    /// the state on top (inverse while it can fire or is too close) and the unit under the bar.
    /// The crosshair shows an X while the missile can't be fired (see CantFire).
    /// </summary>
    internal class RangeBar
    {
        /// <summary>True when a missile is selected with a target but can't be fired (the crosshair shows an X).</summary>
        public static bool CantFire { get; private set; }

        // Board frame: the component's top-left at (1662, 350); spine at x 74 from y 40, 260 long.
        private const float X0 = 1662, Y0 = 350, W = 150, H = 320;
        private const float SpineX = 74, TrackTop = 40, TrackH = 260, BracketX = 70, BracketW = 10;

        private enum State { Out, Range, Nez, Close, Other }

        private readonly RectTransform root;
        private readonly HudB.Tag chip;
        private readonly HudB.Lines bracket, hatch;
        private readonly Image nezFill;
        private readonly TextMeshProUGUI maxL, nezL, minL, dist, unit;
        private readonly RectTransform caret;
        private float lastMaxY = -1, lastMinY = -1, lastHatchH = -1;

        public RangeBar(Transform parent)
        {
            root = HudB.ScreenBox(parent, "RangeBar", X0, Y0, W, H);
            chip = new HudB.Tag(root, "State", 14);
            HudB.At(chip.Rect, 25, 0, 100, 22);
            HudB.Fill(root, "Spine", SpineX, TrackTop, 1.5f, TrackH, HudB.InkDim);
            bracket = HudB.LinesAt(root, "Bracket", 0, 0, W, H);
            nezFill = HudB.Fill(root, "Nez", BracketX + 6, 0, 4, 0);
            hatch = HudB.LinesAt(root, "Hatch", BracketX, 0, 12, 0, 1.5f);
            hatch.color = new Color(HudB.Ink.r, HudB.Ink.g, HudB.Ink.b, 0.6f);
            maxL = HudB.LabelAt(root, "Max", 12, 84, 0, 70);
            nezL = HudB.LabelAt(root, "Nez", 12, 84, 0, 70);
            minL = HudB.LabelAt(root, "Min", 12, 84, 0, 70);
            caret = HudB.CaretAt(root, "Caret", 56, 0, 12, 14).rectTransform;
            dist = HudB.LabelAt(root, "Dist", 13, 0, 0, 52, TextAlignmentOptions.TopRight);
            unit = HudB.LabelAt(root, "Unit", 11, 0, 306, W, TextAlignmentOptions.Top, 0.85f);
            root.gameObject.SetActive(false);
        }

        /// <summary>The bar's unit: KM in metric, NM otherwise (one unit for every number on it).</summary>
        private static bool Metric => PlayerSettings.unitSystem == PlayerSettings.UnitSystem.Metric;
        private static string Num(float m) => (Metric ? m * 0.001f : m * 0.000539957f).ToString("F1");

        public void Update()
        {
            MissileTap.Data d = MissileTap.Current;
            bool show = Plugin.Cfg.HudRangeBar.Value && d.valid;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) { CantFire = false; return; }

            float max = Mathf.Max(d.maxRange, 1f), min = Mathf.Clamp(d.minRange, 0f, max);
            bool nezValid = d.noEscapeRange < max * 0.9f && d.noEscapeRange > min;
            float nez = nezValid ? d.noEscapeRange : max;
            float scale = max * 1.55f; // MAX sits about a fifth down the track, as on the board
            float Y(float m) => TrackTop + TrackH * (1f - Mathf.Sqrt(Mathf.Clamp(m, 0f, scale) / scale));

            // State, same order as the game's own checks.
            State st;
            if (d.maxTargetDist > max) st = State.Out;
            else if (d.minTargetDist < min) st = State.Close;
            else if (!d.requirementsMet) st = State.Other;
            else if (nezValid && d.maxTargetDist < nez) st = State.Nez;
            else st = State.Range;
            CantFire = st != State.Nez && st != State.Range;

            float yMax = Mathf.Round(Y(max)), yNez = Y(nez), yMin = Mathf.Round(Y(min)), yEnd = TrackTop + TrackH;

            // MAX-MIN bracket, open on the spine side
            if (yMax != lastMaxY || yMin != lastMinY)
            {
                lastMaxY = yMax; lastMinY = yMin;
                bracket.Clear();
                bracket.Add(false, new Vector2(BracketX, yMax), new Vector2(BracketX + BracketW, yMax),
                    new Vector2(BracketX + BracketW, yMin), new Vector2(BracketX, yMin));
            }
            bool nezOn = nezValid && yMin - yNez > 0.5f;
            if (nezFill.enabled != nezOn) nezFill.enabled = nezOn;
            if (nezOn) HudB.At(nezFill.rectTransform, BracketX + 6, yNez, 4, yMin - yNez);

            // too close: hatching from MIN to the end of the track
            float hh = Mathf.Round(yEnd - yMin);
            bool hatchOn = min > 0f && hh > 1f;
            if (hatch.enabled != hatchOn) hatch.enabled = hatchOn;
            if (hatchOn)
            {
                HudB.At(hatch.rectTransform, BracketX, yMin, 12, hh);
                if (hh != lastHatchH) { lastHatchH = hh; Hatch(hatch, 12, hh); }
            }

            Mark(maxL, "MAX", max, yMax, true);
            Mark(nezL, "NEZ", nez, yNez, nezValid);
            Mark(minL, "MIN", min, yMin, min > 0f);

            // caret at the target, its distance left of it
            float yT = Mathf.Clamp(Y(d.maxTargetDist), TrackTop, yEnd);
            caret.anchoredPosition = new Vector2(56, -(yT - 7));
            dist.rectTransform.anchoredPosition = new Vector2(0, -(yT - 9));
            Ui.SetText(dist, Num(d.maxTargetDist));
            Ui.SetText(unit, Metric ? "KM" : "NM");

            string title;
            bool inverse;
            switch (st)
            {
                case State.Range: title = "IN RANGE"; inverse = true; break;
                case State.Nez: title = "NO ESCAPE"; inverse = true; break;
                case State.Close: title = "TOO CLOSE"; inverse = true; break;
                case State.Other: title = string.IsNullOrEmpty(d.hint) ? "NO SHOT" : d.hint.Trim().ToUpperInvariant(); inverse = false; break;
                default: title = "OUT OF RANGE"; inverse = false; break;
            }
            float w = chip.Set(title, inverse, faded: !inverse);
            chip.Rect.anchoredPosition = new Vector2(75 - w / 2f, 0);
        }

        private static void Mark(TextMeshProUGUI l, string key, float meters, float y, bool show)
        {
            if (l.gameObject.activeSelf != show) l.gameObject.SetActive(show);
            if (!show) return;
            l.rectTransform.anchoredPosition = new Vector2(84, -(y - 8));
            Ui.SetText(l, key + " " + Num(meters));
        }

        /// <summary>Diagonal stripes every 5 px (lines x + y = c) clipped to a w x h box.</summary>
        private static void Hatch(HudB.Lines l, float w, float h)
        {
            l.Clear();
            for (float c = 3f; c < w + h; c += 5f)
            {
                var a = new Vector2(Mathf.Min(c, w), c - Mathf.Min(c, w));
                var b = new Vector2(c - Mathf.Min(c, h), Mathf.Min(c, h));
                l.Add(false, a, b);
            }
        }
    }

    /// <summary>
    /// Reads the game's missile HUD state each frame (its numbers drive the new range bar) and hides
    /// the game's own range ladder and "no shoot" X while the new HUD shows.
    /// </summary>
    [HarmonyPatch(typeof(HUDMissileState), nameof(HUDMissileState.UpdateWeaponDisplay))]
    internal static class MissileTap
    {
        internal struct Data
        {
            public bool valid, requirementsMet;
            public float maxTargetDist, minTargetDist, minRange, maxRange, noEscapeRange;
            public string hint;
        }

        private static readonly AccessTools.FieldRef<HUDMissileState, bool> HiddenRef = AccessTools.FieldRefAccess<HUDMissileState, bool>("hidden");
        private static readonly AccessTools.FieldRef<HUDMissileState, bool> MetRef = AccessTools.FieldRefAccess<HUDMissileState, bool>("allRequirementsMet");
        private static readonly AccessTools.FieldRef<HUDMissileState, float> MaxDistRef = AccessTools.FieldRefAccess<HUDMissileState, float>("maxTargetDist");
        private static readonly AccessTools.FieldRef<HUDMissileState, float> MinDistRef = AccessTools.FieldRefAccess<HUDMissileState, float>("minTargetDist");
        private static readonly AccessTools.FieldRef<HUDMissileState, float> MinRangeRef = AccessTools.FieldRefAccess<HUDMissileState, float>("minRange");
        private static readonly AccessTools.FieldRef<HUDMissileState, float> MaxRangeRef = AccessTools.FieldRefAccess<HUDMissileState, float>("maxRange");
        private static readonly AccessTools.FieldRef<HUDMissileState, float> NezRef = AccessTools.FieldRefAccess<HUDMissileState, float>("noEscapeRange");
        private static readonly AccessTools.FieldRef<HUDMissileState, TextMeshProUGUI> HintRef = AccessTools.FieldRefAccess<HUDMissileState, TextMeshProUGUI>("hint");

        private static Data data;
        private static int frame = -10;

        /// <summary>This frame's numbers; invalid when no missile is selected or nothing is targeted.</summary>
        public static Data Current => Time.frameCount - frame <= 2 ? data : default;

        /// <summary>Numbers from another sight (LaserTap) for the range bar this frame.</summary>
        internal static void Feed(Data d)
        {
            data = d;
            frame = Time.frameCount;
        }

        private static void Postfix(HUDMissileState __instance)
        {
            bool replace = HudRoot.Visible && Plugin.Cfg.HudRangeBar.Value;
            var group = __instance.GetComponent<CanvasGroup>();
            if (replace && group == null) group = __instance.gameObject.AddComponent<CanvasGroup>();
            if (group != null)
            {
                float a = replace ? 0f : 1f;
                if (group.alpha != a) group.alpha = a;
            }

            frame = Time.frameCount;
            TextMeshProUGUI hint = HintRef(__instance);
            data = new Data
            {
                valid = !HiddenRef(__instance),
                requirementsMet = MetRef(__instance),
                maxTargetDist = MaxDistRef(__instance),
                minTargetDist = MinDistRef(__instance),
                minRange = MinRangeRef(__instance),
                maxRange = MaxRangeRef(__instance),
                noEscapeRange = NezRef(__instance),
                hint = hint != null ? hint.text : null
            };
        }
    }

    /// <summary>
    /// Laser-guided missiles (AGR ...) on the range bar: the game's HUDLaserGuidedState numbers each frame.
    /// MAX = its smoothed max range (from the missile's flight model at your speed and height), MIN = the
    /// weapon's minimum range, caret = distance to the target. No NEZ (passed as max, which the bar treats
    /// as none). Its hint (OUT OF ARC, NOT LASED ...) shows on the chip when the range is fine but it
    /// still can't fire.
    /// </summary>
    [HarmonyPatch(typeof(HUDLaserGuidedState), nameof(HUDLaserGuidedState.UpdateWeaponDisplay))]
    internal static class LaserTap
    {
        private static readonly AccessTools.FieldRef<HUDLaserGuidedState, bool> HiddenRef = AccessTools.FieldRefAccess<HUDLaserGuidedState, bool>("hidden");
        private static readonly AccessTools.FieldRef<HUDLaserGuidedState, bool> MetRef = AccessTools.FieldRefAccess<HUDLaserGuidedState, bool>("allRequirementsMet");
        private static readonly AccessTools.FieldRef<HUDLaserGuidedState, float> DistRef = AccessTools.FieldRefAccess<HUDLaserGuidedState, float>("targetDist");
        private static readonly AccessTools.FieldRef<HUDLaserGuidedState, float> MinRangeRef = AccessTools.FieldRefAccess<HUDLaserGuidedState, float>("minRange");
        private static readonly AccessTools.FieldRef<HUDLaserGuidedState, float> MaxRangeRef = AccessTools.FieldRefAccess<HUDLaserGuidedState, float>("maxRangeSmoothed");
        private static readonly AccessTools.FieldRef<HUDLaserGuidedState, TextMeshProUGUI> HintRef = AccessTools.FieldRefAccess<HUDLaserGuidedState, TextMeshProUGUI>("hint");

        private static void Postfix(HUDLaserGuidedState __instance, bool __runOriginal)
        {
            if (!__runOriginal) return; // held back by Hud.AfterCamera; runs again after the camera
            float max = MaxRangeRef(__instance), dist = DistRef(__instance);
            TextMeshProUGUI hint = HintRef(__instance);
            MissileTap.Feed(new MissileTap.Data
            {
                valid = !HiddenRef(__instance) && max > 0f && dist > 0f,
                requirementsMet = MetRef(__instance),
                maxTargetDist = dist,
                minTargetDist = dist,
                minRange = MinRangeRef(__instance),
                maxRange = max,
                noEscapeRange = max,
                hint = hint != null ? hint.text : null
            });
        }
    }
}

using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C missile range bar, right of the crosshair (design "C · Missile range bar").
    /// Replaces the game's green range ladder and its big "no shoot" X (HUDMissileState), using the
    /// game's own numbers: MAX / NEZ / MIN marks on a square-root scale, a caret at the target's range,
    /// and a slanted chip with the state (OUT OF RANGE, IN RANGE, NO ESCAPE, TOO CLOSE, OUT OF ARC ...).
    /// The crosshair shows an X while the missile can't be fired (see CantFire).
    /// </summary>
    internal class RangeBar
    {
        /// <summary>True when a missile is selected with a target but can't be fired (the crosshair shows an X).</summary>
        public static bool CantFire { get; private set; }

        // Design: the component's top-left sits 358px right of and 140px above screen centre; the
        // state chip is centred over the track.
        private const float TrackX = 69, TrackTop = 40, TrackW = 12, TrackH = 260;

        private enum State { Out, Range, Nez, Close, Other }

        private readonly RectTransform root;
        private readonly SlantCard chip;
        private readonly TextMeshProUGUI chipText;
        private readonly Image zoneRange, zoneNez, zoneClose;
        private readonly Tick[] ticks = new Tick[3];
        private readonly RectTransform caret;
        private readonly TriangleRight caretFill;

        private class Tick
        {
            public RectTransform mark, label;
            public Image markImg;
            public TextMeshProUGUI text;
        }

        public RangeBar(Transform parent)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f), tl = new Vector2(0, 1);
            root = Ui.Place(Ui.Rect("RangeBar", parent), mid, tl, new Vector2(432, 126), new Vector2(150, 320)); // design: left 1392, top 414

            // Track with three zones.
            Image track = Ui.Image(root, "Track", Ui.HudScrim);
            Ui.Place(track.rectTransform, tl, tl, new Vector2(TrackX, -TrackTop), new Vector2(TrackW, TrackH));
            Ui.Border(track.rectTransform, Ui.CEdge, 1f);
            zoneRange = Zone(track.rectTransform, "Range", new Color(0.95f, 0.96f, 0.97f, 0.38f));
            zoneNez = Zone(track.rectTransform, "Nez", Ui.Amber);
            zoneClose = Zone(track.rectTransform, "Close", new Color(1f, 0.48f, 0.27f, 0.6f));

            string[] keys = { "MAX", "NEZ", "MIN" };
            Color[] cols = { Ui.CText, Ui.Amber, Ui.Orange };
            for (int i = 0; i < 3; i++)
            {
                var t = new Tick();
                Image shadow = Ui.Image(root, "TickShadow" + i, new Color(0.04f, 0.05f, 0.06f, 0.45f));
                t.markImg = Ui.Image(shadow.rectTransform, "Tick", cols[i]);
                Ui.Fill(t.markImg.rectTransform, 1, 1, 1, 1);
                t.mark = Ui.Place(shadow.rectTransform, tl, new Vector2(0, 0.5f), Vector2.zero, new Vector2(12, 4));
                t.text = Ui.Label(root, "TickLabel" + i, 11, cols[i], TextAlignmentOptions.MidlineLeft, bold: true, outline: true);
                t.text.overflowMode = TextOverflowModes.Overflow;
                t.label = Ui.Place(t.text.rectTransform, tl, new Vector2(0, 0.5f), Vector2.zero, new Vector2(100, 18));
                t.text.richText = true;
                t.text.name = keys[i];
                ticks[i] = t;
            }

            // Target caret (dark outline triangle behind a coloured one).
            caret = Ui.Place(Ui.Rect("Caret", root), tl, new Vector2(0, 0.5f), Vector2.zero, new Vector2(14, 14));
            var outline = Ui.Rect("Outline", caret).gameObject.AddComponent<TriangleRight>();
            outline.color = new Color(0.04f, 0.05f, 0.06f, 0.9f);
            outline.raycastTarget = false;
            Ui.Fill(outline.rectTransform, -1.5f, -2f, -2.5f, -2f);
            caretFill = Ui.Rect("Fill", caret).gameObject.AddComponent<TriangleRight>();
            caretFill.raycastTarget = false;
            Ui.Fill(caretFill.rectTransform);

            // State chip.
            chip = Ui.Slant(root, "Chip", Color.clear, Color.clear, 0f);
            chip.Slant = 0f; // no tilt
            Ui.Place(chip.rectTransform, tl, new Vector2(0.5f, 1), new Vector2(TrackX + TrackW / 2f, 0), new Vector2(120, 26));
            chipText = Ui.Label(chip.rectTransform, "Text", 14, Ui.CText, TextAlignmentOptions.Midline, bold: true);
            chipText.overflowMode = TextOverflowModes.Overflow;
            chipText.richText = true;
            Ui.Fill(chipText.rectTransform, 0, 2, 0, 0);

            root.gameObject.SetActive(false);
        }

        private static Image Zone(RectTransform track, string name, Color c)
        {
            Image z = Ui.Image(track, name, c);
            RectTransform rt = z.rectTransform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            return z;
        }

        /// <summary>Place a zone from depth y0 to y1 (pixels down from the track top).</summary>
        private static void SetZone(Image z, float y0, float y1)
        {
            bool show = y1 - y0 > 0.5f;
            if (z.enabled != show) z.enabled = show;
            if (!show) return;
            z.rectTransform.offsetMin = new Vector2(1, -y1);
            z.rectTransform.offsetMax = new Vector2(-1, -y0);
        }

        public void Update()
        {
            MissileTap.Data d = MissileTap.Current;
            bool show = Plugin.Cfg.HudRangeBar.Value && d.valid;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) { CantFire = false; return; }

            float max = Mathf.Max(d.maxRange, 1f), min = Mathf.Clamp(d.minRange, 0f, max);
            bool nezValid = d.noEscapeRange < max * 0.9f && d.noEscapeRange > min;
            float nez = nezValid ? d.noEscapeRange : max;
            float scale = max * 1.15f;
            float Y(float m) => TrackH * (1f - Mathf.Sqrt(Mathf.Clamp(m, 0f, scale) / scale));

            // State, same order as the game's own checks.
            State st;
            if (d.maxTargetDist > max) st = State.Out;
            else if (d.minTargetDist < min) st = State.Close;
            else if (!d.requirementsMet) st = State.Other;
            else if (nezValid && d.maxTargetDist < nez) st = State.Nez;
            else st = State.Range;
            CantFire = st != State.Nez && st != State.Range;

            // Zones
            float yMax = Y(max), yNez = Y(nez), yMin = Y(min);
            SetZone(zoneRange, yMax, yNez);
            SetZone(zoneNez, yNez, yMin);
            SetZone(zoneClose, yMin, TrackH);

            // Ticks
            SetTick(0, "MAX", max, yMax, true);
            SetTick(1, "NEZ", nez, yNez, nezValid);
            SetTick(2, "MIN", min, yMin, min > 0f);

            // Caret
            Color accent = st == State.Close ? Ui.Orange : (st == State.Range || st == State.Nez) ? Ui.Amber : Ui.CText;
            caret.anchoredPosition = new Vector2(TrackX - 18, -(TrackTop + Y(d.maxTargetDist)));
            caretFill.color = accent;

            // Chip
            string title, sub;
            Color bg, edge, fg, subCol;
            switch (st)
            {
                case State.Range: title = "IN RANGE"; bg = Color.clear; edge = Color.clear; fg = Ui.Amber; subCol = Ui.CText; break;
                case State.Nez: title = "NO ESCAPE"; bg = Ui.Amber; edge = Ui.AmberLight; fg = Ui.CInk; subCol = new Color(0.08f, 0.07f, 0.04f, 0.8f); break;
                case State.Close: title = "TOO CLOSE"; bg = Ui.Orange; edge = Ui.CKillEdge; fg = Ui.CInk; subCol = new Color(0.08f, 0.07f, 0.04f, 0.8f); break;
                case State.Other: title = string.IsNullOrEmpty(d.hint) ? "NO SHOT" : d.hint.Trim().ToUpperInvariant(); bg = Color.clear; edge = Color.clear; fg = Ui.CDim; subCol = Ui.CDim; break;
                default: title = "OUT OF RANGE"; bg = Color.clear; edge = Color.clear; fg = Ui.CDim; subCol = Ui.CDim; break;
            }
            sub = UnitConverter.DistanceReading(d.maxTargetDist);
            string text = $"{title}  <size=11><color={Ui.Hex(subCol)}>{sub}</color></size>";
            chip.color = bg;
            chip.Edge = edge;
            chipText.color = fg;
            if (chipText.text != text)
            {
                chipText.text = text;
                float w = chipText.GetPreferredValues(text).x + 18f;
                chip.rectTransform.sizeDelta = new Vector2(w, 26);
            }
        }

        private void SetTick(int i, string key, float meters, float y, bool show)
        {
            Tick t = ticks[i];
            if (t.mark.gameObject.activeSelf != show) t.mark.gameObject.SetActive(show);
            if (t.label.gameObject.activeSelf != show) t.label.gameObject.SetActive(show);
            if (!show) return;
            float py = -(TrackTop + y);
            t.mark.anchoredPosition = new Vector2(TrackX + TrackW - 1, py);
            t.label.anchoredPosition = new Vector2(TrackX + 26, py);
            Ui.SetText(t.text, $"{key} <size=10><color={Ui.Hex(Ui.CText)}>{UnitConverter.DistanceReading(meters)}</color></size>");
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
            bool replace = HudRoot.Visible && Plugin.Cfg.HudRangeBar.Value && HudShare.Runs(Plugin.Cfg.KeepWeapons);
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

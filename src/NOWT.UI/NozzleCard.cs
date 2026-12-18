using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Engine direction in style B (board "Flight HUD · B Collimated"): a line in the speed block under α,
    /// "NOZ 38° AUTO" (the angle, 0 = exhaust straight back, 90 = straight down, then the game's vectoring mode).
    /// Tilt-wing aircraft read "TILT". Inverse while hovering or past 45°. Only on VTOL aircraft; hidden 3 s after the
    /// engines are back to 0° in forward flight. Replaces the game's NozzleGauge / WingAngleGauge (hidden by
    /// GameHudHider).
    /// </summary>
    internal class NozzleCard
    {
        private readonly HudB.Tag line;

        private Aircraft forAc;
        private INozzleGauge nozzle;
        private IWingAngleGauge wing;
        private Component system;
        private FieldInfo modeField;
        private float idleSince = -1f;

        public NozzleCard(RectTransform speedBlock)
        {
            line = new HudB.Tag(speedBlock, "Nozzle", 16, TextAlignmentOptions.MidlineLeft);
            HudB.At(line.Rect, -6, FlightDataPanel.Row3Y, 10, 22);
            line.Rect.gameObject.SetActive(false);
        }

        private void Find(Aircraft ac)
        {
            forAc = ac;
            nozzle = null; wing = null; system = null; modeField = null;
            foreach (Component c in ac.GetComponentsInChildren<Component>(true))
            {
                if (c is INozzleGauge n) { nozzle = n; system = c; break; }
                if (wing == null && c is IWingAngleGauge w) { wing = w; system = c; }
            }
            if (system != null)
                modeField = AccessTools.Field(system.GetType(), "swivelDuctMode")
                    ?? AccessTools.Field(system.GetType(), "mode")
                    ?? AccessTools.Field(system.GetType(), "autoTilt");
        }

        private static readonly Dictionary<string, string> ModeNames = new Dictionary<string, string>
        {
            { "Forward", "FWD" }, { "ShortTakeoff", "STO" }, { "Takeoff", "STO" },
            { "ShortLanding", "SLDG" }, { "Hover", "HOVER" }, { "Reverse", "REV" }, { "Manual", "MAN" },
            { "True", "AUTO" }, { "False", "MAN" },
        };

        public void Update(Aircraft ac)
        {
            if (ac != forAc) Find(ac);
            bool has = !HeliHud.Active && system != null && (nozzle != null || wing != null);

            float a = 0f;
            string modeKey = "";
            if (has)
            {
                try
                {
                    a = nozzle != null ? nozzle.GetNozzleAngle() : wing.GetWingAngle();
                    modeKey = modeField != null ? modeField.GetValue(system)?.ToString() ?? "" : "";
                }
                catch { has = false; }
            }

            // Forward flight with the engines straight back: tuck the line away after 3 s.
            bool idle = Mathf.Abs(a) < 1f && modeKey != "Hover" && modeKey != "ShortTakeoff" && modeKey != "Takeoff"
                && modeKey != "ShortLanding" && modeKey != "Reverse";
            float t = Time.time;
            if (idle) { if (idleSince < 0f) idleSince = t; }
            else idleSince = -1f;
            bool show = has && (idleSince < 0f || t - idleSince < 3f);
            if (line.Rect.gameObject.activeSelf != show) line.Rect.gameObject.SetActive(show);
            if (!show) return;

            string m = ModeNames.TryGetValue(modeKey, out string mm) ? mm : modeKey.ToUpperInvariant();
            string name = wing != null && nozzle == null ? "TILT" : "NOZ";
            line.Set($"{name} {Mathf.RoundToInt(a)}°" + (m.Length > 0 ? " " + m : ""), m == "HOVER" || a >= 45f);
        }
    }
}

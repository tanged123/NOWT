using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Flight data, top-left (docs/hud-layout.md, zone L1): one open block (no fill) with small uppercase labels over the
    /// values, in three rows:
    ///   SPEED / ALTITUDE (large), then MACH / G / AOA / FUEL, then THROTTLE as a slim line with an AB tag.
    /// Labels and values turn amber at caution limits and orange at danger limits (high G or AoA, low fuel).
    /// Speed and altitude use the game's unit settings. In a helicopter (heli HUD on) altitude, Mach and G go,
    /// since the centre altimeter shows height: speed alone on the top row, AoA and fuel on the second.
    /// </summary>
    internal class FlightDataPanel
    {
        public const float W = 400, H = 176;
        private const float PadX = 19, PadY = 14;
        private const float LabelH = 16, LabelSize = 13, MajorSize = 42, MajorH = 46, MinorSize = 24, MinorH = 28;
        private const float Row2Y = PadY + LabelH + MajorH + 8;            // top of the second row's labels
        private const float Row3Y = Row2Y + LabelH + MinorH + 12;          // centre line of the throttle row
        private const float TrackX = 120, TrackW = 210, TrackH = 4;

        private static readonly string UnitHex = Ui.Hex(Ui.HudLabel);

        private readonly Cell speed, altitude;
        private readonly Cell[] minor = new Cell[4]; // Mach, G, AoA, fuel
        private readonly RectTransform root, trackFill;
        private readonly TextMeshProUGUI abTag;
        private bool heliLayout;
        private float lastFuelRead = -10f, fuel;

        private class Cell
        {
            public RectTransform Root;
            public TextMeshProUGUI Label, Value;
        }

        public FlightDataPanel(Transform parent)
        {
            Image panel = Ui.Image(parent, "FlightData", Ui.HudOpen);
            root = Ui.Place(panel.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(32, -32), new Vector2(W, H));

            float colW = (W - 2 * PadX) / 2f;
            speed = MakeCell(root, "SPEED", PadX, PadY, colW, MajorSize, MajorH);
            altitude = MakeCell(root, "ALTITUDE", PadX + colW, PadY, colW, MajorSize, MajorH);

            string[] keys = { "MACH", "G", "AOA", "FUEL" };
            float minorW = (W - 2 * PadX) / 4f;
            for (int i = 0; i < 4; i++) minor[i] = MakeCell(root, keys[i], PadX + i * minorW, Row2Y, minorW, MinorSize, MinorH);

            TextMeshProUGUI thr = Ui.Label(root, "ThrottleLabel", LabelSize, Ui.HudLabel);
            thr.text = "THROTTLE";
            thr.characterSpacing = 9f; // 0.09 em tracking, like the labels above
            Ui.Place(thr.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(PadX, -Row3Y), new Vector2(100, LabelH));
            Image track = Ui.Image(root, "ThrottleTrack", Ui.HudRule);
            Ui.Place(track.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(TrackX, -Row3Y), new Vector2(TrackW, TrackH));
            Image fill = Ui.Image(track.rectTransform, "Fill", Ui.HudGauge);
            trackFill = Ui.Place(fill.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(0, TrackH));
            abTag = Ui.Label(root, "AB", LabelSize, Ui.HudCaution, TextAlignmentOptions.MidlineLeft, bold: true);
            abTag.text = "AB";
            abTag.characterSpacing = 9f;
            Ui.Place(abTag.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(TrackX + TrackW + 12, -Row3Y), new Vector2(40, LabelH));
        }

        private static Cell MakeCell(RectTransform root, string key, float x, float y, float w, float valueSize, float valueH)
        {
            var c = new Cell();
            c.Root = Ui.Place(Ui.Rect("Cell" + key, root), new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -y), new Vector2(w, LabelH + valueH));
            c.Label = Ui.Label(c.Root, "Label", LabelSize, Ui.HudLabel);
            c.Label.text = key;
            c.Label.characterSpacing = 9f;
            Ui.Place(c.Label.rectTransform, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(w, LabelH));
            c.Value = Ui.Label(c.Root, "Value", valueSize, Ui.HudPaper, TextAlignmentOptions.MidlineLeft, bold: true);
            c.Value.overflowMode = TextOverflowModes.Overflow;
            c.Value.richText = true;
            Ui.Place(c.Value.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -LabelH), new Vector2(w, valueH));
            return c;
        }

        /// <summary>"508 km/h" as the number with a small light-blue unit after it.</summary>
        private static string WithUnit(string reading, float unitSize)
        {
            (string number, string unit) = HudText.SplitReading(reading);
            return unit.Length == 0 ? number : $"{number}<size={unitSize}><color={UnitHex}> {unit}</color></size>";
        }

        /// <summary>Heli: hide altitude, Mach and G; AoA and fuel move to the front of the second row.</summary>
        private void SetHeliLayout(bool heli)
        {
            if (heli == heliLayout) return;
            heliLayout = heli;
            altitude.Root.gameObject.SetActive(!heli);
            minor[0].Root.gameObject.SetActive(!heli);
            minor[1].Root.gameObject.SetActive(!heli);
            float minorW = (W - 2 * PadX) / 4f;
            for (int i = 2; i < 4; i++)
                minor[i].Root.anchoredPosition = new Vector2(PadX + (heli ? i - 2 : i) * minorW, -Row2Y);
        }

        public void SetVisible(bool on)
        {
            if (root.gameObject.activeSelf != on) root.gameObject.SetActive(on);
        }

        public void Update(Aircraft ac)
        {
            SetHeliLayout(HeliHud.Active);
            Ui.SetText(speed.Value, WithUnit(UnitConverter.SpeedReading(ac.speed), 16));
            Ui.SetText(altitude.Value, WithUnit(UnitConverter.AltitudeReading(ac.radarAlt), 16));

            float sos = LevelInfo.GetSpeedOfSound(ac.GlobalPosition().y);
            Set(minor[0], sos > 1f ? (ac.speed / sos).ToString("F2") : "-", 0);

            float g = 1f;
            if (ac.pilots != null && ac.pilots.Length > 0 && ac.pilots[0] != null)
                g = Vector3.Dot(ac.pilots[0].GetAccel() + Vector3.up, ac.transform.up);
            Set(minor[1], g.ToString("F1"), HudText.GLevel(g));

            float aoa = 0f;
            if (ac.cockpit != null && ac.cockpit.rb != null && ac.speed > 20f)
            {
                Vector3 v = ac.cockpit.transform.InverseTransformDirection(ac.cockpit.rb.velocity);
                aoa = Mathf.Atan2(v.y, v.z) * -Mathf.Rad2Deg;
            }
            Set(minor[2], aoa.ToString("F1") + "°", HudText.AoaLevel(aoa));

            if (Time.time - lastFuelRead > 0.5f) { lastFuelRead = Time.time; fuel = ac.GetFuelLevel(); }
            Set(minor[3], Mathf.RoundToInt(fuel * 100f) + "%", HudText.FuelLevel(fuel));

            ThrottleInfo.GetDisplay(ac, out float frac, out bool abOn);
            float w = (abOn ? 1f : Mathf.Clamp01(frac)) * TrackW;
            if (Mathf.Abs(trackFill.sizeDelta.x - w) > 0.1f) trackFill.sizeDelta = new Vector2(w, TrackH);
            if (abTag.gameObject.activeSelf != abOn) abTag.gameObject.SetActive(abOn);
        }

        /// <param name="level">0 normal, 1 caution (amber), 2 danger (orange)</param>
        private static void Set(Cell c, string text, int level)
        {
            Ui.SetText(c.Value, text);
            Color value = level == 2 ? Ui.Orange : level == 1 ? Ui.HudCaution : Ui.HudPaper;
            Color label = level == 0 ? Ui.HudLabel : value;
            if (c.Value.color != value) c.Value.color = value;
            if (c.Label.color != label) c.Label.color = label;
        }
    }
}

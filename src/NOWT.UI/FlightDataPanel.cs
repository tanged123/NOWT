using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Flight data in style B (board "Flight HUD · B Collimated"), no panels:
    /// • Speed block, left of the sight at (310, 494): unit label, the speed in a box pointing right, then
    ///   M, G and α lines under it (NOZ under α on VTOL aircraft: NozzleCard). A line at a warning limit turns inverse.
    /// • Altitude block, top right beside the missile radar at (1476, 80): unit label, the radar altitude in a box
    ///   pointing left, then FUEL.
    /// Speed and altitude use the game's unit settings.
    /// Helicopter (heli HUD on, board "Heli HUD · B Collimated"): the altitude block goes (the altimeter by the
    /// sight shows height), M and G go, and fuel moves under α in the speed block.
    /// </summary>
    internal class FlightDataPanel
    {
        private static readonly Regex NumUnit = new Regex(@"^\s*([-+]?[\d.,]+)\s*(.*)$");
        internal const float LineH = 25.6f; // 16px text at line-height 1.6
        /// <summary>Top of the speed block's fourth line, under α (NozzleCard's NOZ line).</summary>
        internal const float Row3Y = 71 + 3 * LineH;

        /// <summary>The speed block (left of the sight), for lines other parts add under it.</summary>
        public RectTransform SpeedBlock { get; }

        private readonly TextMeshProUGUI spdUnit, spd, altUnit, alt;
        private readonly RectTransform altBlock;
        private readonly HudB.Tag[] line = new HudB.Tag[4]; // M, G, α, fuel (in the speed block when heli)
        private readonly HudB.Tag altFuel;
        private bool heliLayout, built;
        private float lastFuelRead = -10f, fuel;

        public FlightDataPanel(Transform parent)
        {
            RectTransform sb = SpeedBlock = HudB.ScreenBox(parent, "SpeedBlock", 310, 494, 150, 180);
            spdUnit = HudB.LabelAt(sb, "Unit", 12, 0, 0, 150, alpha: 0.85f);
            spd = HudB.PointerBox(sb, "Speed", 0, 17, 120, 44, true, 28, out _);
            for (int i = 0; i < 4; i++)
            {
                line[i] = new HudB.Tag(sb, "Line" + i, 16, TextAlignmentOptions.MidlineLeft);
                HudB.At(line[i].Rect, -6, 71 + i * LineH, 160, 22);
            }

            altBlock = HudB.ScreenBox(parent, "AltBlock", 1476, 80, 130, 110);
            altUnit = HudB.LabelAt(altBlock, "Unit", 12, 0, 0, 130, TextAlignmentOptions.TopRight, 0.85f);
            alt = HudB.PointerBox(altBlock, "Alt", 0, 17, 130, 44, false, 28, out _);
            altFuel = new HudB.Tag(altBlock, "Fuel", 16, TextAlignmentOptions.MidlineRight);
            HudB.At(altFuel.Rect, -30, 71, 166, 22);
            altFuel.Rect.pivot = new Vector2(1, 1); // grows leftward from the block's right edge
            altFuel.Rect.anchoredPosition = new Vector2(136, -71);
            built = true;
        }

        private static void Split(string reading, out string num, out string unit)
        {
            Match m = NumUnit.Match(reading ?? "");
            if (!m.Success) { num = reading ?? ""; unit = ""; return; }
            num = m.Groups[1].Value;
            unit = m.Groups[2].Value.ToUpperInvariant();
        }

        /// <summary>Heli: no altitude block, no M or G; fuel joins the speed block under α.</summary>
        private void SetHeliLayout(bool heli)
        {
            if (heli == heliLayout && built) return;
            heliLayout = heli;
            altBlock.gameObject.SetActive(!heli);
            line[0].Rect.gameObject.SetActive(!heli);
            line[1].Rect.gameObject.SetActive(!heli);
            line[3].Rect.gameObject.SetActive(heli);
            line[2].Rect.anchoredPosition = new Vector2(-6, -(71 + (heli ? 0 : 2) * LineH));
            line[3].Rect.anchoredPosition = new Vector2(-6, -(71 + (heli ? 1 : 3) * LineH));
        }

        public void Update(Aircraft ac)
        {
            SetHeliLayout(HeliHud.Active);
            Split(UnitConverter.SpeedReading(ac.speed), out string sNum, out string sUnit);
            Ui.SetText(spd, sNum);
            Ui.SetText(spdUnit, sUnit);
            if (!heliLayout)
            {
                Split(UnitConverter.AltitudeReading(ac.radarAlt), out string aNum, out string aUnit);
                Ui.SetText(alt, aNum.Replace(",", ""));
                Ui.SetText(altUnit, "ALT " + aUnit);
            }

            float sos = LevelInfo.GetSpeedOfSound(ac.GlobalPosition().y);
            Set(line[0], "M " + (sos > 1f ? (ac.speed / sos).ToString("F2") : "-"), false);

            float g = 1f;
            if (ac.pilots != null && ac.pilots.Length > 0 && ac.pilots[0] != null)
                g = Vector3.Dot(ac.pilots[0].GetAccel() + Vector3.up, ac.transform.up);
            Set(line[1], "G " + g.ToString("F1"), g > 7f || g < -3f);

            float aoa = 0f;
            if (ac.cockpit != null && ac.cockpit.rb != null && ac.speed > 20f)
            {
                Vector3 v = ac.cockpit.transform.InverseTransformDirection(ac.cockpit.rb.velocity);
                aoa = Mathf.Atan2(v.y, v.z) * -Mathf.Rad2Deg;
            }
            Set(line[2], "α " + aoa.ToString("F1"), aoa > 14f);

            if (Time.time - lastFuelRead > 0.5f) { lastFuelRead = Time.time; fuel = ac.GetFuelLevel(); }
            string f = "FUEL " + Mathf.RoundToInt(fuel * 100f) + "%";
            bool low = fuel < 0.2f;
            if (heliLayout) Set(line[3], f, low);
            else Set(altFuel, f, low);
        }

        /// <summary>Text, then inverse (green block) at a warning limit, sized to the text.</summary>
        private static void Set(HudB.Tag t, string text, bool warn)
        {
            if (t.Text.text != text)
            {
                t.Text.text = text;
                t.Fit();
            }
            t.SetInverse(warn);
        }
    }
}

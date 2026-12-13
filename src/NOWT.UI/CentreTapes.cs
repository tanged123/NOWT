using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Flight data as centre tapes (docs/hud-layout.md, "Centre tapes"; setting Flight Data Layout = CentreTapes),
    /// in place of the top-left flight block. Thin light-blue line work round the crosshair, no fills:
    ///  - left: the speed in an open box, Mach / G / AoA under it, a scrolling speed tape and the fuel bar;
    ///  - right: the height above ground in an open box, climb rate and height above sea under it, a scrolling
    ///    height tape and the throttle bar (amber past the afterburner detent);
    ///  - a heading tape under the camera pair.
    /// Readings use the game's unit settings, and turn amber or orange at the same limits as the flight block.
    /// </summary>
    internal class CentreTapes
    {
        // Reference px from the screen centre (y up).
        private const float BoxW = 150f, BoxH = 46f, BoxIn = 214f, BoxY = 21f;
        private const float TapeX = 200f, TapeH = 240f, TapeY = 20f, TickMajor = 12f, TickMinor = 7f, TapePx = 24f;
        private const float BarX = 176f, BarW = 3f;
        private const float AbFrom = 0.85f; // throttle bar: dry power fills up to here, afterburner the rest
        private const float HdgW = 400f, HdgTop = 300f, HdgPx = 20f, HdgStep = 5f;

        private static readonly string UnitHex = Ui.Hex(Ui.HudLabel);

        private readonly RectTransform root, hdgRoot;
        private readonly TextMeshProUGUI speed, altitude, speedSub, altSub, fuelText, abText, hdgText;
        private readonly Tape speedTape, altTape;
        private readonly RectTransform fuelFill, dryFill, abFill;
        private readonly Image fuelFillImg;
        private readonly RectTransform[] hdgTicks = new RectTransform[24];
        private readonly TextMeshProUGUI[] hdgLabels = new TextMeshProUGUI[12];
        private readonly TapeMath.Tick[] buf = new TapeMath.Tick[32];
        private float lastFuelRead = -10f, fuel;

        private sealed class Tape
        {
            public RectTransform Root;
            public RectTransform[] Ticks;
            public float Side; // -1: ticks point right from a left tape line; +1 the mirror
        }

        /// <param name="parent">The HUD layer (centre).</param>
        /// <param name="topParent">The top dock, so the heading tape drops with the cameras.</param>
        public CentreTapes(Transform parent, Transform topParent)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f);
            root = Ui.Place(Ui.Rect("CentreTapes", parent), mid, mid, Vector2.zero, Vector2.zero);

            speed = Box(root, "Speed", "SPEED", -1f);
            altitude = Box(root, "Altitude", "ALTITUDE", 1f);
            speedSub = Sub(root, "SpeedSub", -1f);
            altSub = Sub(root, "AltSub", 1f);
            speedTape = MakeTape(root, "SpeedTape", -1f);
            altTape = MakeTape(root, "AltTape", 1f);
            Caret(root, -1f);
            Caret(root, 1f);

            fuelFill = Bar(root, "Fuel", -1f, "FUEL", out fuelFillImg, out fuelText);
            dryFill = Bar(root, "Throttle", 1f, "THR", out _, out abText);
            abFill = Ui.Image(dryFill.parent, "Afterburner", Ui.HudCaution).rectTransform;
            Ui.Place(abFill, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, TapeH * AbFrom), new Vector2(BarW, TapeH * (1f - AbFrom)));
            Image detent = Ui.Image(dryFill.parent, "Detent", Ui.HudLine);
            Ui.Place(detent.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(0, TapeH * AbFrom), new Vector2(11, 1));
            abText.text = "AB";
            abText.color = Ui.HudCaution;

            // Heading tape: ticks hang from a baseline, numbers above every 10 degrees, a caret and the heading below.
            Vector2 tc = new Vector2(0.5f, 1);
            hdgRoot = Ui.Place(Ui.Rect("HeadingTape", topParent), tc, tc, new Vector2(0, -HdgTop), new Vector2(HdgW, 60));
            for (int i = 0; i < hdgTicks.Length; i++)
            {
                hdgTicks[i] = Ui.Image(hdgRoot, "Tick", Ui.HudLine).rectTransform;
                Ui.Place(hdgTicks[i], tc, new Vector2(0.5f, 1), Vector2.zero, new Vector2(1, 8));
            }
            for (int i = 0; i < hdgLabels.Length; i++)
            {
                hdgLabels[i] = Ui.Label(hdgRoot, "Deg", 11, Ui.HudLabel, TextAlignmentOptions.Bottom, bold: true);
                hdgLabels[i].overflowMode = TextOverflowModes.Overflow;
                Ui.Place(hdgLabels[i].rectTransform, tc, new Vector2(0.5f, 0), Vector2.zero, new Vector2(40, 14));
            }
            var caret = Ui.Rect("Caret", hdgRoot).gameObject.AddComponent<TriangleRight>();
            caret.color = Ui.HudPaper;
            caret.raycastTarget = false;
            Ui.Place(caret.rectTransform, tc, mid, new Vector2(0, -22), new Vector2(10, 12));
            caret.rectTransform.localEulerAngles = new Vector3(0, 0, 90); // points up at the baseline
            hdgText = Ui.Label(hdgRoot, "Heading", 20, Ui.HudPaper, TextAlignmentOptions.Midline, bold: true);
            hdgText.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(hdgText.rectTransform, tc, tc, new Vector2(0, -30), new Vector2(80, 24));

            Hide();
        }

        public void Hide()
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
            if (hdgRoot.gameObject.activeSelf) hdgRoot.gameObject.SetActive(false);
        }

        // ---------- building ----------

        /// <summary>Open readout box on one side (-1 left, +1 right) with its label above; returns the value text.</summary>
        private static TextMeshProUGUI Box(RectTransform root, string name, string key, float side)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f);
            float cx = side * (BoxIn + BoxW / 2f);
            RectTransform box = Ui.Place(Ui.Rect(name + "Box", root), mid, mid, new Vector2(cx, BoxY), new Vector2(BoxW, BoxH));
            Ui.Border(box, Ui.HudLine, 1.5f);
            var label = Ui.Label(root, name + "Label", 12, Ui.HudLabel, side < 0 ? TextAlignmentOptions.BottomRight : TextAlignmentOptions.BottomLeft, bold: true);
            label.characterSpacing = 14f;
            label.text = key;
            Ui.Place(label.rectTransform, mid, mid, new Vector2(cx, BoxY + BoxH / 2f + 10f), new Vector2(BoxW, 16));
            var value = Ui.Label(box, "Value", 30, Ui.HudPaper, side < 0 ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft, bold: true);
            value.overflowMode = TextOverflowModes.Overflow;
            value.richText = true;
            Ui.Fill(value.rectTransform, 10, 0, 10, 0);
            return value;
        }

        /// <summary>Two small lines of secondary readings under a box.</summary>
        private static TextMeshProUGUI Sub(RectTransform root, string name, float side)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f);
            var t = Ui.Label(root, name, 15, Ui.HudPaper, side < 0 ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft, bold: true);
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = true;
            t.lineSpacing = -8f;
            Ui.Place(t.rectTransform, mid, new Vector2(0.5f, 1), new Vector2(side * (BoxIn + BoxW / 2f), BoxY - BoxH / 2f - 6f), new Vector2(BoxW, 44));
            return t;
        }

        private static Tape MakeTape(RectTransform root, string name, float side)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f);
            var tape = new Tape { Side = side, Ticks = new RectTransform[16] };
            tape.Root = Ui.Place(Ui.Rect(name, root), mid, mid, new Vector2(side * TapeX, TapeY), new Vector2(0, TapeH));
            Image line = Ui.Image(tape.Root, "Line", Ui.HudLine);
            Ui.Place(line.rectTransform, mid, mid, Vector2.zero, new Vector2(1, TapeH));
            // Ticks point toward the screen centre: right from the left tape, left from the right one.
            Vector2 pivot = new Vector2(side < 0 ? 0f : 1f, 0.5f);
            for (int i = 0; i < tape.Ticks.Length; i++)
            {
                tape.Ticks[i] = Ui.Image(tape.Root, "Tick", Ui.HudLine).rectTransform;
                Ui.Place(tape.Ticks[i], mid, pivot, Vector2.zero, new Vector2(TickMinor, 1));
            }
            return tape;
        }

        /// <summary>Solid caret on the tape line at the current value, pointing at the box.</summary>
        private static void Caret(RectTransform root, float side)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f);
            var tri = Ui.Rect("Caret", root).gameObject.AddComponent<TriangleRight>();
            tri.color = Ui.HudPaper;
            tri.raycastTarget = false;
            Ui.Place(tri.rectTransform, mid, mid, new Vector2(side * (TapeX + 7f), TapeY), new Vector2(12, 12));
            if (side < 0) tri.rectTransform.localEulerAngles = new Vector3(0, 0, 180); // left side points left
        }

        /// <summary>Slim vertical bar inside a tape: a faint track, a fill from the bottom, a label above and a reading below.</summary>
        private static RectTransform Bar(RectTransform root, string name, float side, string key, out Image fillImg, out TextMeshProUGUI reading)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f), bc = new Vector2(0.5f, 0);
            Image track = Ui.Image(root, name + "Track", new Color(Ui.HudLabel.r, Ui.HudLabel.g, Ui.HudLabel.b, 0.28f));
            Ui.Place(track.rectTransform, mid, mid, new Vector2(side * BarX, TapeY), new Vector2(BarW, TapeH));
            fillImg = Ui.Image(track.rectTransform, "Fill", Ui.HudPaper);
            RectTransform fill = Ui.Place(fillImg.rectTransform, bc, bc, Vector2.zero, new Vector2(BarW, 0));
            var label = Ui.Label(root, name + "Label", 11, Ui.HudLabel, TextAlignmentOptions.Bottom, bold: true);
            label.characterSpacing = 14f;
            label.text = key;
            label.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(label.rectTransform, mid, bc, new Vector2(side * BarX, TapeY + TapeH / 2f + 6f), new Vector2(50, 14));
            reading = Ui.Label(root, name + "Reading", 13, Ui.HudPaper, TextAlignmentOptions.Top, bold: true);
            reading.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(reading.rectTransform, mid, new Vector2(0.5f, 1), new Vector2(side * BarX, TapeY - TapeH / 2f - 4f), new Vector2(50, 16));
            return fill;
        }

        // ---------- per frame ----------

        public void Update(Aircraft ac)
        {
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            if (!hdgRoot.gameObject.activeSelf) hdgRoot.gameObject.SetActive(true);

            // Speed and height, with their tapes on the same numbers the boxes show.
            string spd = UnitConverter.SpeedReading(ac.speed);
            Ui.SetText(speed, WithUnit(spd, 14));
            ScrollTape(speedTape, spd, altitude: false);
            string alt = UnitConverter.AltitudeReading(ac.radarAlt);
            Ui.SetText(altitude, WithUnit(alt, 14));
            ScrollTape(altTape, alt, altitude: true);

            float sos = LevelInfo.GetSpeedOfSound(ac.GlobalPosition().y);
            string mach = sos > 1f ? (ac.speed / sos).ToString("F2") : "-";
            float g = 1f;
            if (ac.pilots != null && ac.pilots.Length > 0 && ac.pilots[0] != null)
                g = Vector3.Dot(ac.pilots[0].GetAccel() + Vector3.up, ac.transform.up);
            float aoa = 0f;
            if (ac.cockpit != null && ac.cockpit.rb != null && ac.speed > 20f)
            {
                Vector3 v = ac.cockpit.transform.InverseTransformDirection(ac.cockpit.rb.velocity);
                aoa = Mathf.Atan2(v.y, v.z) * -Mathf.Rad2Deg;
            }
            Ui.SetText(speedSub, $"{Key("M")}{mach}   {Key("G")}{Lvl(g.ToString("F1"), HudText.GLevel(g))}\n{Key("AoA")}{Lvl(aoa.ToString("F1") + "°", HudText.AoaLevel(aoa))}");

            float vs = ac.cockpit != null && ac.cockpit.rb != null ? ac.cockpit.rb.velocity.y : 0f;
            string vsText = UnitConverter.ClimbRateReading(vs);
            string asl = UnitConverter.AltitudeReading(ac.GlobalPosition().y);
            Ui.SetText(altSub, $"{Key("VS")}{(vs >= 0.05f ? "+" : "")}{WithUnit(vsText, 12)}\n{Key("ASL")}{WithUnit(asl, 12)}");

            // Fuel bar.
            if (Time.time - lastFuelRead > 0.5f) { lastFuelRead = Time.time; fuel = ac.GetFuelLevel(); }
            int fuelLvl = HudText.FuelLevel(fuel);
            SetHeight(fuelFill, Mathf.Clamp01(fuel) * TapeH);
            Color fc = Level(fuelLvl);
            if (fuelFillImg.color != fc) fuelFillImg.color = fc;
            Ui.SetText(fuelText, Mathf.RoundToInt(fuel * 100f) + "%");
            if (fuelText.color != fc) fuelText.color = fc;

            // Throttle bar: dry power up to the detent, then the amber afterburner segment.
            ThrottleInfo.GetDisplay(ac, out float frac, out bool abOn);
            SetHeight(dryFill, (abOn ? 1f : Mathf.Clamp01(frac)) * TapeH * AbFrom);
            if (abFill.gameObject.activeSelf != abOn) abFill.gameObject.SetActive(abOn);
            if (abText.gameObject.activeSelf != abOn) abText.gameObject.SetActive(abOn);

            // Heading tape.
            Vector3 f = ac.transform.forward;
            float hdg = TapeMath.Heading(f.x, f.z);
            Ui.SetText(hdgText, (Mathf.RoundToInt(hdg) % 360).ToString("000") + "°");
            int n = TapeMath.Ticks(hdg, HdgStep, 2, HdgPx, HdgW / 2f, buf);
            int labels = 0;
            for (int i = 0; i < hdgTicks.Length; i++)
            {
                bool on = i < n;
                RectTransform t = hdgTicks[i];
                if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
                if (!on) continue;
                t.anchoredPosition = new Vector2(buf[i].Offset, 0);
                t.sizeDelta = new Vector2(1, buf[i].Major ? 12f : 6f);
                if (buf[i].Major && labels < hdgLabels.Length)
                {
                    TextMeshProUGUI l = hdgLabels[labels++];
                    if (!l.gameObject.activeSelf) l.gameObject.SetActive(true);
                    l.rectTransform.anchoredPosition = new Vector2(buf[i].Offset, 2);
                    Ui.SetText(l, Mathf.RoundToInt(TapeMath.Wrap360(buf[i].Value)).ToString("000"));
                }
            }
            for (int i = labels; i < hdgLabels.Length; i++)
                if (hdgLabels[i].gameObject.activeSelf) hdgLabels[i].gameObject.SetActive(false);
        }

        private void ScrollTape(Tape tape, string reading, bool altitude)
        {
            (string number, string unit) = HudText.SplitReading(reading);
            int n = TapeMath.TryNumber(number, out float v)
                ? TapeMath.Ticks(v, TapeMath.StepFor(unit, altitude), 5, TapePx, TapeH / 2f, buf, floor: 0f)
                : 0;
            for (int i = 0; i < tape.Ticks.Length; i++)
            {
                bool on = i < n;
                RectTransform t = tape.Ticks[i];
                if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
                if (!on) continue;
                t.anchoredPosition = new Vector2(0, buf[i].Offset);
                t.sizeDelta = new Vector2(buf[i].Major ? TickMajor : TickMinor, 1);
            }
        }

        private static void SetHeight(RectTransform r, float h)
        {
            if (Mathf.Abs(r.sizeDelta.y - h) > 0.1f) r.sizeDelta = new Vector2(r.sizeDelta.x, h);
        }

        private static Color Level(int level) => level == 2 ? Ui.Orange : level == 1 ? Ui.HudCaution : Ui.HudPaper;

        private static string Lvl(string text, int level) => level == 0 ? text : $"<color={Ui.Hex(Level(level))}>{text}</color>";

        private static string Key(string k) => $"<size=12><color={UnitHex}>{k}</color></size> ";

        /// <summary>"508 km/h" as the number with a small light-blue unit after it.</summary>
        private static string WithUnit(string reading, float unitSize)
        {
            (string number, string unit) = HudText.SplitReading(reading);
            return unit.Length == 0 ? number : $"{number}<size={unitSize}><color={UnitHex}> {unit}</color></size>";
        }
    }
}

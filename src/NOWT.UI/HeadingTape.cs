using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Heading tape in style B, new with that style (board "Flight HUD · B Collimated"): bottom centre, 400 px wide
    /// at y 1026. Ticks every 5° (long every 10°, labelled in tens: 27 = 270°) scroll under a boxed heading readout
    /// centred above them at (930, 1014). Faded at both ends.
    /// </summary>
    internal class HeadingTape
    {
        private const float X = 760, Y = 1026, W = 400, H = 48, PxPerDeg = 8f;
        private const float BoxX = 930, BoxY = 1014, BoxW = 60, BoxH = 24;
        private const int Ticks = 12; // enough to cover ±(W/2)/PxPerDeg = ±25° at 5° steps, plus one each side

        private readonly RectTransform strip;
        private readonly RectTransform[] tick = new RectTransform[Ticks];
        private readonly TextMeshProUGUI[] label = new TextMeshProUGUI[Ticks];
        private readonly TextMeshProUGUI value;
        private int lastHdg = -1;
        private float lastShift = float.NaN;

        public HeadingTape(Transform parent)
        {
            RectTransform clip = HudB.ScreenBox(parent, "HeadingTape", X, Y, W, H, bottom: true);
            clip.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(60, 0); // fade the ends
            HudPieces.Add(clip);
            strip = HudB.Box(clip, "Strip", 0, 0, W, H);
            for (int i = 0; i < Ticks; i++)
            {
                tick[i] = HudB.Fill(strip, "Tick" + i, 0, 22, 1.5f, 14).rectTransform;
                label[i] = HudB.Label(strip, "Label" + i, 14, TextAlignmentOptions.Top);
                HudB.At(label[i].rectTransform, 0, 36, 40, 18);
            }

            RectTransform box = HudB.ScreenBox(parent, "HeadingBox", BoxX, BoxY, BoxW, BoxH, bottom: true);
            HudPieces.Add(box);
            Ui.Fill(Ui.Image(box, "Tint", new Color(6 / 255f, 20 / 255f, 12 / 255f, 0.55f)).rectTransform);
            Ui.Border(box, HudB.Ink, 1.5f);
            value = HudB.Label(box, "Value", 16, TextAlignmentOptions.Center);
            Ui.Fill(value.rectTransform);
        }

        public void Update(Aircraft ac)
        {
            Vector3 f = ac.transform.forward;
            float hdg = Mathf.Repeat(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 360f);
            int shown = Mathf.RoundToInt(hdg) % 360;
            if (shown != lastHdg) { lastHdg = shown; value.text = shown.ToString("000"); }

            // First tick: the 5° step at or below the left edge's heading.
            float left = hdg - W / 2f / PxPerDeg;
            float first = Mathf.Floor(left / 5f) * 5f;
            float shift = (first - left) * PxPerDeg; // x of the first tick (<= 0)
            if (Mathf.Abs(shift - lastShift) < 0.05f) return;
            lastShift = shift;
            for (int i = 0; i < Ticks; i++)
            {
                float deg = first + i * 5f;
                int d = Mathf.RoundToInt(Mathf.Repeat(deg, 360f));
                bool major = d % 10 == 0;
                float x = shift + i * 5f * PxPerDeg;
                tick[i].anchoredPosition = new Vector2(x, -22);
                tick[i].sizeDelta = new Vector2(1.5f, major ? 14 : 8);
                label[i].gameObject.SetActive(major);
                if (major)
                {
                    label[i].rectTransform.anchoredPosition = new Vector2(x - 20, -36);
                    Ui.SetText(label[i], (d / 10).ToString("00"));
                }
            }
        }
    }
}

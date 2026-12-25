using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Throttle in style B (board "Flight HUD · B Collimated"): a thin green line at x 268 from y 415 down 220 px,
    /// beside the speed block. The top 32 px is the afterburner zone, marked by two short ticks and AB; a caret on
    /// the left points at the setting, and THR with the percentage sits under the line. In afterburner the caret
    /// sits in the AB zone and AB turns inverse.
    /// </summary>
    internal class ThrottleBar
    {
        private const float X = 268, X0 = 238, Top = 415, H = 220, AbH = 32;

        private readonly RectTransform caret;
        private readonly TextMeshProUGUI pct;
        private readonly HudB.Tag ab;
        private float lastFrac = -1f;
        private bool lastAb;

        public ThrottleBar(Transform parent)
        {
            // Local frame: origin at (X0, Top) on the board.
            RectTransform root = HudB.ScreenBox(parent, "Throttle", X0, Top, 80, H + 30);
            float x = X - X0;
            HudB.Fill(root, "Line", x, 0, 1.5f, H);
            HudB.Fill(root, "AbTop", x, 0, 8, 1.5f);
            HudB.Fill(root, "AbBottom", x, AbH, 8, 1.5f);
            ab = new HudB.Tag(root, "AB", 12, TextAlignmentOptions.MidlineLeft);
            HudB.At(ab.Rect, x + 8 - 6, 4, 36, 18);
            caret = HudB.CaretAt(root, "Caret", x - 10, 0, 10, 14).rectTransform;
            pct = HudB.LabelAt(root, "Pct", 12, x - 20, H + 8, 80, alpha: 0.85f);
        }

        public void Update(Aircraft ac)
        {
            ThrottleInfo.GetDisplay(ac, out float frac, out bool abOn);
            frac = Mathf.Clamp01(frac);
            ab.Set("AB", abOn); // every frame: it fits its box to the letters once they show
            if (Mathf.Abs(frac - lastFrac) < 0.002f && abOn == lastAb) return;
            lastFrac = frac;
            lastAb = abOn;

            float y = abOn ? AbH / 2f : H - frac * (H - AbH);
            caret.anchoredPosition = new Vector2(X - X0 - 10, -(y - 7));
            Ui.SetText(pct, "THR " + Mathf.RoundToInt(frac * 100f));
        }
    }
}

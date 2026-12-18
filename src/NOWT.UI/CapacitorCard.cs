using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Capacitor in style B (board "Flight HUD · B Collimated"): one line over the weapons at (860, 947), 200 wide:
    /// CAP, a thin outlined bar filled to the charge, and the charge in kJ. CAP turns inverse when the capacitor can
    /// barely supply power. Only shown when the aircraft has an energy weapon (PowerSupply users &gt; 0); replaces the
    /// game's top-right ChargeIndicator bar (hidden by GameHudHider). Lives in the bottom dock.
    /// </summary>
    internal class CapacitorCard
    {
        private const float X = 860, Y = 947, W = 200, H = 18;
        private const float BarX = 46, BarW = 104, BarH = 8;

        private readonly RectTransform root;
        private readonly HudB.Tag cap;
        private readonly TextMeshProUGUI kj;
        private readonly Image fill;

        public CapacitorCard(Transform parent)
        {
            root = HudB.ScreenBox(parent, "Capacitor", X, Y, W, H, bottom: true);
            cap = new HudB.Tag(root, "Cap", 13, TextAlignmentOptions.Midline);
            HudB.At(cap.Rect, -6, 0, 10, H);
            cap.Set("CAP", false, false, 6);

            HudB.LinesAt(root, "Bar", 0, 0, W, H, 1f).Add(true,
                new Vector2(BarX, (H - BarH) / 2f), new Vector2(BarX + BarW, (H - BarH) / 2f),
                new Vector2(BarX + BarW, (H + BarH) / 2f), new Vector2(BarX, (H + BarH) / 2f));
            fill = HudB.Fill(root, "Fill", BarX + 2, (H - BarH) / 2f + 2, BarW - 4, BarH - 4);

            kj = HudB.LabelAt(root, "kJ", 13, BarX + BarW + 10, 0, W - BarX - BarW - 10, TextAlignmentOptions.MidlineLeft);
            kj.rectTransform.sizeDelta = new Vector2(kj.rectTransform.sizeDelta.x, H);
            root.gameObject.SetActive(false);
        }

        public void Update(Aircraft ac)
        {
            PowerSupply ps = ac.GetPowerSupply();
            bool show = ps != null && ps.Users > 0;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;

            float frac = Mathf.Clamp01(ps.GetCharge());
            fill.rectTransform.sizeDelta = new Vector2((BarW - 4) * frac, BarH - 4);
            fill.enabled = frac > 0.005f;
            cap.Set("CAP", ps.GetPowerAvailable() < 0.4f, false, 6);
            Ui.SetText(kj, ps.GetChargeKJ().ToString("0"));
        }
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C capacitor (design artboard CCapacitor): a 320x62 slanted card beside the countermeasure
    /// tiles, above the weapon cards. "CAPACITOR" + state on top, big kJ number and 16 charge segments
    /// below. Segments and number turn orange when the capacitor can barely supply power, the top edge
    /// amber when full or discharging. Only shown when the aircraft has an energy weapon (PowerSupply
    /// users &gt; 0); replaces the game's top-right ChargeIndicator bar.
    /// </summary>
    internal class CapacitorCard
    {
        private const int Segs = 16;
        private const float W = 320, H = 62, Scale = 0.75f;

        private readonly SlantCard card;
        private readonly TextMeshProUGUI state, kj;
        private readonly Image[] segs = new Image[Segs];
        private float lastCharge = -1f, firingUntil;

        public CapacitorCard(Transform parent)
        {
            card = Ui.Slant(parent, "Capacitor", Ui.CCardStrong, Ui.CEdge, 0f);
            card.Slant = 0f; // straight card (design: no tilt)
            // Fixed spot from the design board, pinned by its top-left corner and drawn at 75%.
            Ui.PlaceDesign(card.rectTransform, new Vector2(1, 1), new Vector2(0, 1), 1616.5f, 285f, W, H); // design: top right, just above the damage diagram; follows the right edge
            card.rectTransform.localScale = new Vector3(Scale, Scale, 1f);
            RectTransform rt = card.rectTransform;

            var title = Ui.Label(rt, "Title", 11, Ui.CDim, TextAlignmentOptions.TopLeft, bold: true);
            title.characterSpacing = 14;
            title.text = "CAPACITOR";
            Ui.Fill(title.rectTransform, 18, 9, 16, 0);
            state = Ui.Label(rt, "State", 11, Ui.CDim, TextAlignmentOptions.TopRight, bold: true);
            state.characterSpacing = 10;
            Ui.Fill(state.rectTransform, 18, 9, 16, 0);

            kj = Ui.Label(rt, "kJ", 34, Ui.CText, TextAlignmentOptions.BottomLeft, bold: true);
            kj.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(kj.rectTransform, Vector2.zero, Vector2.zero, new Vector2(18, 4), new Vector2(92, 36));

            // 16 segments, 3px gaps, 16px tall, from x=124 to the right padding.
            float x0 = 18 + 92 + 14, w = W - 16 - x0;
            float sw = (w - (Segs - 1) * 3f) / Segs;
            for (int i = 0; i < Segs; i++)
            {
                segs[i] = Ui.Image(rt, "Seg" + i, Color.clear);
                Ui.Place(segs[i].rectTransform, Vector2.zero, Vector2.zero, new Vector2(x0 + i * (sw + 3f), 12), new Vector2(sw, 16));
            }
            card.gameObject.SetActive(false);
        }

        /// <summary>tilesRight/tilesY: where the countermeasure row ends (canvas px from bottom-left).</summary>
        public void Update(Aircraft ac, float tilesRight, float tilesTop)
        {
            PowerSupply ps = ac.GetPowerSupply();
            bool show = ps != null && ps.Users > 0;
            if (card.gameObject.activeSelf != show) card.gameObject.SetActive(show);
            if (!show) { lastCharge = -1f; return; }


            float frac = Mathf.Clamp01(ps.GetCharge());
            if (lastCharge >= 0f && frac < lastCharge - 0.0005f) firingUntil = Time.time + 0.3f;
            lastCharge = frac;
            bool firing = Time.time < firingUntil;
            bool full = frac >= 0.999f;
            bool low = ps.GetPowerAvailable() < 0.4f;

            string st; Color stc;
            if (firing) { st = "DISCHARGING"; stc = Ui.Amber; }
            else if (full) { st = "READY"; stc = Ui.Amber; }
            else if (low) { st = "LOW CHARGE"; stc = Ui.Orange; }
            else { st = "CHARGING"; stc = Ui.CDim; }
            Ui.SetText(state, st);
            state.color = stc;

            Ui.SetText(kj, $"{ps.GetChargeKJ():0}<size=12><color=#B8C3CC>  kJ</color></size>");
            kj.color = low ? Ui.Orange : Ui.CText;
            card.Edge = low ? Ui.Orange : (full || firing) ? Ui.Amber : Ui.CEdge;

            int lit = Mathf.RoundToInt(frac * Segs);
            Color on = low ? Ui.Orange : full ? Ui.Amber : Ui.CText;
            Color off = new Color(1f, 1f, 1f, 0.12f);
            for (int i = 0; i < Segs; i++) segs[i].color = i < lit ? on : off;
        }
    }
}

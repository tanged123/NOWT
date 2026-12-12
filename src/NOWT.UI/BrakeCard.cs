using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Brake indicator (docs/hud-layout.md, zone BL Systems): a 62x62 panel at the end of the systems row with an
    /// amber brake symbol (circle between two arcs): "!" while the brake is held, "P" when stopped with the
    /// throttle under 10% (the game's parking brake, which LandingGear applies automatically). Only with the gear
    /// down, same as the game's brake icon on GearIndicator, which GameHudHider hides.
    /// </summary>
    internal class BrakeCard
    {
        public const float W = BottomLeftLayout.SystemsH, H = BottomLeftLayout.SystemsH;
        private readonly Image card;
        private readonly TextMeshProUGUI glyph;

        public BrakeCard(Transform parent)
        {
            card = Ui.Image(parent, "Brake", Ui.HudPanel);
            Ui.Place(card.rectTransform, Vector2.zero, Vector2.zero, new Vector2(BottomLeftLayout.Margin, BottomLeftLayout.Margin), new Vector2(W, H));
            RectTransform rt = card.rectTransform;

            // Symbol centred in the panel.
            Vector2 c = new Vector2(W / 2f, -H / 2f);
            Image ring = Ui.Image(rt, "Ring", Ui.HudCaution);
            ring.sprite = Ui.Ring;
            AddShadow(ring);
            Ui.Place(ring.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), c, new Vector2(24, 24));
            for (int side = 0; side < 2; side++)
            {
                // Quarter-ish arcs either side: a radial-filled ring, turned so the arc is centred on 9 / 3 o'clock.
                Image arc = Ui.Image(rt, side == 0 ? "ArcL" : "ArcR", Ui.HudCaution);
                arc.sprite = Ui.Ring;
                AddShadow(arc);
                arc.type = Image.Type.Filled;
                arc.fillMethod = Image.FillMethod.Radial360;
                arc.fillOrigin = side == 0 ? (int)Image.Origin360.Left : (int)Image.Origin360.Right;
                arc.fillClockwise = true;
                arc.fillAmount = 100f / 360f;
                Ui.Place(arc.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), c, new Vector2(36, 36));
                arc.rectTransform.localEulerAngles = new Vector3(0, 0, 50f);
            }
            glyph = Ui.Label(rt, "Glyph", 16, Ui.HudCaution, TextAlignmentOptions.Center, bold: true);
            Ui.Place(glyph.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), c, new Vector2(20, 20));
            Ui.DropShadow(glyph);

            card.gameObject.SetActive(false);
        }

        private static void AddShadow(Image img)
        {
            var sh = img.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
            sh.effectDistance = new Vector2(0f, -1.5f);
        }

        /// <summary>Right edge (reference px from the left) while shown, else -1.</summary>
        public float Right { get; private set; } = -1f;

        /// <summary>Places the card with its bottom-left corner at (x, bottom), reference px from the screen's
        /// bottom-left; HudRoot puts it at the end of the systems row.</summary>
        public void Update(Aircraft ac, float x, float bottom)
        {
            Right = -1f;
            ControlInputs inputs = ac.GetInputs();
            bool gearDown = ac.gearState == LandingGear.GearState.LockedExtended;
            bool park = gearDown && inputs != null && ac.speed < 1f && inputs.throttle < 0.1f;
            bool brake = gearDown && inputs != null && inputs.brake > 0.02f;
            bool show = park || brake;
            if (card.gameObject.activeSelf != show) card.gameObject.SetActive(show);
            if (!show) return;
            RectTransform crt = card.rectTransform;
            if (crt.anchoredPosition != new Vector2(x, bottom)) crt.anchoredPosition = new Vector2(x, bottom);
            Right = x + W;
            Ui.SetText(glyph, park && !brake ? "P" : "!");
        }
    }
}

using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Landing gear (docs/hud-layout.md, zone BL Systems): a 128x62 panel in the systems row. Three wheel lights
    /// (nose, left, right) and a state word: DOWN (white), MOVING (amber), UP (dim; hidden 3 s after the gear
    /// locks up), and an orange GEAR UP! when low, slow and sinking with the gear up (the game's own lower-gear
    /// rule). Gear down above the game's gear speed limit turns the word orange. Replaces the game's
    /// GearIndicator icon (its voice warnings still play). Brakes: BrakeCard.
    /// </summary>
    internal class GearCard
    {
        public const float W = 128, H = BottomLeftLayout.SystemsH;
        private readonly Image card;
        private readonly Image[] fill = new Image[3];
        private readonly Image[][] edges = new Image[3][];
        private readonly TextMeshProUGUI word;
        private float upSince = -1f, warnUntil;
        private float speedLimit = -1f; // m/s, from the game's GearIndicator

        private static readonly AccessTools.FieldRef<GearIndicator, float> SpeedLimitRef =
            AccessTools.FieldRefAccess<GearIndicator, float>("speedLimit");

        public GearCard(Transform parent)
        {
            card = Ui.Image(parent, "Gear", Ui.HudPanel);
            Ui.Place(card.rectTransform, Vector2.zero, Vector2.zero, new Vector2(BottomLeftLayout.Margin, BottomLeftLayout.Margin), new Vector2(W, H));
            RectTransform rt = card.rectTransform;

            // 34x31 wheel diagram (the design's 54x50 drawing scaled down), 12px in, centred vertically.
            RectTransform diag = Ui.Place(Ui.Rect("Wheels", rt), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12, -1), new Vector2(34, 31));
            Color strut = new Color(1f, 1f, 1f, 0.28f);
            Ui.Place(Ui.Image(diag, "Strut", strut).rectTransform, new Vector2(0, 1), new Vector2(0.5f, 1), new Vector2(17, -2.5f), new Vector2(1.5f, 16));
            Ui.Place(Ui.Image(diag, "Axle", strut).rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(5, -16), new Vector2(24, 1.5f));
            Vector2[] at = { new Vector2(13, -5), new Vector2(2.5f, -20), new Vector2(23.5f, -20) };
            for (int i = 0; i < 3; i++)
            {
                RectTransform box = Ui.Place(Ui.Rect("Wheel" + i, diag), new Vector2(0, 1), new Vector2(0, 1), at[i], new Vector2(8, 8));
                fill[i] = Ui.Image(box, "Fill", Ui.HudPaper);
                Ui.Fill(fill[i].rectTransform, 1f, 1f, 1f, 1f);
                Ui.Border(box, Ui.HudPaper, 1f);
                edges[i] = new Image[4];
                for (int b = 0; b < 4; b++) edges[i][b] = box.GetChild(b + 1).GetComponent<Image>();
            }

            var label = Ui.Label(rt, "Label", 11, Ui.HudLabel, TextAlignmentOptions.TopLeft, bold: true);
            label.characterSpacing = 9;
            label.text = "GEAR";
            Ui.Place(label.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(56, -15), new Vector2(64, 12));
            word = Ui.Label(rt, "State", 20, Ui.HudPaper, TextAlignmentOptions.TopLeft, bold: true);
            word.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(word.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(56, -26), new Vector2(70, 24));
            card.gameObject.SetActive(false);
        }

        /// <summary>Right edge (reference px from the left) while shown, else -1.</summary>
        public float Right { get; private set; } = -1f;

        /// <summary>Places the card with its bottom-left corner at (x, bottom), reference px from the screen's
        /// bottom-left; HudRoot lines it up in the systems row.</summary>
        public void Update(Aircraft ac, float x, float bottom)
        {
            Right = -1f;
            RectTransform crt = card.rectTransform;
            if (crt.anchoredPosition != new Vector2(x, bottom)) crt.anchoredPosition = new Vector2(x, bottom);

            LandingGear.GearState gs = ac.gearState;
            ControlInputs inputs = ac.GetInputs();
            float t = Time.time;

            // The game's lower-gear rule, without its 60 s cooldown (held 4 s).
            AircraftParameters p = ac.definition != null ? ac.definition.aircraftParameters : null;
            if (gs == LandingGear.GearState.LockedRetracted && p != null && inputs != null
                && inputs.throttle < 0.5f && ac.radarAlt < 30f && ac.rb != null && ac.rb.velocity.y < -0.5f
                && ac.speed < p.takeoffSpeed * 1.5f)
                warnUntil = t + 4f;
            bool warn = t < warnUntil && gs == LandingGear.GearState.LockedRetracted;

            if (gs == LandingGear.GearState.LockedRetracted) { if (upSince < 0f) upSince = t; }
            else upSince = -1f;
            bool show = gs != LandingGear.GearState.Uninitialized && (warn || upSince < 0f || t - upSince < 3f);
            if (card.gameObject.activeSelf != show) card.gameObject.SetActive(show);
            if (!show) return;
            Right = x + W;

            if (speedLimit < 0f)
            {
                var gi = Object.FindObjectOfType<GearIndicator>();
                if (gi != null) { try { speedLimit = SpeedLimitRef(gi); } catch { speedLimit = 0f; } }
            }

            Color lightFill, lightEdge, wc;
            string w;
            Color off = new Color(1f, 1f, 1f, 0.08f);
            switch (gs)
            {
                case LandingGear.GearState.LockedExtended:
                    bool fast = speedLimit > 1f && ac.speed > speedLimit;
                    lightFill = lightEdge = Ui.HudPaper;
                    w = "DOWN"; wc = fast ? Ui.Orange : Ui.HudPaper;
                    break;
                case LandingGear.GearState.Extending:
                case LandingGear.GearState.Retracting:
                    lightFill = new Color(Ui.HudCaution.r, Ui.HudCaution.g, Ui.HudCaution.b, 0.35f); lightEdge = Ui.HudCaution;
                    w = "MOVING"; wc = Ui.HudCaution;
                    break;
                default:
                    lightFill = off;
                    lightEdge = warn ? Ui.Orange : new Color(1f, 1f, 1f, 0.35f);
                    w = warn ? "GEAR UP!" : "UP"; wc = warn ? Ui.Orange : Ui.HudLabel;
                    break;
            }
            for (int i = 0; i < 3; i++)
            {
                fill[i].color = lightFill;
                foreach (Image e in edges[i]) e.color = lightEdge;
            }
            Ui.SetText(word, w);
            word.color = wc;
        }
    }
}

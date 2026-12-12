using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C landing gear (design artboard CGear): a compact 128x62 card beside the bottom of the
    /// throttle bar. Three wheel lights (nose, left, right) and a state word:
    /// DOWN (white), MOVING (amber), UP (dim; hidden 3 s after the gear locks up), and an orange
    /// GEAR UP! when low, slow and sinking with the gear up (the game's own lower-gear rule).
    /// Gear down above the game's gear speed limit turns the edge and word orange.
    /// Replaces the game's GearIndicator icon (its voice warnings still play). Brakes: BrakeCard.
    /// </summary>
    internal class GearCard
    {
        private const float W = 128, H = 62; // nozzle card's size (was 164x72)
        private readonly SlantCard card;
        private readonly Image[] fill = new Image[3];
        private readonly Image[][] edges = new Image[3][];
        private readonly TextMeshProUGUI word;
        private float upSince = -1f, warnUntil;
        private float speedLimit = -1f; // m/s, from the game's GearIndicator

        private static readonly AccessTools.FieldRef<GearIndicator, float> SpeedLimitRef =
            AccessTools.FieldRefAccess<GearIndicator, float>("speedLimit");

        public GearCard(Transform parent)
        {
            card = Ui.Slant(parent, "Gear", Ui.CCard, Ui.CEdge, 0f);
            card.Slant = 0f; // square card (user asked for no tilt on gear / nozzle / brake)
            Ui.PlaceDesign(card.rectTransform, new Vector2(0, 0), new Vector2(0, 1), 381, 894, W, H); // just above the weapons panel: pinned bottom-left like it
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
                fill[i] = Ui.Image(box, "Fill", Ui.CText);
                Ui.Fill(fill[i].rectTransform, 1f, 1f, 1f, 1f);
                Ui.Border(box, Ui.CText, 1f);
                edges[i] = new Image[4];
                for (int b = 0; b < 4; b++) edges[i][b] = box.GetChild(b + 1).GetComponent<Image>();
            }

            var label = Ui.Label(rt, "Label", 9, Ui.CDim, TextAlignmentOptions.TopLeft, bold: true);
            label.characterSpacing = 12;
            label.text = "GEAR";
            Ui.Place(label.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(56, -15), new Vector2(64, 12));
            word = Ui.Label(rt, "State", 20, Ui.CText, TextAlignmentOptions.TopLeft, bold: true);
            word.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(word.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(56, -26), new Vector2(70, 24));
            card.gameObject.SetActive(false);
        }

        private const float HomeX = 381f;

        /// <summary>minX: leftmost x (canvas px) it may sit at, so it clears the countermeasure row and the nozzle
        /// card when those have moved right; at home otherwise.</summary>
        public void Update(Aircraft ac, float minX)
        {
            float x = Mathf.Max(HomeX, minX);
            RectTransform crt = card.rectTransform;
            if (!Mathf.Approximately(crt.anchoredPosition.x, x)) crt.anchoredPosition = new Vector2(x, crt.anchoredPosition.y);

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

            if (speedLimit < 0f)
            {
                var gi = Object.FindObjectOfType<GearIndicator>();
                if (gi != null) { try { speedLimit = SpeedLimitRef(gi); } catch { speedLimit = 0f; } }
            }

            Color lightFill, lightEdge, wc, edge;
            string w;
            Color off = new Color(1f, 1f, 1f, 0.08f);
            switch (gs)
            {
                case LandingGear.GearState.LockedExtended:
                    bool fast = speedLimit > 1f && ac.speed > speedLimit;
                    lightFill = lightEdge = Ui.CText;
                    w = "DOWN"; wc = fast ? Ui.Orange : Ui.CText; edge = fast ? Ui.Orange : Ui.CEdge;
                    break;
                case LandingGear.GearState.Extending:
                case LandingGear.GearState.Retracting:
                    lightFill = new Color(1f, 0.71f, 0.28f, 0.35f); lightEdge = Ui.Amber;
                    w = "MOVING"; wc = Ui.Amber; edge = Ui.Amber;
                    break;
                default:
                    lightFill = off;
                    lightEdge = warn ? Ui.Orange : new Color(1f, 1f, 1f, 0.35f);
                    w = warn ? "GEAR UP!" : "UP"; wc = warn ? Ui.Orange : Ui.CDim; edge = warn ? Ui.Orange : Ui.CEdge;
                    break;
            }
            for (int i = 0; i < 3; i++)
            {
                fill[i].color = lightFill;
                foreach (Image e in edges[i]) e.color = lightEdge;
            }
            Ui.SetText(word, w);
            word.color = wc;
            card.Edge = edge;
        }
    }
}

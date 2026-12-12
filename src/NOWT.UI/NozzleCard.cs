using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C engine direction (design artboard CNozzle): a compact 128x62 card (gear card's width; was 196x82) left of the gear card,
    /// only on VTOL aircraft. Side view of the aircraft with a quarter-circle scale (0 deg = exhaust
    /// straight back, 90 deg = straight down) and a needle where the exhaust points; needle and arc
    /// turn amber past 45 deg. Big angle number and the game's vectoring mode underneath; amber top
    /// edge while hovering. Tilt-wing aircraft read WING TILT. Replaces the game's NozzleGauge /
    /// WingAngleGauge (hidden by GameHudHider). Hidden 3 s after the engines are back to 0 deg in
    /// forward flight.
    /// </summary>
    internal class NozzleCard
    {
        private const float W = 128, H = 62;
        internal const float HudGap = 16f; // space between the countermeasure row and the next card
        private static readonly Vector2 Pivot = new Vector2(39, -18); // needle pivot, from the card's top-left
        private const float ArcR = 27f, NeedleLen = 24f;

        private readonly SlantCard card;
        private readonly Image arcLit, needle, hub, tip;
        private readonly TextMeshProUGUI label, angleText, mode;

        private Aircraft forAc;
        private INozzleGauge nozzle;
        private IWingAngleGauge wing;
        private Component system;
        private FieldInfo modeField;
        private float idleSince = -1f;

        public NozzleCard(Transform parent)
        {
            card = Ui.Slant(parent, "Nozzle", Ui.CCard, Ui.CEdge, 0f);
            card.Slant = 0f; // square card (user asked for no tilt on gear / nozzle / brake)
            Ui.PlaceDesign(card.rectTransform, new Vector2(0, 0), new Vector2(0, 1), 216, 894, W, H); // just above the weapons panel: pinned bottom-left like it
            RectTransform rt = card.rectTransform;

            // Quarter-circle scale: back (left of the pivot) round to straight down.
            Image arcBg = ArcImage(rt, "Arc", new Color(1f, 1f, 1f, 0.18f));
            arcBg.fillAmount = 0.25f;
            arcLit = ArcImage(rt, "ArcLit", Ui.CText);
            foreach (float a in new[] { 0f, 45f, 90f })
            {
                Image tick = Ui.Image(rt, "Tick" + a, new Color(1f, 1f, 1f, 0.45f));
                Vector2 d = Dir(a);
                Ui.Place(tick.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Pivot + d * (ArcR + 0f), new Vector2(5, 1.2f));
                tick.rectTransform.localEulerAngles = new Vector3(0, 0, 180f + a);
            }

            // Aircraft side view, nose right.
            Color body = new Color(1f, 1f, 1f, 0.22f);
            Ui.Place(Ui.Image(rt, "Fuselage", body).rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), Pivot + new Vector2(-25, 0), new Vector2(40, 4));
            Ui.Place(Ui.Image(rt, "Canopy", body).rectTransform, new Vector2(0, 1), new Vector2(0, 0), Pivot + new Vector2(-7, 2), new Vector2(9, 3));

            needle = Ui.Image(rt, "Needle", Ui.CText);
            Ui.Place(needle.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), Pivot, new Vector2(NeedleLen - 3f, 2f));
            tip = Ui.Image(rt, "Tip", Ui.CText);
            Ui.Place(tip.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Pivot, new Vector2(5, 5));
            hub = Ui.Image(rt, "Hub", Ui.CText);
            hub.sprite = Ui.Disc;
            Ui.Place(hub.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Pivot, new Vector2(5, 5));

            const float tx = 62;
            label = Ui.Label(rt, "Label", 9, Ui.CDim, TextAlignmentOptions.TopLeft, bold: true);
            label.characterSpacing = 12;
            Ui.Place(label.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(tx, -9), new Vector2(W - tx - 4, 12));
            angleText = Ui.Label(rt, "Angle", 22, Ui.CText, TextAlignmentOptions.TopLeft, bold: true);
            angleText.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(angleText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(tx, -20), new Vector2(W - tx - 4, 24));
            mode = Ui.Label(rt, "Mode", 9, Ui.Amber, TextAlignmentOptions.TopLeft, bold: true);
            mode.characterSpacing = 8;
            Ui.Place(mode.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(tx, -44), new Vector2(W - tx - 4, 12));
            card.gameObject.SetActive(false);
        }

        /// <summary>Exhaust direction on screen (y up) for an angle: 0 = back (-x), 90 = down (-y).</summary>
        private static Vector2 Dir(float deg)
        {
            float r = deg * Mathf.Deg2Rad;
            return new Vector2(-Mathf.Cos(r), -Mathf.Sin(r));
        }

        private static Image ArcImage(RectTransform parent, string name, Color c)
        {
            Image img = Ui.Image(parent, name, c);
            img.sprite = ThinRing;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Radial360;
            img.fillOrigin = (int)Image.Origin360.Left;
            img.fillClockwise = false; // left, then round to the bottom
            Ui.Place(img.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Pivot, new Vector2(ArcR * 2f + 3f, ArcR * 2f + 3f));
            return img;
        }

        private static Sprite thinRing;
        private static Sprite ThinRing
        {
            get
            {
                if (thinRing != null) return thinRing;
                const int n = 128;
                var tex = new Texture2D(n, n, TextureFormat.ARGB32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                float c = (n - 1) / 2f, outer = n / 2f - 1f, inner = outer - n * 2f / 57f; // ~2px at the card's size
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(outer - r + 0.5f) * Mathf.Clamp01(r - inner + 0.5f)));
                }
                tex.Apply();
                thinRing = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
                thinRing.hideFlags = HideFlags.HideAndDontSave;
                return thinRing;
            }
        }

        private void Find(Aircraft ac)
        {
            forAc = ac;
            nozzle = null; wing = null; system = null; modeField = null;
            foreach (Component c in ac.GetComponentsInChildren<Component>(true))
            {
                if (c is INozzleGauge n) { nozzle = n; system = c; break; }
                if (wing == null && c is IWingAngleGauge w) { wing = w; system = c; }
            }
            if (system != null)
                modeField = AccessTools.Field(system.GetType(), "swivelDuctMode")
                    ?? AccessTools.Field(system.GetType(), "mode")
                    ?? AccessTools.Field(system.GetType(), "autoTilt");
        }

        private static readonly Dictionary<string, string> ModeNames = new Dictionary<string, string>
        {
            { "Forward", "FORWARD" }, { "ShortTakeoff", "SHORT T/O" }, { "Takeoff", "SHORT T/O" },
            { "ShortLanding", "SHORT LDG" }, { "Hover", "HOVER" }, { "Reverse", "REVERSE" }, { "Manual", "MANUAL" },
            { "True", "AUTO" }, { "False", "MANUAL" },
        };

        /// <summary>Design x of the card's left edge; it moves right past a long countermeasure row.</summary>
        public const float HomeX = 216f;
        /// <summary>Space between this card and the gear card at their home spots (381 - 216 - 128).</summary>
        public const float GapToGear = 37f;
        /// <summary>Right edge (canvas px from the left) while shown, else -1.</summary>
        public float Right { get; private set; } = -1f;

        /// <summary>tilesRight: where the countermeasure row ends (canvas px from the left). CNO-EVIL's chaff
        /// and decoy tiles made the row run under this card.</summary>
        public void Update(Aircraft ac, float tilesRight)
        {
            Right = -1f;
            if (ac != forAc) Find(ac);
            bool has = system != null && (nozzle != null || wing != null);

            float a = 0f;
            string modeKey = "";
            if (has)
            {
                try
                {
                    a = nozzle != null ? nozzle.GetNozzleAngle() : wing.GetWingAngle();
                    modeKey = modeField != null ? modeField.GetValue(system)?.ToString() ?? "" : "";
                }
                catch { has = false; }
            }

            // Forward flight with the engines straight back: tuck the card away after 3 s.
            bool idle = Mathf.Abs(a) < 1f && modeKey != "Hover" && modeKey != "ShortTakeoff" && modeKey != "Takeoff"
                && modeKey != "ShortLanding" && modeKey != "Reverse";
            float t = Time.time;
            if (idle) { if (idleSince < 0f) idleSince = t; }
            else idleSince = -1f;
            bool show = has && (idleSince < 0f || t - idleSince < 3f);
            if (card.gameObject.activeSelf != show) card.gameObject.SetActive(show);
            if (!show) return;
            float x = Mathf.Max(HomeX, tilesRight + HudGap);
            RectTransform crt = card.rectTransform;
            if (!Mathf.Approximately(crt.anchoredPosition.x, x)) crt.anchoredPosition = new Vector2(x, crt.anchoredPosition.y);
            Right = x + W;

            float shown = Mathf.Clamp(a, -30f, 135f);
            bool vertical = shown >= 45f;
            Color c = vertical ? Ui.Amber : Ui.CText;

            needle.rectTransform.localEulerAngles = new Vector3(0, 0, 180f + shown);
            tip.rectTransform.anchoredPosition = Pivot + Dir(shown) * NeedleLen;
            tip.rectTransform.localEulerAngles = new Vector3(0, 0, 45f + shown);
            needle.color = tip.color = hub.color = c;
            arcLit.fillAmount = Mathf.Clamp(shown, 0f, 90f) / 360f;
            arcLit.color = vertical ? Ui.Amber : new Color(0.95f, 0.96f, 0.97f, 0.7f);

            Ui.SetText(label, wing != null && nozzle == null ? "WING TILT" : "NOZZLES");
            Ui.SetText(angleText, $"{Mathf.RoundToInt(a)}<size=13><color=#B8C3CC>°</color></size>");
            string m = ModeNames.TryGetValue(modeKey, out string mm) ? mm : modeKey.ToUpperInvariant();
            Ui.SetText(mode, m);
            mode.color = m == "FORWARD" ? Ui.CDim : m == "MANUAL" || m == "AUTO" ? Ui.CText : Ui.Amber;
            card.Edge = m == "HOVER" ? Ui.Amber : Ui.CEdge;
        }
    }
}

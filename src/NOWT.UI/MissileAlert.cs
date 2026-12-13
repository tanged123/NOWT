using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Incoming-missile card just above the crosshair, for the missile that will reach you first (soonest
    /// impact, then nearest). Same build as the range bar's state chip: a small dark card with a 1px edge.
    ///   [SARH] MMR-S3   3.2 KM   6 S   8 O'CLOCK LOW   +1
    /// The seeker tag (IR, SARH, ARH, OPT ...; ACT once a radar missile's own seeker has locked) sits in an
    /// amber chip, then the missile's name, distance, time to impact, its clock position from your nose (HIGH /
    /// LOW past 20 degrees) and how many more are coming. A small chevron just outside the crosshair points at
    /// the missile on screen, behind you included. Critical (impact under 5 s or the seeker active): the chip
    /// and chevron turn orange and the chip blinks. It replaces the game's "Missile [IR] 3.8km" text list,
    /// which the new HUD hides.
    /// </summary>
    internal class MissileAlert
    {
        private const float Above = 74f;       // card centre, reference px above the screen centre
        private const float CardH = 24f, Pad = 4f, Gap = 6f;
        private const float ArrowRing = 44f;   // chevron distance from the screen centre
        private const float ArrowSize = 11f;
        private const float CriticalTti = 5f;  // seconds; same threshold as the missile radar

        private readonly MissileThreats threats;
        private readonly RectTransform root, arrowPivot;
        private readonly SlantCard card, chip;
        private readonly TextMeshProUGUI seeker, body;
        private readonly Chevron arrow;

        public MissileAlert(Transform parent, MissileThreats threats)
        {
            this.threats = threats;
            Vector2 mid = new Vector2(0.5f, 0.5f);
            root = Ui.Place(Ui.Rect("MissileAlert", parent), mid, mid, Vector2.zero, Vector2.zero);

            card = Ui.Slant(root, "Card", Color.clear, Color.clear, 0f);
            card.Slant = 0f;
            Ui.Place(card.rectTransform, mid, mid, new Vector2(0, Above), new Vector2(200, CardH));
            Ui.Border(card.rectTransform, Ui.CEdge, 1f);

            chip = Ui.Slant(card.rectTransform, "Seeker", Ui.Amber, Color.clear, 0f);
            chip.Slant = 0f;
            seeker = Ui.Label(chip.rectTransform, "Text", 12, Ui.CInk, TextAlignmentOptions.Center, bold: true);
            seeker.overflowMode = TextOverflowModes.Overflow;
            Ui.Fill(seeker.rectTransform);

            body = Ui.Label(card.rectTransform, "Body", 14, Ui.CText, TextAlignmentOptions.MidlineLeft, bold: true);
            body.overflowMode = TextOverflowModes.Overflow;
            body.richText = true;

            // The chevron sits on a pivot at the screen centre, turned toward the missile.
            arrowPivot = Ui.Place(Ui.Rect("ArrowPivot", root), mid, mid, Vector2.zero, Vector2.zero);
            arrow = Chevron.Make(arrowPivot, "Arrow", Ui.Amber, new Color(0.05f, 0.06f, 0.08f, 1f));
            Ui.Place(arrow.rectTransform, mid, mid, new Vector2(0, ArrowRing), new Vector2(ArrowSize, ArrowSize));

            root.gameObject.SetActive(false);
        }

        private static readonly string Unit = "<size=10><color=#FFFFFFA6>", UnitEnd = "</color></size>";

        public void Update(Aircraft ac)
        {
            threats.Update(ac);
            int i = Plugin.Cfg.HudMissileAlert.Value ? threats.MostUrgent() : -1;
            var csm = SceneSingleton<CameraStateManager>.i;
            Camera cam = csm != null ? csm.mainCamera : null;
            bool show = i >= 0 && cam != null;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;

            MissileThreats.Entry e = threats.Entries[i];
            float tti = e.Tti;
            bool critical = tti < CriticalTti || e.Active;
            Color accent = critical ? Ui.Orange : Ui.Amber;
            // Critical: the chip blinks at about 3 Hz; nothing else moves.
            float blink = critical ? Mathf.Lerp(0.35f, 1f, Mathf.PingPong(Time.unscaledTime * 6f, 1f)) : 1f;
            chip.color = new Color(accent.r, accent.g, accent.b, blink);
            arrow.Fill = accent;

            Ui.SetText(seeker, e.Active ? "ACT" : e.Seeker);
            string name = string.IsNullOrEmpty(e.Name) ? "" : $"<size=11><color=#FFFFFFCC>{e.Name}</color></size>   ";
            int more = threats.Entries.Count - 1;
            string extra = more > 0 ? $"   <color={Ui.Hex(accent)}>+{more}</color>" : "";
            Ui.SetText(body, $"{name}{MissileRadar.Km(e.Dist)}{Unit} KM{UnitEnd}   {ThreatMath.Seconds(tti)}{Unit} S{UnitEnd}   " +
                             $"{Unit}{ThreatMath.Position(e.Bearing, e.Elevation)}{UnitEnd}{extra}");

            // Card sized to its text: chip, gap, body.
            float chipW = Mathf.Max(CardH, seeker.preferredWidth + 10f);
            float bodyW = body.preferredWidth;
            float w = Pad + chipW + Gap + bodyW + Pad + 4f;
            card.rectTransform.sizeDelta = new Vector2(w, CardH);
            Ui.Place(chip.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(Pad, 0), new Vector2(chipW, CardH - 2f * Pad));
            Ui.Place(body.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(Pad + chipW + Gap, 0), new Vector2(bodyW + 4f, CardH));

            // Chevron: direction to the missile in the camera's screen plane (straight behind points down).
            Vector3 local = cam.transform.InverseTransformPoint(e.M.transform.position);
            Vector2 dir = new Vector2(local.x, local.y);
            if (dir.sqrMagnitude < 1e-4f) dir = local.z >= 0f ? Vector2.up : Vector2.down;
            arrowPivot.localEulerAngles = new Vector3(0, 0, -Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg);
        }
    }
}

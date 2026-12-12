using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Incoming-missile warning above the crosshair, for the missile that will reach you first (soonest impact,
    /// then nearest). It replaces the game's "Missile [IR] 3.8km" text list, which the new HUD hides:
    ///   MISSILE  SARH  MMR-S3   +1
    ///   3.2 KM   IMPACT 6 S   8 O'CLOCK LOW
    /// The first line names the seeker (IR, SARH, ARH, OPT ...; ACT once a radar missile's own seeker has
    /// locked) and the missile, plus how many more are coming. The second gives the distance, the time to
    /// impact and where it is as a clock position from your nose (HIGH / LOW past 20 degrees). An arrow on a
    /// ring round the crosshair points at the missile on screen, behind you included. Amber normally; orange
    /// and blinking when impact is under 5 s or the seeker has gone active.
    /// </summary>
    internal class MissileAlert
    {
        private const float Above = 210f;       // text centre, reference px above the screen centre
        private const float ArrowRing = 150f;   // arrow distance from the screen centre
        private const float CriticalTti = 5f;   // seconds; same threshold as the missile radar

        private readonly MissileThreats threats;
        private readonly RectTransform root, arrowPivot;
        private readonly CanvasGroup group;
        private readonly TextMeshProUGUI title, detail;
        private readonly Chevron arrow;

        public MissileAlert(Transform parent, MissileThreats threats)
        {
            this.threats = threats;
            Vector2 mid = new Vector2(0.5f, 0.5f);
            root = Ui.Place(Ui.Rect("MissileAlert", parent), mid, mid, Vector2.zero, Vector2.zero);
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = false;

            title = Ui.Label(root, "Title", 26, Ui.Amber, TextAlignmentOptions.Center, bold: true);
            title.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(title.rectTransform, mid, mid, new Vector2(0, Above + 14f), new Vector2(700, 32));
            Ui.DropShadow(title);

            detail = Ui.Label(root, "Detail", 17, Ui.CText, TextAlignmentOptions.Center, bold: true);
            detail.overflowMode = TextOverflowModes.Overflow;
            Ui.Place(detail.rectTransform, mid, mid, new Vector2(0, Above - 14f), new Vector2(700, 24));
            Ui.DropShadow(detail);

            // The arrow sits on a pivot at the screen centre, turned toward the missile.
            arrowPivot = Ui.Place(Ui.Rect("ArrowPivot", root), mid, mid, Vector2.zero, Vector2.zero);
            arrow = Chevron.Make(arrowPivot, "Arrow", Ui.Amber, new Color(0.05f, 0.06f, 0.08f, 1f));
            Ui.Place(arrow.rectTransform, mid, mid, new Vector2(0, ArrowRing), new Vector2(26, 26));

            root.gameObject.SetActive(false);
        }

        public void Update(Aircraft ac)
        {
            threats.Update(ac);
            int i = Plugin.Cfg.HudMissileAlert.Value ? threats.MostUrgent() : -1;
            Camera cam = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : null;
            bool show = i >= 0 && cam != null;
            if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
            if (!show) return;

            MissileThreats.Entry e = threats.Entries[i];
            float tti = e.Tti;
            bool critical = tti < CriticalTti || e.Active;
            Color col = critical ? Ui.Orange : Ui.Amber;
            // Blink at about 3 Hz while critical; steady otherwise.
            group.alpha = critical ? Mathf.Lerp(0.35f, 1f, Mathf.PingPong(Time.unscaledTime * 6f, 1f)) : 1f;

            string hex = Ui.Hex(col);
            string seeker = e.Active ? "ACT" : e.Seeker;
            string name = string.IsNullOrEmpty(e.Name) ? "" : $"  <size=70%><color=#FFFFFFCC>{e.Name}</color></size>";
            int more = threats.Entries.Count - 1;
            string extra = more > 0 ? $"   <size=70%><color={hex}>+{more}</color></size>" : "";
            Ui.SetText(title, $"<color={hex}>MISSILE</color>  <color=#FFFFFF>{seeker}</color>{name}{extra}");
            Ui.SetText(detail, $"{MissileRadar.Km(e.Dist)} KM   IMPACT {ThreatMath.Seconds(tti)} S   {ThreatMath.Position(e.Bearing, e.Elevation)}");

            // Arrow: direction to the missile in the camera's screen plane (straight behind points down).
            Vector3 local = cam.transform.InverseTransformPoint(e.M.transform.position);
            Vector2 dir = new Vector2(local.x, local.y);
            if (dir.sqrMagnitude < 1e-4f) dir = local.z >= 0f ? Vector2.up : Vector2.down;
            arrowPivot.localEulerAngles = new Vector3(0, 0, -Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg);
            arrow.Fill = col;
        }

        public void Hide()
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }
    }
}

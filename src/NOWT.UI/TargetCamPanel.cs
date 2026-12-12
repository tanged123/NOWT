using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Target camera (docs/hud-layout.md, zone TC Cameras): the right half of the camera pair across the top centre
    /// (centred when the missile camera is closed), third person only, with a HIT badge when your shots land on the
    /// locked target. It shows the picture the game already renders for the cockpit's target screen (TargetCam's
    /// camera, with the game's own text on it), so the target's name and range come from the game.
    /// </summary>
    internal class TargetCamPanel
    {
        private const float W = CameraPair.W, H = CameraPair.H;

        internal static readonly AccessTools.FieldRef<TargetCam, Camera> CamRef =
            AccessTools.FieldRefAccess<TargetCam, Camera>("cam");
        private static readonly AccessTools.FieldRef<TargetCam, Renderer> ScreenRef =
            AccessTools.FieldRefAccess<TargetCam, Renderer>("targetScreenRenderer");

        // Set by DisplayHitPatch.
        internal static Unit LastHitUnit;
        internal static float LastHitTime = -10f;
        internal static int HitCount;

        private readonly RectTransform panel, area;
        private readonly RawImage view;
        private readonly TextMeshProUGUI noFeed, hitText;
        private readonly RectTransform hitBadge;
        private bool warnedNoTexture;

        public TargetCamPanel(Transform parent)
        {
            panel = Ui.Place(Ui.Rect("TargetCam", parent), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -CameraPair.Top), new Vector2(W, H));
            area = CameraFrame.Build(panel, out view, out noFeed);

            // HIT badge, bottom-left of the picture.
            Image badge = Ui.Image(area, "Hit", Ui.Orange);
            hitBadge = Ui.Place(badge.rectTransform, Vector2.zero, Vector2.zero, new Vector2(14, 14), new Vector2(88, 28));
            hitText = Ui.Label(hitBadge, "Text", 17, CameraFrame.Ink, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(hitText.rectTransform);
            hitBadge.gameObject.SetActive(false);
            panel.gameObject.SetActive(false);
        }

        /// <summary>Whether the panel is open this frame (after Update).</summary>
        public bool Showing => panel.gameObject.activeSelf;

        /// <summary>Moves the panel's centre to <paramref name="x"/> reference px right of the screen centre.</summary>
        public void SetCentreX(float x)
        {
            if (!Mathf.Approximately(panel.anchoredPosition.x, x)) panel.anchoredPosition = new Vector2(x, -CameraPair.Top);
        }

        public void Update(Aircraft ac, bool thirdPerson)
        {
            // Before anything else: the game's target camera also feeds the cockpit screen.
            OwnAircraftHider.Use(ac, ac.targetCam != null ? CamRef(ac.targetCam) : null);
            Unit target = null;
            if (thirdPerson && Plugin.Cfg.HudTargetCam.Value && ac.weaponManager != null)
            {
                var list = ac.weaponManager.GetTargetList();
                if (list.Count > 0) target = list[0];
            }
            bool show = target != null && !target.disabled;
            if (!show) { Hide(); return; }
            if (!panel.gameObject.activeSelf) panel.gameObject.SetActive(true);

            // Picture
            Texture tex = FeedTexture(ac);
            view.texture = tex;
            view.enabled = tex != null;
            noFeed.enabled = tex == null;
            if (tex != null) PanelCamera.Crop(view, tex);

            // Hits
            bool hit = LastHitUnit == target && Time.time - LastHitTime < 1.5f;
            if (hitBadge.gameObject.activeSelf != hit) hitBadge.gameObject.SetActive(hit);
            if (hit) Ui.SetText(hitText, HitCount > 1 ? $"HIT  x{HitCount}" : "HIT");
        }

        /// <summary>Close the panel (no target, HUD hidden or panel handed to UI Plus).</summary>
        public void Hide()
        {
            if (panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
        }

        private Texture FeedTexture(Aircraft ac)
        {
            TargetCam tc = ac.targetCam;
            if (tc == null) return null;
            Camera cam = CamRef(tc);
            if (cam == null || !cam.enabled) return null;
            Texture tex = cam.targetTexture;
            if (tex == null)
            {
                Renderer r = ScreenRef(tc);
                if (r != null && r.sharedMaterial != null) tex = r.sharedMaterial.mainTexture;
            }
            if (tex == null && !warnedNoTexture)
            {
                warnedNoTexture = true;
                Plugin.Log.LogWarning("HUD: the target camera has no render texture; the target panel will show \"No feed\".");
            }
            return tex;
        }
    }

    /// <summary>Note hits on units so the target panel can flash HIT (the game only draws hit markers in the cockpit).</summary>
    [HarmonyPatch(typeof(CombatHUD), nameof(CombatHUD.DisplayHit))]
    internal static class DisplayHitPatch
    {
        private static void Prefix(Unit hitUnit)
        {
            if (hitUnit == null) return;
            if (hitUnit == TargetCamPanel.LastHitUnit && Time.time - TargetCamPanel.LastHitTime < 1.5f)
                TargetCamPanel.HitCount++;
            else
                TargetCamPanel.HitCount = 1;
            TargetCamPanel.LastHitUnit = hitUnit;
            TargetCamPanel.LastHitTime = Time.time;
            KillFeed.OnHit(hitUnit);
        }
    }
}

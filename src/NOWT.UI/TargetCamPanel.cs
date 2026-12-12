using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Top-centre target camera (design: 420x290), third person only, with a HIT badge when your shots land
    /// on the locked target. Two looks (Target Camera Look): MFD shows the picture the game already renders for
    /// the cockpit's target screen (TargetCam's camera, greyscale with its own text); HD renders NOWT's own
    /// full-colour camera from the same spot and zoom, with the target's name and range over it.
    /// </summary>
    internal class TargetCamPanel
    {
        private const float W = 420, H = 290, HeaderH = 44;

        internal static readonly AccessTools.FieldRef<TargetCam, Camera> CamRef =
            AccessTools.FieldRefAccess<TargetCam, Camera>("cam");
        private static readonly AccessTools.FieldRef<TargetCam, Renderer> ScreenRef =
            AccessTools.FieldRefAccess<TargetCam, Renderer>("targetScreenRenderer");

        // Set by DisplayHitPatch.
        internal static Unit LastHitUnit;
        internal static float LastHitTime = -10f;
        internal static int HitCount;

        private readonly RectTransform panel;
        private readonly RawImage view;
        private readonly TextMeshProUGUI name, range, noFeed, hitText;
        private readonly TextMeshProUGUI hdName, hdRange; // HD look: NOWT's text over the picture
        private readonly PanelCamera hd = new PanelCamera("NOWT.TargetCamHD");
        private readonly RectTransform hitBadge;
        private static readonly string Dim = Ui.Hex(Ui.CDim);
        private bool warnedNoTexture;

        public TargetCamPanel(Transform parent)
        {
            // Top centre at 90% (design 2026-12-04): panel raised 41px so the picture, now without its
            // header bars, starts ~6px from the top; exactly centred.
            panel = Ui.Place(Ui.Rect("TargetCam", parent), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, 41), new Vector2(W, H));
            panel.localScale = Vector3.one * 0.9f;

            // Header: amber LOCKED tab + name/range card, both slanted toward the screen centre.
            SlantCard locked = Ui.Slant(panel, "Locked", Ui.Amber, Color.clear, 0f);
            locked.Slant = 0f; // straight header (design: no tilt)
            Ui.Place(locked.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(8, 0), new Vector2(92, HeaderH));
            var lt = Ui.Label(locked.rectTransform, "Text", 18, Ui.CInk, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(lt.rectTransform);
            lt.characterSpacing = 4;
            lt.text = "LOCKED";
            locked.gameObject.SetActive(false); // header bars removed from the design

            SlantCard info = Ui.Slant(panel, "Info", Ui.CCardStrong, Ui.CEdge, 3f);
            info.Slant = 0f;
            Ui.Place(info.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(106, 0), new Vector2(W - 114, HeaderH));
            name = Ui.Label(info.rectTransform, "Name", 20, Ui.CText, TextAlignmentOptions.MidlineLeft, bold: true);
            Ui.Fill(name.rectTransform, 14, 3, 110, 0);
            range = Ui.Label(info.rectTransform, "Range", 28, Ui.CText, TextAlignmentOptions.MidlineRight, bold: true);
            Ui.Fill(range.rectTransform, 150, 3, 14, 0);
            range.overflowMode = TextOverflowModes.Overflow;
            info.gameObject.SetActive(false);

            // Feed box: 6px dark border around the game's target camera picture.
            Image box = Ui.Image(panel, "Box", Ui.CCard);
            Ui.Place(box.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(W, H - HeaderH - 8));
            Image inner = Ui.Image(box.rectTransform, "Inner", new Color32(0x1B, 0x21, 0x26, 255));
            RectTransform area = Ui.Fill(inner.rectTransform, 6, 6, 6, 6);
            view = Ui.Rect("View", area).gameObject.AddComponent<RawImage>();
            view.raycastTarget = false;
            Ui.Fill(view.rectTransform);

            noFeed = Ui.Label(area, "NoFeed", 13, new Color(0.95f, 0.96f, 0.97f, 0.5f), TextAlignmentOptions.Center, bold: true);
            Ui.Fill(noFeed.rectTransform);
            noFeed.text = "NO FEED";

            // Amber corner brackets, 22px, 3px thick, 10px in.
            foreach (var c in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) })
            {
                Vector2 p = new Vector2(c.x == 0 ? 10 : -10, c.y == 0 ? 10 : -10);
                Ui.Place(Ui.Image(area, "BrH", Ui.Amber).rectTransform, c, c, p, new Vector2(22, 3));
                Ui.Place(Ui.Image(area, "BrV", Ui.Amber).rectTransform, c, c, p, new Vector2(3, 22));
            }

            // HD look: target name top left, range top right (the MFD picture carries the game's own text).
            hdName = Ui.Label(area, "HdName", 16, Ui.CText, TextAlignmentOptions.TopLeft, bold: true);
            Ui.Fill(hdName.rectTransform, 40, 12, 150, 0);
            Ui.Outline(hdName);
            hdRange = Ui.Label(area, "HdRange", 18, Ui.CText, TextAlignmentOptions.TopRight, bold: true);
            Ui.Fill(hdRange.rectTransform, 150, 10, 40, 0);
            hdRange.overflowMode = TextOverflowModes.Overflow;
            Ui.Outline(hdRange);

            // HIT badge, slanted orange, bottom-left of the picture.
            SlantCard badge = Ui.Slant(area, "Hit", Ui.Orange, Color.clear, 0f);
            badge.Slant = -badge.Slant;
            hitBadge = Ui.Place(badge.rectTransform, Vector2.zero, Vector2.zero, new Vector2(22, 22), new Vector2(104, 34));
            hitText = Ui.Label(hitBadge, "Text", 20, Ui.CInk, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(hitText.rectTransform);
            hitBadge.gameObject.SetActive(false);
        }

        public void Update(Aircraft ac, bool thirdPerson)
        {
            // Before anything else: the game's target camera also feeds the cockpit screen.
            OwnAircraftHider.Use(ac, ac.targetCam != null ? CamRef(ac.targetCam) : null, hd.Cam);
            Unit target = null;
            if (thirdPerson && Plugin.Cfg.HudTargetCam.Value && ac.weaponManager != null)
            {
                var list = ac.weaponManager.GetTargetList();
                if (list.Count > 0) target = list[0];
            }
            bool show = target != null && !target.disabled;
            if (!show) { Hide(); return; }
            if (!panel.gameObject.activeSelf) panel.gameObject.SetActive(true);

            // Header
            string unitName = target.definition != null && !string.IsNullOrEmpty(target.definition.unitName)
                ? target.definition.unitName : target.unitName;
            Ui.SetText(name, (unitName ?? "TARGET").ToUpperInvariant());
            float km = Vector3.Distance(ac.transform.position, target.transform.position) / 1000f;
            Ui.SetText(range, (km >= 10f ? km.ToString("0") : km.ToString("0.0")) + $"<size=12><color={Dim}> km</color></size>");

            // Picture
            bool hdLook = Plugin.Cfg.TargetCamLook.Value == CameraLook.Hd;
            if (hdName.gameObject.activeSelf != hdLook) { hdName.gameObject.SetActive(hdLook); hdRange.gameObject.SetActive(hdLook); }
            if (hdLook)
            {
                Ui.SetText(hdName, name.text);
                Ui.SetText(hdRange, range.text);
            }
            Texture tex = hdLook ? HdTexture(ac) : FeedTexture(ac);
            if (!hdLook) hd.Render(false);
            view.texture = tex;
            view.enabled = tex != null;
            noFeed.enabled = tex == null;
            if (tex != null) PanelCamera.Crop(view, tex);

            // Hits
            bool hit = LastHitUnit == target && Time.time - LastHitTime < 1.5f;
            if (hitBadge.gameObject.activeSelf != hit) hitBadge.gameObject.SetActive(hit);
            if (hit) Ui.SetText(hitText, HitCount > 1 ? $"HIT  x{HitCount}" : "HIT");
        }

        /// <summary>Close the panel and stop the HD camera (no target, HUD hidden or panel handed to UI Plus).</summary>
        public void Hide()
        {
            hd.Render(false);
            if (panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
        }

        /// <summary>HD look: NOWT's colour camera at the game's target camera's spot and zoom. Null while that camera is off.</summary>
        private Texture HdTexture(Aircraft ac)
        {
            TargetCam tc = ac.targetCam;
            Camera src = tc != null ? CamRef(tc) : null;
            if (src == null || !src.enabled) { hd.Render(false); return null; }
            Rect r = view.rectTransform.rect;
            float aspect = r.height > 1f ? r.width / r.height : 408f / 226f;
            if (!hd.Ensure(ac, Plugin.Cfg.TargetCamResolution.Value, aspect, CameraLook.Hd)) return null;
            if (hd.Render(true, Plugin.Cfg.CameraPanelFps.Value))
            {
                Camera c = hd.Cam;
                c.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
                if (c.fieldOfView != src.fieldOfView) c.fieldOfView = src.fieldOfView;
                if (c.farClipPlane != src.farClipPlane) c.farClipPlane = src.farClipPlane;
            }
            return hd.Texture;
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
                Plugin.Log.LogWarning("HUD: the target camera has no render texture; the target panel will show NO FEED.");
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

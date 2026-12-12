using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Live missile camera (design: 380x238, 0.9 scale), top centre just left of the target camera, built like it:
    /// a dark frame, amber corner brackets and readouts over the picture. It opens when you launch a missile and
    /// shows a camera riding that missile (seeker view from the nose, or a chase view behind it), with brackets on
    /// the missile's target, the range and time to impact, and the missile's speed. The next-missile key steps
    /// through your missiles in flight. When the missile hits or is gone the picture holds for a moment with HIT or
    /// SIGNAL LOST, then moves on to your next missile or closes. Missile Camera Look picks the picture: HD
    /// (full colour, NOWT's text) or MFD (rendered like the game's target camera, grey boxed screen text).
    ///
    /// Idea and approach from two Nuclear Option mods: Missile Cam by Talamander (MIT; finding your own missiles
    /// in flight by owner id, the hold after an impact) and Missile Screen by byt[0]rpilot (a camera on the missile
    /// rendering into a screen, with the target boxed over it). No code is copied from Missile Screen, which has no
    /// licence. One camera is reused for every missile and renders only while the panel shows a missile in flight.
    /// </summary>
    internal class MissileCamPanel
    {
        private const float W = 380, H = 238, Border = 6, Scale = 0.9f;
        // The target camera spans 960 ± 189 px across the top (420 px at 0.9) with its picture 6 px from the top.
        private const float RightOfCentre = -(189 + 16), Top = -6;
        private const float ScanEvery = 0.2f; // seconds between looks for new missiles
        private const float MarkerMargin = 0.06f, MarkerSize = 30f;
        private const float SeekerAhead = 3f; // m ahead of the missile's centre: clear of its own nose
        private static readonly Vector3 ChaseOffset = new Vector3(0f, 2.5f, -14f);

        private readonly RectTransform panel, area, marker;
        private readonly RawImage view;
        private readonly TextMeshProUGUI title, range, speed, noFeed, statusText;
        private readonly TextMeshProUGUI mfdTopLeft, mfdTopRight, mfdBottomLeft, mfdBottomRight; // MFD look readouts
        private readonly Image[] markerParts;
        private readonly SlantCard status;

        private readonly MissileCamTracker tracker = new MissileCamTracker();
        private readonly List<Missile> mine = new List<Missile>();
        private readonly List<long> ids = new List<long>();
        private float nextScan;
        private Aircraft owner;
        // Missile.target is private in the game assembly; read it through a cached field ref.
        private static readonly AccessTools.FieldRef<Missile, Unit> MissileTarget = AccessTools.FieldRefAccess<Missile, Unit>("target");
        private Unit lastTarget;
        private bool lastFrameLive;

        private readonly PanelCamera camera = new PanelCamera("NOWT.MissileCam");
        private CameraLook look;

        public MissileCamPanel(Transform parent)
        {
            panel = Ui.Place(Ui.Rect("MissileCam", parent), new Vector2(0.5f, 1), new Vector2(1, 1), new Vector2(RightOfCentre, Top), new Vector2(W, H));
            panel.localScale = Vector3.one * Scale;

            Image box = Ui.Image(panel, "Box", Ui.CCard);
            Ui.Fill(box.rectTransform);
            Image inner = Ui.Image(box.rectTransform, "Inner", new Color32(0x1B, 0x21, 0x26, 255));
            area = Ui.Fill(inner.rectTransform, Border, Border, Border, Border);
            view = Ui.Rect("View", area).gameObject.AddComponent<RawImage>();
            view.raycastTarget = false;
            Ui.Fill(view.rectTransform);

            noFeed = Ui.Label(area, "NoFeed", 13, new Color(0.95f, 0.96f, 0.97f, 0.5f), TextAlignmentOptions.Center, bold: true);
            Ui.Fill(noFeed.rectTransform);
            noFeed.text = "NO FEED";

            // Boresight: a small cross in the middle of the picture.
            Color sight = new Color(1f, 1f, 1f, 0.55f);
            Ui.Place(Ui.Image(area, "SightH", sight).rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18, 1.5f));
            Ui.Place(Ui.Image(area, "SightV", sight).rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1.5f, 18));

            // Amber corner brackets, as on the target camera.
            foreach (var c in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) })
            {
                Vector2 p = new Vector2(c.x == 0 ? 10 : -10, c.y == 0 ? 10 : -10);
                Ui.Place(Ui.Image(area, "BrH", Ui.Amber).rectTransform, c, c, p, new Vector2(22, 3));
                Ui.Place(Ui.Image(area, "BrV", Ui.Amber).rectTransform, c, c, p, new Vector2(3, 22));
            }

            // Target brackets: four corners around the target, moved over the picture each frame.
            marker = Ui.Place(Ui.Rect("Target", area), Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(MarkerSize, MarkerSize));
            markerParts = new Image[8];
            int k = 0;
            foreach (var c in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) })
            {
                markerParts[k] = Ui.Image(marker, "H", Ui.Amber);
                Ui.Place(markerParts[k++].rectTransform, c, c, Vector2.zero, new Vector2(10, 2));
                markerParts[k] = Ui.Image(marker, "V", Ui.Amber);
                Ui.Place(markerParts[k++].rectTransform, c, c, Vector2.zero, new Vector2(2, 10));
            }

            // Readouts over the picture: weapon and count top left, range and time to impact top right, speed bottom left.
            title = Ui.Label(area, "Title", 16, Ui.CText, TextAlignmentOptions.TopLeft, bold: true);
            Ui.Fill(title.rectTransform, 40, 12, 150, 0);
            Ui.Outline(title);
            range = Ui.Label(area, "Range", 16, Ui.CText, TextAlignmentOptions.TopRight, bold: true);
            Ui.Fill(range.rectTransform, 150, 12, 40, 0);
            range.overflowMode = TextOverflowModes.Overflow;
            Ui.Outline(range);
            speed = Ui.Label(area, "Speed", 14, Ui.CText, TextAlignmentOptions.BottomLeft, bold: true);
            Ui.Fill(speed.rectTransform, 40, 0, 150, 12);
            Ui.Outline(speed);

            // HIT / SIGNAL LOST badge while the picture holds.
            status = Ui.Slant(area, "Status", Ui.Orange, Color.clear, 0f);
            Ui.Place(status.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(150, 30));
            statusText = Ui.Label(status.rectTransform, "Text", 17, Ui.CInk, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(statusText.rectTransform);
            statusText.text = "SIGNAL LOST";
            status.gameObject.SetActive(false);

            // MFD look: the cockpit screen's grey boxed text in the four corners instead.
            mfdTopLeft = MfdLabel(area, "MfdTL", TextAlignmentOptions.TopLeft);
            mfdTopRight = MfdLabel(area, "MfdTR", TextAlignmentOptions.TopRight);
            mfdBottomLeft = MfdLabel(area, "MfdBL", TextAlignmentOptions.BottomLeft);
            mfdBottomRight = MfdLabel(area, "MfdBR", TextAlignmentOptions.BottomRight);
            ApplyLook(Plugin.Cfg.MissileCamLook.Value);

            panel.gameObject.SetActive(false);
        }

        /// <summary>The next-missile key, read once per frame by HudRoot.</summary>
        public static bool NextPressed()
        {
            KeyCode key = Plugin.Cfg.MissileCamKey.Value;
            return key != KeyCode.None && Input.GetKeyDown(key) && !Cursor.visible && !SettingsScreen.IsOpen;
        }

        public void Update(Aircraft ac)
        {
            if (!Plugin.Cfg.HudMissileCam.Value) { Hide(); return; }
            if (ac != owner)
            {
                owner = ac;
                tracker.Reset();
                mine.Clear();
                nextScan = 0f;
            }
            if (Plugin.Cfg.MissileCamLook.Value != look) ApplyLook(Plugin.Cfg.MissileCamLook.Value);

            float now = Time.unscaledTime;
            if (now >= nextScan)
            {
                nextScan = now + ScanEvery;
                Scan(ac);
            }
            mine.RemoveAll(m => m == null || m.disabled);
            ids.Clear();
            foreach (Missile m in mine) ids.Add((long)m.persistentID.Id);

            tracker.Update(ids, now, NextPressed(), Plugin.Cfg.MissileCamFollowNew.Value);
            if (!tracker.Selected.HasValue) { Hide(); return; }
            if (!panel.gameObject.activeSelf) panel.gameObject.SetActive(true);

            int index = tracker.Lingering ? -1 : ids.IndexOf(tracker.Selected.Value);
            Missile missile = index >= 0 ? mine[index] : null;
            if (missile == null) Hold();
            else Live(missile, index);
        }

        /// <summary>Close the panel and stop rendering (HUD hidden, panel off or no missile to show).</summary>
        public void Hide()
        {
            camera.Render(false);
            if (panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
            lastFrameLive = false;
        }

        // ---- per frame ----

        private void Live(Missile m, int index)
        {
            lastFrameLive = true;
            if (status.gameObject.activeSelf) status.gameObject.SetActive(false);

            Rect r = view.rectTransform.rect;
            float aspect = r.height > 1f ? r.width / r.height : 368f / 226f;
            bool hasPicture = camera.Ensure(owner, Plugin.Cfg.MissileCamResolution.Value, aspect, look);
            Camera cam = camera.Cam;
            if (hasPicture)
            {
                PlaceCamera(cam, m);
                camera.Render(true);
                view.texture = camera.Texture;
                PanelCamera.Crop(view, camera.Texture);
            }
            view.enabled = hasPicture;
            noFeed.enabled = !hasPicture;

            string name = UnitLabel(m).ToUpperInvariant();
            string count = MissileCamMath.FormatIndex(index, mine.Count);
            string spd = UnitConverter.SpeedReading(m.speed);

            Unit target = MissileTarget(m);
            if (target != null && target.disabled) target = null;
            lastTarget = target;
            float dist = -1f, tti = -1f;
            if (target != null)
            {
                Vector3 rel = target.transform.position - m.transform.position;
                dist = rel.magnitude;
                Vector3 vm = m.rb != null ? m.rb.velocity : m.transform.forward * m.speed;
                Vector3 vt = target.rb != null ? target.rb.velocity : Vector3.zero;
                float closing = dist > 1f ? Vector3.Dot(vm - vt, rel / dist) : 0f;
                tti = MissileCamMath.TimeToGo(dist, closing);
            }

            if (look == CameraLook.Mfd)
            {
                Ui.SetText(mfdTopLeft, MissileCamMath.MfdBlock(
                    "RNG " + (target != null ? MissileCamMath.FormatKm(dist) + "km" : "--"),
                    "ALT " + UnitConverter.AltitudeReading(m.transform.GlobalPosition().y),
                    "SPD " + spd));
                Ui.SetText(mfdTopRight, MissileCamMath.MfdBlock(
                    "TTI " + MissileCamMath.FormatTime(tti),
                    target != null ? "TGT " + UnitLabel(target).ToUpperInvariant() : "NO TGT"));
                Ui.SetText(mfdBottomLeft, MissileCamMath.MfdBlock(count.Length > 0 ? name + " " + count : name));
                Ui.SetText(mfdBottomRight, MissileCamMath.MfdBlock(
                    "MODE: " + (Plugin.Cfg.MissileCamView.Value == MissileCamView.Chase ? "CHS" : "SKR")));
            }
            else
            {
                Ui.SetText(title, name + (count.Length > 0 ? $"  <color={Dim}>{count}</color>" : ""));
                Ui.SetText(speed, spd);
                Ui.SetText(range, target == null ? $"<color={Dim}>NO TARGET</color>"
                    : MissileCamMath.FormatKm(dist) + $"<size=11><color={Dim}> km</color></size>  " +
                      $"<color={Dim}>T</color> " + MissileCamMath.FormatTime(tti));
            }

            if (target == null || !hasPicture) { SetMarker(false, 0f, 0f, false); return; }
            Vector3 vp = cam.WorldToViewportPoint(target.transform.position);
            bool inView = MissileCamMath.PlaceMarker(vp.x, vp.y, vp.z, MarkerMargin, out float u, out float v);
            SetMarker(true, u, v, inView);
        }

        /// <summary>The shown missile hit or is gone: keep its last picture (the camera stops) with a badge.</summary>
        private void Hold()
        {
            camera.Render(false);
            if (lastFrameLive)
            {
                lastFrameLive = false;
                bool hit = lastTarget != null && TargetCamPanel.LastHitUnit == lastTarget && Time.time - TargetCamPanel.LastHitTime < 1f;
                status.color = look == CameraLook.Mfd ? MfdBox : hit ? Ui.Orange : Ui.CCardStrong;
                statusText.color = look == CameraLook.Mfd || !hit ? Ui.CText : Ui.CInk;
                Ui.SetText(statusText, hit ? "HIT" : "SIGNAL LOST");
                SetMarker(false, 0f, 0f, false);
            }
            if (!status.gameObject.activeSelf) status.gameObject.SetActive(true);
        }

        private void SetMarker(bool show, float u, float v, bool inView)
        {
            if (marker.gameObject.activeSelf != show) marker.gameObject.SetActive(show);
            if (!show) return;
            Rect r = area.rect; // the picture is made at the view's shape, so viewport 0..1 spans the whole area
            marker.anchoredPosition = new Vector2(u * r.width, v * r.height);
            Color on = look == CameraLook.Mfd ? Color.white : Ui.Amber;
            Color c = inView ? on : new Color(on.r, on.g, on.b, 0.45f); // dim at the edge: off picture
            if (markerParts[0].color != c) foreach (Image img in markerParts) img.color = c;
        }

        // ---- missiles ----

        /// <summary>Your missiles in flight, in launch order (the game's units, owner id = your aircraft).</summary>
        private void Scan(Aircraft ac)
        {
            mine.Clear();
            var me = ac.persistentID;
            // UnitRegistry.allUnits drops units once they are disabled.
            foreach (var unit in UnitRegistry.allUnits)
                if (unit is Missile m && m != null && !m.disabled && m.ownerID == me)
                    mine.Add(m);
            mine.Sort((a, b) => ((long)a.persistentID.Id).CompareTo((long)b.persistentID.Id));
        }

        private static string UnitLabel(Unit u)
        {
            if (u.definition != null && !string.IsNullOrEmpty(u.definition.unitName)) return u.definition.unitName;
            return string.IsNullOrEmpty(u.unitName) ? "MISSILE" : u.unitName;
        }

        private static readonly string Dim = Ui.Hex(Ui.CDim);

        // ---- camera ----

        /// <summary>Seeker view looks out of the nose; chase view sits behind and above. The horizon stays level.</summary>
        private static void PlaceCamera(Camera cam, Missile m)
        {
            Transform t = m.transform;
            Vector3 fwd = t.forward;
            Vector3 up = Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) < 0.98f ? Vector3.up : t.up; // straight up or down: no horizon to keep
            Quaternion rot = Quaternion.LookRotation(fwd, up);
            Vector3 pos = Plugin.Cfg.MissileCamView.Value == MissileCamView.Chase
                ? t.position + rot * ChaseOffset
                : t.position + fwd * SeekerAhead;
            cam.transform.SetPositionAndRotation(pos, rot);
            float fov = Plugin.Cfg.MissileCamFov.Value, far = Plugin.Cfg.MissileCamRange.Value;
            if (cam.fieldOfView != fov) cam.fieldOfView = fov;
            if (cam.farClipPlane != far) cam.farClipPlane = far;
        }

        // ---- look ----

        /// <summary>Grey of the cockpit screen's text boxes, used for the MFD look's badge.</summary>
        internal static readonly Color MfdBox = new Color(0.5f, 0.5f, 0.5f, 0.8f);

        /// <summary>White screen-style text for the MFD look; MissileCamMath.MfdBlock draws its grey boxes.</summary>
        internal static TextMeshProUGUI MfdLabel(Transform parent, string name, TextAlignmentOptions align)
        {
            var t = Ui.Label(parent, name, 14, Color.white, align, bold: false);
            Ui.Fill(t.rectTransform, 8, 8, 8, 8);
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = true;
            return t;
        }

        private void ApplyLook(CameraLook l)
        {
            look = l;
            bool mfd = l == CameraLook.Mfd;
            title.gameObject.SetActive(!mfd);
            range.gameObject.SetActive(!mfd);
            speed.gameObject.SetActive(!mfd);
            mfdTopLeft.gameObject.SetActive(mfd);
            mfdTopRight.gameObject.SetActive(mfd);
            mfdBottomLeft.gameObject.SetActive(mfd);
            mfdBottomRight.gameObject.SetActive(mfd);
            lastFrameLive = false;
        }
    }

    /// <summary>Where the missile camera sits.</summary>
    internal enum MissileCamView
    {
        /// <summary>Out of the missile's nose, what its seeker sees.</summary>
        Seeker,
        /// <summary>Behind and above the missile.</summary>
        Chase,
    }
}

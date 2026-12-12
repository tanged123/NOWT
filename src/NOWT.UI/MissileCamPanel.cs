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
    /// SIGNAL LOST, then moves on to your next missile or closes.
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

        private Camera cam;
        private RenderTexture texture;
        private int failedAt = -1; // resolution the camera last failed to build at (-1: none); another size or aircraft tries again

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
                DestroyCamera(); // the next aircraft may have another target camera to copy settings from
                failedAt = -1;
            }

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
            if (cam != null && cam.enabled) cam.enabled = false;
            if (panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
            lastFrameLive = false;
        }

        // ---- per frame ----

        private void Live(Missile m, int index)
        {
            lastFrameLive = true;
            if (status.gameObject.activeSelf) status.gameObject.SetActive(false);

            bool hasPicture = EnsureCamera(owner);
            if (hasPicture)
            {
                PlaceCamera(m);
                if (!cam.enabled) cam.enabled = true;
            }
            view.enabled = hasPicture;
            noFeed.enabled = !hasPicture;
            if (hasPicture) Crop();

            string count = MissileCamMath.FormatIndex(index, mine.Count);
            Ui.SetText(title, UnitLabel(m).ToUpperInvariant() + (count.Length > 0 ? $"  <color={Dim}>{count}</color>" : ""));
            Ui.SetText(speed, UnitConverter.SpeedReading(m.speed));

            Unit target = MissileTarget(m);
            if (target != null && target.disabled) target = null;
            lastTarget = target;
            if (target == null)
            {
                Ui.SetText(range, $"<color={Dim}>NO TARGET</color>");
                SetMarker(false, 0f, 0f, false);
                return;
            }

            Vector3 rel = target.transform.position - m.transform.position;
            float dist = rel.magnitude;
            Vector3 vm = m.rb != null ? m.rb.velocity : m.transform.forward * m.speed;
            Vector3 vt = target.rb != null ? target.rb.velocity : Vector3.zero;
            float closing = dist > 1f ? Vector3.Dot(vm - vt, rel / dist) : 0f;
            float tti = MissileCamMath.TimeToGo(dist, closing);
            Ui.SetText(range, MissileCamMath.FormatKm(dist) + $"<size=11><color={Dim}> km</color></size>  " +
                              $"<color={Dim}>T</color> " + MissileCamMath.FormatTime(tti));

            if (!hasPicture) { SetMarker(false, 0f, 0f, false); return; }
            Vector3 vp = cam.WorldToViewportPoint(target.transform.position);
            bool inView = MissileCamMath.PlaceMarker(vp.x, vp.y, vp.z, MarkerMargin, out float u, out float v);
            SetMarker(true, u, v, inView);
        }

        /// <summary>The shown missile hit or is gone: keep its last picture (the camera stops) with a badge.</summary>
        private void Hold()
        {
            if (cam != null && cam.enabled) cam.enabled = false;
            if (lastFrameLive)
            {
                lastFrameLive = false;
                bool hit = lastTarget != null && TargetCamPanel.LastHitUnit == lastTarget && Time.time - TargetCamPanel.LastHitTime < 1f;
                status.color = hit ? Ui.Orange : Ui.CCardStrong;
                statusText.color = hit ? Ui.CInk : Ui.CText;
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
            Color c = inView ? Ui.Amber : new Color(Ui.Amber.r, Ui.Amber.g, Ui.Amber.b, 0.45f); // dim at the edge: off picture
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
        private void PlaceCamera(Missile m)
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

        /// <summary>Make the camera and its picture on first use. False (NO FEED) if that failed.</summary>
        private bool EnsureCamera(Aircraft ac)
        {
            int res = Plugin.Cfg.MissileCamResolution.Value;
            if (cam != null && texture != null && texture.height == res) return true;
            if (failedAt == res) return false;
            DestroyCamera(); // gone with the last scene, or the resolution changed: free the old picture too
            try
            {
                Rect r = view.rectTransform.rect;
                float aspect = r.height > 1f ? r.width / r.height : 368f / 226f;
                int h = res, w = Mathf.RoundToInt(h * aspect);
                texture = new RenderTexture(w, h, 24) { name = "NOWT.MissileCam" };
                texture.Create();

                cam = new GameObject("NOWT.MissileCam").AddComponent<Camera>();
                // Draw like the game's own target camera (layers, clear, near plane), else like the main view.
                var csm = SceneSingleton<CameraStateManager>.i;
                Camera main = csm != null ? csm.mainCamera : Camera.main;
                Camera like = TargetCamera(ac) ?? main;
                if (like != null) cam.CopyFrom(like);
                cam.enabled = false;
                cam.targetTexture = texture;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = Plugin.Cfg.MissileCamRange.Value;
                CopyPipelineSettings(main != null ? main : like, cam);
                view.texture = texture;
                Plugin.Log.LogInfo($"HUD: missile camera ready ({w}x{h}, like {(like != null ? like.name : "default")}).");
                return true;
            }
            catch (System.Exception e)
            {
                failedAt = res;
                Plugin.Log.LogWarning($"HUD: the missile camera could not be made; the panel will show NO FEED. {e}");
                DestroyCamera();
                return false;
            }
        }

        private void DestroyCamera()
        {
            if (cam != null) Object.Destroy(cam.gameObject);
            cam = null;
            if (texture != null)
            {
                texture.Release();
                Object.Destroy(texture);
            }
            texture = null;
            view.texture = null;
        }

        private static Camera TargetCamera(Aircraft ac)
        {
            TargetCam tc = ac != null ? ac.targetCam : null;
            if (tc == null) return null;
            Camera c = TargetCamPanel.CamRef(tc);
            return c != null ? c : null;
        }

        /// <summary>
        /// Copy the render pipeline's per-camera settings (post-processing, volume layers, anti-aliasing) so the
        /// picture is graded like the game's. Done by name: NOWT does not reference the pipeline assembly.
        /// </summary>
        private static void CopyPipelineSettings(Camera from, Camera to)
        {
            try
            {
                System.Type type = AccessTools.TypeByName("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData");
                if (type == null || from == null) return;
                Component src = from.GetComponent(type);
                if (src == null) return;
                Component dst = to.GetComponent(type);
                if (dst == null) dst = to.gameObject.AddComponent(type);
                foreach (string name in new[] { "renderPostProcessing", "volumeLayerMask", "antialiasing", "renderShadows" })
                {
                    var p = AccessTools.Property(type, name);
                    if (p != null && p.CanRead && p.CanWrite) p.SetValue(dst, p.GetValue(src, null), null);
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"HUD: missile camera keeps the default look (render settings not copied: {e.Message}).");
            }
        }

        /// <summary>Fill the view without stretching, as the target camera does.</summary>
        private void Crop()
        {
            Rect r = view.rectTransform.rect;
            if (texture == null || r.height < 1f || texture.height < 1) return;
            float viewAspect = r.width / r.height, texAspect = (float)texture.width / texture.height;
            Rect uv = texAspect < viewAspect
                ? new Rect(0f, (1f - texAspect / viewAspect) / 2f, 1f, texAspect / viewAspect)
                : new Rect((1f - viewAspect / texAspect) / 2f, 0f, viewAspect / texAspect, 1f);
            if (view.uvRect != uv) view.uvRect = uv;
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

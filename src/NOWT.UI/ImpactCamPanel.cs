using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Missile impact camera (420x238 at 0.9, top centre, chase and cockpit views). It replaces NOWT's old chase-view
    /// target camera panel; in the cockpit the game's own target screen stays as it is.
    /// It stays closed until one of your missiles is within <see cref="Settings.ImpactCamRange"/> of the aircraft
    /// it is chasing, then shows a camera just behind that missile looking where its nose points, so the hit is in
    /// frame. After a hit the camera locks onto the aircraft it hit and follows the wreck down for a few seconds;
    /// after a miss it stops where it was for a moment. HIT or MISS shows, then the panel closes. Aircraft targets only.
    /// Kill cam: when your guns hit an aircraft it opens on that aircraft (camera on your line to it, a little short),
    /// stays while the hits keep coming, and follows the wreck down with KILL if it goes down.
    ///
    /// Approach from PR #6's missile camera (finding your missiles by owner id, Missile.target read by field ref,
    /// a camera of our own rendering into a texture) and Missile Cam by Talamander (MIT).
    /// </summary>
    internal class ImpactCamPanel
    {
        private const float W = 420, H = 238, Border = 6, Scale = 0.9f;
        private const float Top = -6; // picture 6 px from the top, centred (the funds counter sits right of it)
        private const float ScanEvery = 0.1f;        // seconds between looks for your missiles
        private const float HoldSeconds = 2.5f;      // after a miss: picture keeps running where the camera stopped
        private const float WreckSeconds = 5f;       // after a hit: the camera follows the aircraft it hit this long
        private const float WreckDistance = 30f;     // ... pulling back to this far from it
        private const float WreckPullBack = 1.5f;    // ... over this many seconds
        private const int PictureHeight = 360;
        private const float Fov = 50f, FarClip = 20000f;
        private static readonly Vector3 BehindOffset = new Vector3(0f, 1.5f, -12f); // in the missile's level frame
        private const float SlideIn = 0.22f, SlideOut = 0.18f; // seconds to drop in from above / go back up
        private const float GunLinger = 2.5f;        // kill cam: open this long after your last gun hit
        private const float GunShort = 40f;          // ... camera this far short of the target, on your line to it
        private const float GunRise = 3f;            // ... and this far above that line

        // Missile.target is private in the game assembly.
        private static readonly AccessTools.FieldRef<Missile, Unit> MissileTarget = AccessTools.FieldRefAccess<Missile, Unit>("target");
        private static readonly AccessTools.FieldRef<TargetCam, Camera> TargetCamRef = AccessTools.FieldRefAccess<TargetCam, Camera>("cam");

        private readonly RectTransform panel;
        private readonly RawImage view;
        private readonly TextMeshProUGUI info, badgeText;
        private readonly RectTransform badge;

        private readonly List<Missile> mine = new List<Missile>();
        private HashSet<Missile> inRange = new HashSet<Missile>(), inRangeBefore = new HashSet<Missile>();
        private float nextScan;
        private Aircraft owner;

        private Missile shown;          // the missile being followed
        private bool following;         // true while following (Unity nulls a destroyed missile, so keep our own flag)
        private Unit shownTarget;
        private string targetName = "";
        private float holdUntil = -1f;  // >= 0 while holding after the missile is gone
        private float holdStart;
        private Unit wreck;             // the aircraft the missile hit, followed while holding (null after a miss)
        private Vector3 wreckDir;       // world direction from the wreck to the camera, kept from the impact
        private float wreckStartDist;
        private bool holdIsGun;         // the hold is the kill cam's (a new gun hit may take it; a missile shot's is kept)
        private bool firstRender;       // the camera has rendered since it was made (telemetry)

        // Kill cam: your gun hits on an aircraft.
        private Aircraft gunTarget;     // non-null while the kill cam follows it
        private float gunLastHit = -10f, lastSeenHit = -10f;
        private Vector3 gunDir;         // smoothed direction from you to the target

        private bool wanted;            // the panel should be on screen (it slides toward this)
        private float slide;            // 0 = above the screen, 1 = in place

        private Camera cam;
        private RenderTexture texture;
        private bool buildFailed;

        public ImpactCamPanel(Transform parent)
        {
            panel = Ui.Place(Ui.Rect("ImpactCam", parent), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, Top), new Vector2(W, H));
            panel.localScale = Vector3.one * Scale;

            Image box = Ui.Image(panel, "Box", Ui.CCard);
            Ui.Fill(box.rectTransform);
            Image inner = Ui.Image(box.rectTransform, "Inner", new Color32(0x1B, 0x21, 0x26, 255));
            RectTransform area = Ui.Fill(inner.rectTransform, Border, Border, Border, Border);
            view = Ui.Rect("View", area).gameObject.AddComponent<RawImage>();
            view.raycastTarget = false;
            Ui.Fill(view.rectTransform);

            // Amber corner brackets, as on the target camera.
            foreach (var c in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) })
            {
                Vector2 p = new Vector2(c.x == 0 ? 10 : -10, c.y == 0 ? 10 : -10);
                Ui.Place(Ui.Image(area, "BrH", Ui.Amber).rectTransform, c, c, p, new Vector2(22, 3));
                Ui.Place(Ui.Image(area, "BrV", Ui.Amber).rectTransform, c, c, p, new Vector2(3, 22));
            }

            // Missile, target and range, top left.
            info = Ui.Label(area, "Info", 14, Ui.CText, TextAlignmentOptions.TopLeft, bold: true);
            Ui.Fill(info.rectTransform, 18, 16, 18, 16);

            // HIT / MISS badge, bottom centre.
            SlantCard b = Ui.Slant(area, "Badge", Ui.Orange, Color.clear, 0f);
            badge = Ui.Place(b.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(110, 32));
            badgeText = Ui.Label(badge, "Text", 18, Ui.CInk, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(badgeText.rectTransform);
            badge.gameObject.SetActive(false);

            panel.gameObject.SetActive(false);
        }

        public void Update(Aircraft ac)
        {
            Pick(ac);
            Animate();
        }

        /// <summary>Choose what the camera shows this frame (a missile, the kill cam, a hold) or slide it away.</summary>
        private void Pick(Aircraft ac)
        {
            if (!Plugin.Cfg.HudImpactCam.Value) { Close(); return; }
            if (ac != owner)
            {
                owner = ac;
                mine.Clear();
                Close();
                nextScan = 0f;
            }

            float now = Time.unscaledTime;
            if (now >= nextScan)
            {
                nextScan = now + ScanEvery;
                Scan(ac);
            }
            mine.RemoveAll(m => m == null || m.disabled);

            float range = Plugin.Cfg.ImpactCamRange.Value;
            Aircraft hitAc = NewGunHit(); // read every frame, so hits during a missile shot don't open the kill cam later

            // Your missiles inside the range of the aircraft they chase. One that has just come in takes the
            // camera, even from another missile or from the wreck of the last hit.
            var swap = inRangeBefore; inRangeBefore = inRange; inRange = swap;
            inRange.Clear();
            Missile closest = null, newcomer = null;
            Unit closestTarget = null, newcomerTarget = null;
            float closestD = float.MaxValue, newcomerD = float.MaxValue;
            foreach (Missile m in mine)
            {
                Unit t = TargetOf(m);
                if (!(t is Aircraft)) continue;
                float d = Vector3.Distance(m.transform.position, t.transform.position);
                if (d > range) continue;
                inRange.Add(m);
                if (d < closestD) { closestD = d; closest = m; closestTarget = t; }
                if (m != shown && !inRangeBefore.Contains(m) && d < newcomerD) { newcomerD = d; newcomer = m; newcomerTarget = t; }
            }
            if (newcomer != null) { Take(newcomer, newcomerTarget, newcomerD); return; }

            // Following a missile: keep on it until it's gone or it has passed its target.
            if (following)
            {
                if (shown == null || shown.disabled) { StartHold(); }
                else
                {
                    Unit t = TargetOf(shown);
                    if (t != null) { shownTarget = t; targetName = Label(t); }
                    float d = t != null ? Vector3.Distance(shown.transform.position, t.transform.position) : float.MaxValue;
                    if (t == null || d > range * 1.2f) StartHold(); // lost its target or flew past: a miss
                    else { Follow(shown, d); return; }
                }
            }

            // Kill cam: a new gun hit on a live aircraft opens it (or moves it to that aircraft), unless a missile
            // shot's hold is on screen.
            bool missileHold = holdUntil >= 0f && !holdIsGun;
            if (hitAc != null && !missileHold && Plugin.Cfg.HudKillCam.Value)
            {
                if (hitAc != gunTarget) { gunTarget = hitAc; gunDir = Vector3.zero; UiPerf.ImpactOpened($"kill cam on {Label(hitAc)}"); }
                gunLastHit = now;
                holdUntil = -1f;
                wreck = null;
            }
            if (gunTarget != null)
            {
                if (!Plugin.Cfg.HudKillCam.Value) gunTarget = null;
                else if (gunTarget.disabled) { StartWreck(gunTarget, "KILL", gun: true); gunTarget = null; }
                else if (now - gunLastHit > GunLinger) gunTarget = null;
                else { FollowGun(ac, gunTarget, now); return; }
            }

            if (holdUntil >= 0f)
            {
                if (now < holdUntil)
                {
                    if (Show() && wreck != null) FollowWreck(now - holdStart); // else the camera stays where it stopped
                    return;
                }
                holdUntil = -1f;
                wreck = null;
            }

            // Nothing on screen: open on the missile nearest its aircraft target, if one is inside the range.
            if (closest == null || closest == shown) { Finish(); return; }
            Take(closest, closestTarget, closestD);
        }

        /// <summary>The aircraft your guns hit since the last frame, if it is still flying.</summary>
        private Aircraft NewGunHit()
        {
            float t = HitNotes.LastHitTime;
            if (t <= lastSeenHit) return null;
            lastSeenHit = t;
            return HitNotes.LastHitUnit is Aircraft a && a != null && !a.disabled && a != owner ? a : null;
        }

        /// <summary>Kill cam: on your line to the target, a little short of it and above, looking at it.</summary>
        private void FollowGun(Aircraft me, Aircraft target, float now)
        {
            if (!Show()) return;
            Vector3 at = target.transform.position;
            Vector3 toTarget = at - me.transform.position;
            float range = toTarget.magnitude;
            Vector3 dir = range > 1f ? toTarget / range : target.transform.forward;
            gunDir = gunDir == Vector3.zero ? dir : Vector3.Slerp(gunDir, dir, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime)).normalized;
            float back = Mathf.Min(GunShort, range * 0.5f);
            Vector3 pos = at - gunDir * back + Vector3.up * GunRise;
            Vector3 look = at - pos;
            Vector3 up = Mathf.Abs(Vector3.Dot(look.normalized, Vector3.up)) < 0.98f ? Vector3.up : cam.transform.up;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look, up));

            shownTarget = target;
            targetName = Label(target);
            Ui.SetText(info, $"GUNS  >  {targetName}\n{Mathf.RoundToInt(range)} m");
            bool recent = now - gunLastHit < 1.5f;
            if (badge.gameObject.activeSelf != recent) badge.gameObject.SetActive(recent);
            if (recent) Ui.SetText(badgeText, HitNotes.HitCount > 1 ? $"HIT  x{HitNotes.HitCount}" : "HIT");
        }

        /// <summary>Put the camera on this missile.</summary>
        private void Take(Missile m, Unit target, float dist)
        {
            if (m != shown) UiPerf.ImpactOpened($"impact cam on {Label(m)} > {Label(target)}");
            shown = m;
            following = true;
            gunTarget = null;
            shownTarget = target;
            targetName = Label(target);
            holdUntil = -1f;
            wreck = null;
            badge.gameObject.SetActive(false);
            Follow(m, dist);
        }

        /// <summary>Close the panel at once and stop rendering (HUD hidden, panel turned off, new aircraft).</summary>
        public void Close()
        {
            Forget();
            wanted = false;
            slide = 0f;
            if (cam != null && cam.enabled) cam.enabled = false;
            if (panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
        }

        /// <summary>Nothing more to show: slide the panel up off the screen (the picture keeps running until it's gone).</summary>
        private void Finish()
        {
            Forget();
            wanted = false;
        }

        private void Forget()
        {
            shown = null;
            following = false;
            shownTarget = null;
            gunTarget = null;
            holdUntil = -1f;
            wreck = null;
        }

        /// <summary>Drop in from above the screen (ease out) and go back up (ease in), from wherever it is now.</summary>
        private void Animate()
        {
            if (!panel.gameObject.activeSelf) return;
            float dt = Time.unscaledDeltaTime;
            slide = wanted ? Mathf.Min(1f, slide + dt / SlideIn) : Mathf.Max(0f, slide - dt / SlideOut);
            float e = wanted ? 1f - (1f - slide) * (1f - slide) * (1f - slide) : slide * slide * (3f - 2f * slide);
            float above = H * Scale + 12f; // fully off the top edge
            panel.anchoredPosition = new Vector2(0f, Mathf.LerpUnclamped(above, Top, e));
            if (!wanted && slide <= 0f)
            {
                if (cam != null && cam.enabled) cam.enabled = false;
                panel.gameObject.SetActive(false);
            }
        }

        // ---- per frame ----

        private void Follow(Missile m, float dist)
        {
            if (!Show()) return;
            Transform t = m.transform;
            Vector3 fwd = t.forward;
            Vector3 up = Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) < 0.98f ? Vector3.up : t.up; // keep the horizon level
            Quaternion rot = Quaternion.LookRotation(fwd, up);
            cam.transform.SetPositionAndRotation(t.position + rot * BehindOffset, rot);

            Ui.SetText(info, $"{Label(m)}  >  {targetName}\n{Mathf.RoundToInt(dist)} m");
        }

        /// <summary>The missile is gone or missed: freeze the camera where it is and keep rendering a moment.</summary>
        private void StartHold()
        {
            // Our missile went off on or next to its target (MissileDetonations), or the target is destroyed / out of
            // action, counts as a hit. Compared by reference: the missile and target may be destroyed objects now.
            object t = shownTarget;
            bool detonatedOnTarget = ReferenceEquals(MissileDetonations.LastMissile, shown) && MissileDetonations.LastWasHit;
            bool hit = t != null && (detonatedOnTarget || shownTarget == null || shownTarget.disabled);
            shown = null;
            following = false;
            StartWreck(hit ? shownTarget : null, hit ? "HIT" : "MISS", gun: false);
        }

        /// <summary>
        /// Hold with a badge. With a unit (alive in Unity's sense), the camera follows it down from where it is now;
        /// without, it stays where it stopped.
        /// </summary>
        private void StartWreck(Unit unit, string text, bool gun)
        {
            holdStart = Time.unscaledTime;
            holdIsGun = gun;
            wreck = null;
            if (unit != null && cam != null)
            {
                wreck = unit;
                Vector3 off = cam.transform.position - wreck.transform.position;
                wreckStartDist = off.magnitude;
                wreckDir = wreckStartDist > 1f ? off / wreckStartDist : -wreck.transform.forward;
            }
            holdUntil = holdStart + (wreck != null ? WreckSeconds : HoldSeconds);
            Ui.SetText(badgeText, text);
            badge.gameObject.SetActive(true);
            Ui.SetText(info, targetName);
        }

        /// <summary>Follow the aircraft that was hit as it falls: same angle as the impact, easing back to <see cref="WreckDistance"/>.</summary>
        private void FollowWreck(float elapsed)
        {
            Vector3 at = wreck.transform.position;
            float dist = Mathf.Lerp(wreckStartDist, WreckDistance, Mathf.SmoothStep(0f, 1f, elapsed / WreckPullBack));
            Vector3 pos = at + wreckDir * dist;
            Vector3 look = at - pos;
            Vector3 up = Mathf.Abs(Vector3.Dot(look.normalized, Vector3.up)) < 0.98f ? Vector3.up : cam.transform.up;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look, up));
        }

        /// <summary>Open the panel with the camera rendering. False if the camera can't be made.</summary>
        private bool Show()
        {
            long te = UiPerf.Mark();
            bool made = cam == null || texture == null;
            if (!Ensure()) { Close(); return false; }
            if (made) { UiPerf.Add("impactCamBuild", te); UiPerf.Note("impact camera built"); }
            wanted = true;
            if (!panel.gameObject.activeSelf)
            {
                slide = 0f;
                panel.anchoredPosition = new Vector2(0f, H * Scale + 12f);
                long ta = UiPerf.Mark();
                panel.gameObject.SetActive(true);
                UiPerf.Add("impactPanelOn", ta);
            }
            if (!cam.enabled) { cam.enabled = true; UiPerf.Note(firstRender ? "impact camera on" : "impact camera on (first time this match)"); firstRender = true; }
            view.texture = texture;
            return true;
        }

        // ---- missiles ----

        /// <summary>Your missiles in flight (owner id = your aircraft).</summary>
        private void Scan(Aircraft ac)
        {
            mine.Clear();
            var me = ac.persistentID;
            foreach (var unit in UnitRegistry.allUnits)
                if (unit is Missile m && m != null && !m.disabled && m.ownerID == me)
                    mine.Add(m);
        }

        private static Unit TargetOf(Missile m)
        {
            Unit t = MissileTarget(m);
            return t != null && !t.disabled ? t : null;
        }

        private static string Label(Unit u)
        {
            string s = u.definition != null && !string.IsNullOrEmpty(u.definition.unitName) ? u.definition.unitName : u.unitName;
            return (string.IsNullOrEmpty(s) ? "MISSILE" : s).ToUpperInvariant();
        }

        // ---- camera ----

        /// <summary>Make the camera and its picture if needed (again after a scene change took the camera).</summary>
        private bool Ensure()
        {
            if (cam != null && texture != null) return true;
            if (buildFailed) return false;
            try
            {
                if (cam != null) Object.Destroy(cam.gameObject);
                if (texture != null) { texture.Release(); Object.Destroy(texture); }

                Rect r = view.rectTransform.rect;
                float aspect = r.height > 1f ? r.width / r.height : (W - 2 * Border) / (H - 2 * Border);
                texture = new RenderTexture(Mathf.RoundToInt(PictureHeight * aspect), PictureHeight, 24) { name = "NOWT.ImpactCam" };
                texture.Create();
                firstRender = false;

                var csm = SceneSingleton<CameraStateManager>.i;
                Camera main = csm != null ? csm.mainCamera : Camera.main;
                cam = new GameObject("NOWT.ImpactCam").AddComponent<Camera>();
                if (main != null) cam.CopyFrom(main);
                // The game's target camera leaves out the cockpit and HUD layers; use its layers when there is one.
                Camera tc = owner != null && owner.targetCam != null ? TargetCamRef(owner.targetCam) : null;
                if (tc != null) cam.cullingMask = tc.cullingMask;
                cam.enabled = false;
                cam.targetTexture = texture;
                cam.nearClipPlane = 0.3f;
                cam.farClipPlane = FarClip;
                cam.fieldOfView = Fov;
                CopyPipelineSettings(main, cam);
                Plugin.Log.LogInfo($"HUD: impact camera ready ({texture.width}x{texture.height}).");
                return true;
            }
            catch (System.Exception e)
            {
                buildFailed = true;
                Plugin.Log.LogWarning($"HUD: impact camera could not be made; it stays off. {e}");
                return false;
            }
        }

        /// <summary>Post-processing, volumes, anti-aliasing and shadows like the main view (URP data, read by name).</summary>
        private static void CopyPipelineSettings(Camera from, Camera to)
        {
            try
            {
                System.Type type = AccessTools.TypeByName("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData");
                if (type == null || from == null) return;
                Component src = from.GetComponent(type);
                if (src == null) return;
                Component dst = to.GetComponent(type) ?? to.gameObject.AddComponent(type);
                foreach (string prop in new[] { "renderPostProcessing", "volumeLayerMask", "antialiasing", "renderShadows" })
                {
                    var p = AccessTools.Property(type, prop);
                    if (p != null && p.CanRead && p.CanWrite) p.SetValue(dst, p.GetValue(src, null), null);
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"HUD: impact camera keeps the default look ({e.Message}).");
            }
        }
    }
}

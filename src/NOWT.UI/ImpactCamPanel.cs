using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static NOWT.ImpactCamMath;

namespace NOWT.UI
{
    /// <summary>
    /// One impact camera panel: a camera of our own rendering into a texture, in a framed box at the top centre.
    /// <see cref="ImpactCams"/> decides what each panel shows and where it sits; a panel shows one of:
    /// <list type="bullet">
    /// <item>a weapon in flight (missile, guided bomb, unguided bomb or rocket): the camera rides just behind it,
    /// looking where its nose points, so the impact is in frame;</item>
    /// <item>the end of that weapon: after a hit the camera follows the unit it hit down (KILL when the game credits
    /// you with it); after an unguided weapon lands it pulls back from the impact point (IMPACT, or KILL if it
    /// killed something there); after a miss it stops where it was (MISS);</item>
    /// <item>the gun kill camera: on your line to a unit your guns are hitting, a little short of it, while the hits
    /// keep coming, and down with it (KILL) if it goes down.</item>
    /// </list>
    /// Approach from PR #6's missile camera (Missile.target read by field ref, a camera rendering into a texture)
    /// and Missile Cam by Talamander (MIT).
    /// </summary>
    internal class ImpactCamPanel
    {
        private const float Border = 6;
        private const float HoldSeconds = 2.5f;      // after a miss: picture keeps running where the camera stopped
        private const float ImpactSeconds = 3f;      // after an unguided weapon lands
        private const float WreckSeconds = 5f;       // after a hit / kill: the camera follows the unit this long
        private const float WreckDistance = 30f;     // ... pulling back to at least this far from it
        private const float ImpactDistance = 70f;    // ... or this far from an impact point
        private const float WreckPullBack = 1.5f;    // ... over this many seconds
        private const float KillReach = 80f;         // a credited kill this close to the impact (past its size) is this weapon's
        private const float MissMargin = 150f;       // a missile this much further than its closest pass ...
        private const float MissNear = 600f;         // ... after passing within this of its target has missed
        private const float LostTargetSeconds = 1.5f; // a missile that lost its target is a miss after this long
        private const int PictureHeight = 360;
        private const float Fov = 50f, FarClip = 20000f;
        private static readonly Vector3 BehindOffset = new Vector3(0f, 1.5f, -12f); // in the missile's level frame
        private const float Ease = 14f;              // per second: how fast a panel moves to its place
        private const float GunLinger = 2.5f;        // kill cam: open this long after your last gun hit
        private const float GunShort = 40f;          // ... camera this far short of the target, on your line to it
        private const float GunRise = 3f;            // ... and this far above that line

        private static readonly AccessTools.FieldRef<Missile, Unit> MissileTarget = AccessTools.FieldRefAccess<Missile, Unit>("target");
        private static readonly AccessTools.FieldRef<TargetCam, Camera> TargetCamRef = AccessTools.FieldRefAccess<TargetCam, Camera>("cam");

        private readonly RectTransform panel;
        private readonly RawImage view;
        private readonly TextMeshProUGUI info, badgeText;
        private readonly RectTransform badge;

        // Weapon in flight.
        private Missile shown;          // the weapon being followed
        private bool following;         // true while following (Unity nulls a destroyed missile, so keep our own flag)
        private bool guided;            // it had a target when the camera took it
        private Unit target;            // its target (last known: kept after the game clears it on detonation)
        private string weaponName = "", targetName = "";
        private Vector3 lastPos;        // where the weapon was last frame (its impact point if no detonation record)
        private float closest;          // closest it has been to its target
        private float lostAt;           // when it lost its target (-1 while it has one)

        // Hold after the weapon is gone.
        private float holdUntil = -1f;  // >= 0 while holding
        private float holdStart;
        private bool holdIsHit;         // a hit or kill (kept on screen at least MinHitShow)
        private Unit focus;             // the unit followed while holding (null: none)
        private bool focusPoint;        // no unit: pull back from the impact point
        private Vector3 impactAt;
        private Vector3 holdDir;        // world direction from what is watched to the camera, kept from the impact
        private float holdStartDist, holdPullTo;
        private readonly System.Collections.Generic.List<Unit> nearby = new System.Collections.Generic.List<Unit>();
        private int kills;
        private bool hasImpact;         // impactAt is set (a weapon went off): credited kills there are its

        // Gun kill camera.
        private Unit gunTarget;         // non-null while the kill cam follows it
        private float gunLastHit = -10f;
        private Vector3 gunDir;         // smoothed direction from you to the target

        // On screen.
        private Vector2 place;          // where the layout wants it (anchored position)
        private float placeScale = SoloScale;
        private bool firstRender;       // the camera has rendered since it was made (telemetry)
        private Camera cam;
        private RenderTexture texture;
        private bool buildFailed;
        private Aircraft owner;

        /// <summary>The panel wants to be on screen (it slides there, or slides away when false).</summary>
        public bool Wanted { get; private set; }

        /// <summary>The weapon this panel follows (null when none).</summary>
        public Missile Weapon => following ? shown : null;

        /// <summary>The weapon followed has no target (an unguided bomb or rocket).</summary>
        public bool WeaponUnguided => following && !guided;

        /// <summary>The unit the gun kill camera is on (null when it isn't).</summary>
        public Unit GunTarget => gunTarget;

        public SlotUse Use =>
            following ? SlotUse.Following :
            gunTarget != null ? SlotUse.Gun :
            holdUntil >= 0f ? (holdIsHit ? SlotUse.HitHold : SlotUse.MissHold) :
            SlotUse.Idle;

        public float HoldAge => holdUntil >= 0f ? Time.unscaledTime - holdStart : 0f;

        public ImpactCamPanel(Transform parent, int index)
        {
            panel = Ui.Place(Ui.Rect("ImpactCam" + index, parent), new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(PanelW, PanelH));
            panel.localScale = Vector3.one * SoloScale;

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

            // Weapon, target and range / time, top left.
            info = Ui.Label(area, "Info", 14, Ui.CText, TextAlignmentOptions.TopLeft, bold: true);
            Ui.Fill(info.rectTransform, 18, 16, 18, 16);

            // HIT / KILL / MISS / IMPACT badge, bottom centre.
            SlantCard b = Ui.Slant(area, "Badge", Ui.Orange, Color.clear, 0f);
            badge = Ui.Place(b.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(130, 32));
            badgeText = Ui.Label(badge, "Text", 18, Ui.CInk, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(badgeText.rectTransform);
            badge.gameObject.SetActive(false);

            panel.gameObject.SetActive(false);
        }

        // ---- what to show (ImpactCams calls these) ----

        /// <summary>Follow this weapon from now on.</summary>
        public void TakeWeapon(Missile m, Unit t)
        {
            UiPerf.ImpactOpened(t != null ? $"impact cam on {Label(m)} > {Label(t)}" : $"impact cam on {Label(m)}");
            Forget();
            shown = m;
            following = true;
            guided = t != null;
            target = t;
            weaponName = Label(m);
            targetName = t != null ? Label(t) : "";
            closest = t != null ? Vector3.Distance(m.transform.position, t.transform.position) : float.MaxValue;
            lostAt = -1f;
            lastPos = m.transform.position;
            badge.gameObject.SetActive(false);
        }

        /// <summary>Your guns hit this unit: open the kill cam on it, or keep it open.</summary>
        public void GunHit(Unit t)
        {
            if (t != gunTarget)
            {
                UiPerf.ImpactOpened($"kill cam on {Label(t)}");
                Forget();
                gunTarget = t;
                gunDir = Vector3.zero;
            }
            gunLastHit = Time.unscaledTime;
        }

        /// <summary>This frame's state and camera.</summary>
        public void Tick(Aircraft me)
        {
            owner = me;
            float now = Time.unscaledTime;

            if (following)
            {
                if (shown == null || shown.disabled) { EndWeapon(); }
                else
                {
                    FollowWeapon(now);
                    return;
                }
            }

            if (gunTarget != null)
            {
                if (!Plugin.Cfg.HudKillCam.Value) gunTarget = null;
                else if (gunTarget.disabled) { Unit t = gunTarget; gunTarget = null; StartHoldOn(t, "KILL", WreckSeconds, hit: true); kills = 1; }
                else if (now - gunLastHit > GunLinger) gunTarget = null;
                else { FollowGun(me, gunTarget, now); return; }
            }

            if (holdUntil >= 0f)
            {
                CheckKills();
                if (now < holdUntil)
                {
                    if (Show()) FollowHold(now - holdStart);
                    return;
                }
                holdUntil = -1f;
                focus = null;
            }

            Wanted = false; // nothing left: slide away (the picture keeps running until it's gone)
        }

        /// <summary>Close at once and stop rendering (HUD hidden, panel turned off, new aircraft).</summary>
        public void Close()
        {
            Forget();
            Wanted = false;
            if (cam != null && cam.enabled) cam.enabled = false;
            if (panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
        }

        /// <summary>Where the layout wants this panel (anchored to the top centre) and at what scale.</summary>
        public void SetPlace(Vector2 pos, float scale)
        {
            place = pos;
            placeScale = scale;
        }

        /// <summary>Ease to its place; when not wanted, slide up off the screen and switch off.</summary>
        public void Animate()
        {
            if (!panel.gameObject.activeSelf) return;
            float k = 1f - Mathf.Exp(-Ease * Time.unscaledDeltaTime);
            float s = Mathf.Lerp(panel.localScale.x, placeScale, k);
            panel.localScale = Vector3.one * s;
            Vector2 to = Wanted ? place : new Vector2(panel.anchoredPosition.x, Above(s));
            Vector2 at = Vector2.Lerp(panel.anchoredPosition, to, k);
            panel.anchoredPosition = at;
            if (!Wanted && at.y >= Above(s) - 2f)
            {
                if (cam != null && cam.enabled) cam.enabled = false;
                panel.gameObject.SetActive(false);
            }
        }

        private static float Above(float scale) => PanelH * scale + 12f; // fully off the top edge

        private void Forget()
        {
            shown = null;
            following = false;
            target = null;
            gunTarget = null;
            holdUntil = -1f;
            focus = null;
            focusPoint = false;
            nearby.Clear();
            kills = 0;
            hasImpact = false;
        }

        // ---- weapon in flight ----

        private void FollowWeapon(float now)
        {
            lastPos = shown.transform.position;
            string line2;
            if (guided)
            {
                Unit t = TargetOf(shown);
                if (t != null)
                {
                    target = t;
                    targetName = Label(t);
                    lostAt = -1f;
                    float d = Vector3.Distance(lastPos, t.transform.position);
                    if (d < closest) closest = d;
                    if (closest < MissNear && d > closest + MissMargin) { StartMiss(); return; } // flew past
                    float tti = TimeToTarget(d, ClosingSpeed(shown, t));
                    line2 = float.IsInfinity(tti) || tti > 99f ? $"{Mathf.RoundToInt(d)} m" : $"{Mathf.RoundToInt(d)} m   {tti:0.0} s";
                }
                else
                {
                    if (lostAt < 0f) lostAt = now;
                    if (now - lostAt > LostTargetSeconds) { StartMiss(); return; }
                    line2 = "LOST";
                }
            }
            else
            {
                float tti = ImpactCams.TimeToImpact(shown, 99f);
                line2 = tti < 99f ? $"IMPACT  {tti:0.0} s" : "";
            }

            if (!Show()) return;
            Transform tr = shown.transform;
            Vector3 fwd = tr.forward;
            Vector3 up = Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) < 0.98f ? Vector3.up : tr.up; // keep the horizon level
            Quaternion rot = Quaternion.LookRotation(fwd, up);
            cam.transform.SetPositionAndRotation(tr.position + rot * BehindOffset, rot);
            Ui.SetText(info, guided ? $"{weaponName}  >  {targetName}\n{line2}" : $"{weaponName}\n{line2}");
        }

        /// <summary>The weapon went off (or vanished): HIT, MISS or IMPACT, and look for kills it made.</summary>
        private void EndWeapon()
        {
            Missile m = shown;
            shown = null;
            following = false;
            bool known = MissileDetonations.TryGet(m, out bool hit, out Vector3 at);
            if (!known) at = lastPos;
            impactAt = at;
            hasImpact = true;
            object t = target; // by reference: the target may be a destroyed object now
            if (guided && !known) hit = t != null && (target == null || target.disabled);
            CollectNearby(at);

            if (guided && hit) StartHoldOn(target, "HIT", WreckSeconds, hit: true);
            else if (guided) StartHoldOn(null, "MISS", HoldSeconds, hit: false);
            else StartHoldAt(at, "IMPACT", ImpactSeconds);
            CheckKills();
        }

        private void StartMiss()
        {
            shown = null;
            following = false;
            nearby.Clear();
            StartHoldOn(null, "MISS", HoldSeconds, hit: false);
        }

        // ---- hold ----

        /// <summary>Hold with a badge, following this unit (if alive in Unity's sense) or staying where the camera stopped.</summary>
        private void StartHoldOn(Unit unit, string text, float seconds, bool hit)
        {
            BeginHold(text, seconds, hit);
            if (unit != null && cam != null) Watch(unit, unit.transform.position, Mathf.Max(WreckDistance, unit.maxRadius * 2.5f));
        }

        /// <summary>Hold with a badge, pulling back from an impact point.</summary>
        private void StartHoldAt(Vector3 at, string text, float seconds)
        {
            BeginHold(text, seconds, hit: false);
            if (cam != null) { focusPoint = true; Watch(null, at, ImpactDistance); }
        }

        private void BeginHold(string text, float seconds, bool hit)
        {
            holdStart = Time.unscaledTime;
            holdUntil = holdStart + seconds;
            holdIsHit = hit;
            focus = null;
            focusPoint = false;
            Ui.SetText(badgeText, text);
            badge.gameObject.SetActive(true);
            Ui.SetText(info, targetName.Length > 0 ? targetName : weaponName);
        }

        private void Watch(Unit unit, Vector3 at, float pullTo)
        {
            focus = unit;
            Vector3 off = cam.transform.position - at;
            holdStartDist = off.magnitude;
            holdDir = holdStartDist > 1f ? off / holdStartDist : (unit != null ? -unit.transform.forward : Vector3.up);
            holdPullTo = pullTo;
        }

        /// <summary>Same angle as at the impact, easing back to the pull-back distance; a miss stays where it stopped.</summary>
        private void FollowHold(float elapsed)
        {
            Vector3 at;
            if (focus != null) at = focus.transform.position;
            else if (focusPoint) at = impactAt;
            else return;
            float dist = Mathf.Lerp(holdStartDist, Mathf.Max(holdPullTo, holdStartDist), Mathf.SmoothStep(0f, 1f, elapsed / WreckPullBack));
            Vector3 pos = at + holdDir * dist;
            Vector3 look = at - pos;
            Vector3 up = Mathf.Abs(Vector3.Dot(look.normalized, Vector3.up)) < 0.98f ? Vector3.up : cam.transform.up;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look, up));
        }

        /// <summary>Units near the impact (and the target) that a kill credited during the hold may be.</summary>
        private void CollectNearby(Vector3 at)
        {
            nearby.Clear();
            kills = 0;
            if (target is object) nearby.Add(target);
            foreach (var u in UnitRegistry.allUnits)
            {
                // Disabled ones too: the impact has usually knocked out its victims before we look.
                if (u == null || u is Missile || u == owner || ReferenceEquals(u, target)) continue;
                if ((u.transform.position - at).sqrMagnitude <= Sq(u.maxRadius + KillReach)) nearby.Add(u);
            }
        }

        /// <summary>The game credited you with a kill on one of the units near the impact: KILL (xN), follow it down.</summary>
        private void CheckKills()
        {
            if (!hasImpact) return;
            int n = 0;
            Unit first = null;
            for (int i = 0; i < KillNotes.Count; i++)
            {
                Unit k = KillNotes.At(i, holdStart - 1f);
                if (k is null) continue;
                bool mine = false;
                foreach (Unit u in nearby)
                    if (ReferenceEquals(u, k)) { mine = true; break; }
                // Not seen near the impact (gone from the registry already): judge by where it is.
                if (!mine && k != null && (k.transform.position - impactAt).sqrMagnitude <= Sq(k.maxRadius + KillReach)) mine = true;
                if (mine) { n++; if (first is null) first = k; }
            }
            if (n <= kills) return;
            bool firstKill = kills == 0;
            kills = n;
            Ui.SetText(badgeText, n > 1 ? $"KILL  x{n}" : "KILL");
            badge.gameObject.SetActive(true);
            if (!firstKill) return;
            holdIsHit = true;
            holdUntil = Mathf.Max(holdUntil, holdStart + WreckSeconds);
            if (focus == null && first != null && cam != null)
            {
                focusPoint = false;
                Watch(first, first.transform.position, Mathf.Max(WreckDistance, first.maxRadius * 2.5f));
                targetName = Label(first);
                Ui.SetText(info, targetName);
            }
        }

        // ---- gun kill camera ----

        /// <summary>On your line to the target, a little short of it and above, looking at it.</summary>
        private void FollowGun(Aircraft me, Unit t, float now)
        {
            if (!Show()) return;
            Vector3 at = t.transform.position;
            Vector3 toTarget = at - me.transform.position;
            float range = toTarget.magnitude;
            Vector3 dir = range > 1f ? toTarget / range : t.transform.forward;
            gunDir = gunDir == Vector3.zero ? dir : Vector3.Slerp(gunDir, dir, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime)).normalized;
            float back = Mathf.Min(Mathf.Max(GunShort, t.maxRadius * 2.5f), range * 0.5f);
            Vector3 pos = at - gunDir * back + Vector3.up * GunRise;
            Vector3 look = at - pos;
            Vector3 up = Mathf.Abs(Vector3.Dot(look.normalized, Vector3.up)) < 0.98f ? Vector3.up : cam.transform.up;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look, up));

            targetName = Label(t);
            Ui.SetText(info, $"GUNS  >  {targetName}\n{Mathf.RoundToInt(range)} m");
            bool recent = now - gunLastHit < 1.5f;
            if (badge.gameObject.activeSelf != recent) badge.gameObject.SetActive(recent);
            if (recent) Ui.SetText(badgeText, HitNotes.HitCount > 1 && ReferenceEquals(HitNotes.LastHitUnit, t) ? $"HIT  x{HitNotes.HitCount}" : "HIT");
        }

        // ---- helpers ----

        internal static Unit TargetOf(Missile m)
        {
            Unit t = MissileTarget(m);
            return t != null && !t.disabled ? t : null;
        }

        /// <summary>How fast the weapon is closing on the target (m/s; negative when opening).</summary>
        internal static float ClosingSpeed(Missile m, Unit t)
        {
            Vector3 toT = t.transform.position - m.transform.position;
            float d = toT.magnitude;
            if (d < 0.1f) return 0f;
            Vector3 vm = m.rb != null ? m.rb.linearVelocity : Vector3.zero;
            Vector3 vt = t.rb != null ? t.rb.linearVelocity : Vector3.zero;
            return Vector3.Dot(vm - vt, toT / d);
        }

        internal static string Label(Unit u)
        {
            if (u == null) return "";
            string s = u.definition != null && !string.IsNullOrEmpty(u.definition.unitName) ? u.definition.unitName : u.unitName;
            return (string.IsNullOrEmpty(s) ? (u is Missile ? "MISSILE" : "TARGET") : s).ToUpperInvariant();
        }

        private static float Sq(float x) => x * x;

        // ---- camera ----

        /// <summary>Open the panel with the camera rendering. False if the camera can't be made.</summary>
        private bool Show()
        {
            long te = UiPerf.Mark();
            bool made = cam == null || texture == null;
            if (!Ensure()) { Close(); return false; }
            if (made) { UiPerf.Add("impactCamBuild", te); UiPerf.Note("impact camera built"); }
            Wanted = true;
            if (!panel.gameObject.activeSelf)
            {
                panel.localScale = Vector3.one * placeScale;
                panel.anchoredPosition = new Vector2(place.x, Above(placeScale));
                long ta = UiPerf.Mark();
                panel.gameObject.SetActive(true);
                UiPerf.Add("impactPanelOn", ta);
            }
            if (!cam.enabled) { cam.enabled = true; UiPerf.Note(firstRender ? "impact camera on" : "impact camera on (first time this match)"); firstRender = true; }
            view.texture = texture;
            return true;
        }

        /// <summary>Make the camera and its picture if needed (again after a scene change took the camera).</summary>
        private bool Ensure()
        {
            if (cam != null && texture != null) return true;
            if (buildFailed) return false;
            try
            {
                if (cam != null) Object.Destroy(cam.gameObject);
                if (texture != null) { texture.Release(); Object.Destroy(texture); }

                float aspect = (PanelW - 2 * Border) / (PanelH - 2 * Border);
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

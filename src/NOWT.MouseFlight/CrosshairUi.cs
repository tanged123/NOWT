using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Mouse-aim crosshair (design canvas: "C · crosshair (white)"), drawn in the HUD ink (style B green):
    /// • Aim ring: plain ring ("Aim Ring Diameter", default 50px), 3px line, faint dark halo, no dot. Fixed at screen centre
    ///   (also in free look: it marks where the camera looks, which is where the game picks lock targets).
    /// • Nose marker (Style C, design canvas "C · Crosshair + nose marker"): a thin white ring a little
    ///   smaller than the aim ring (0.78x its radius, 2.5px line, faint dark outline) with a 5px dot in it.
    ///   It marks the nose 2 km out, or with the chase-view gun pip up (NOWT-UI), the gun line at the target's range.
    /// • Lead dashes: three short arcs, curved like the ring, on the line from the ring towards the
    ///   nose. They start at a mask circle of twice the ring's radius and fill outward, nearest
    ///   first, as the nose moves out: a dash shows once it fits before the nose marker. Their
    ///   spacing grows with the distance.
    /// • "Crosshair Scale" (default 0.55) scales all of it; the sizes below are before scaling.
    /// • Flight path marker ("Show Flight Path Marker"): a green circle with wings and a tail where the
    ///   aircraft is actually going (its velocity), kept level with the horizon. It works in the chase view
    ///   too, so you can see where the jet is heading while you look elsewhere, for notching a missile.
    /// • An X around the ring (HUD ink, like the rest) = the selected missile has a target but can't be fired yet.
    /// • Hit markers: spikes around the ring for gun hits (HitMarkers).
    /// Sizes are in 1920x1080 reference pixels.
    /// Anti-aliasing: every shape is a baked sprite (NOWT-Core's SpriteBaker), re-baked when the
    /// resolution or the crosshair scale changes, so the edge stays one pixel soft at any size.
    /// Part of NOWT-MouseFlight; it reads the helicopter W and the can't-fire state from NOWT-UI through
    /// Bridge when that is installed.
    /// </summary>
    internal class CrosshairUi
    {
        /// <summary>True while the nose marker is on screen (last frame).</summary>
        public static bool NoseShown { get; private set; }

        // Sizes from the design canvas.
        private const float RingLine = 3f;
        private const float DotSize = 5f;
        private const float NoseRingPerR = 0.78f, NoseLine = 2.5f; // nose ring radius as a share of the aim ring's
        private float noseReach;                                   // nose marker's outer edge, from its centre
        private const float TrailLen = 16f, TrailW = 4f;
        private const float MaskScale = 2f;    // mask radius = 2x the ring radius
        private const float MaskSoft = 4f;     // a dash fades in over this many px as it leaves the mask
        private const float MinSpacing = 10f, SpacingPerPx = 0.12f, MaxSpacing = 110f;

        private readonly RectTransform root, aim, nose, trail, cue;
        private readonly CanvasGroup trailGroup;
        private readonly Image[] arcs = new Image[3];
        private readonly int[] arcKey = { -1, -1, -1 };
        private readonly Image[] arms = new Image[4];
        private readonly RectTransform[] armRects = new RectTransform[4];
        private readonly Image noseRing;
        private readonly Image dot;
        private readonly Image ring;
        private readonly HitMarkers hitMarkers;
        /// <summary>Screen pixels per reference pixel the sprites were baked for.</summary>
        private static float aaPx = 1f;
        private float bakedPx = -1f;
        private float ringR = -1f;
        private const float ArmLen = 26f;
        // Flight path marker, reference px before "Crosshair Scale": circle radius and line, wing tip, tail tip.
        private const float FpmR = 11f, FpmLine = 3f, FpmWing = 27f, FpmTail = 22f;
        private const float FpmMinSpeed = 10f; // m/s; below this the velocity has no useful direction (as the game's own marker)
        private readonly RectTransform fpm;
        private readonly Image fpmImage;

        public CrosshairUi(Transform parent)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f);
            // Everything sits in one container at screen centre, scaled by "Crosshair Scale".
            root = Ui.Place(Ui.Rect("Crosshair", parent), mid, mid, Vector2.zero, Vector2.zero);
            parent = root;

            // No-shoot cue: an X just outside the ring while the selected missile can't be fired.
            cue = Ui.Place(Ui.Rect("ShootCue", parent), mid, mid, Vector2.zero, Vector2.zero);
            for (int i = 0; i < 4; i++)
            {
                RectTransform arm = Ui.Place(Ui.Rect("Arm" + i, cue), mid, new Vector2(0, 0.5f), Vector2.zero, new Vector2(ArmLen, 4));
                arm.localRotation = Quaternion.Euler(0, 0, 45f + 90f * i);
                arms[i] = Ui.Image(arm, "Bar", Ui.HudInk);
                armRects[i] = arm;
            }
            cue.gameObject.SetActive(false);

            // Aim ring (sprite baked in SetRingSize, again whenever the setting changes).
            aim = Ui.Place(Ui.Rect("Aim", parent), mid, mid, Vector2.zero, Vector2.zero);
            ring = Ui.Image(aim, "Ring", Ui.HudInk);
            Ui.Fill(ring.rectTransform);
            hitMarkers = new HitMarkers(aim); // hides with the ring

            // Lead dashes: a container at the ring centre, turned to face the nose; arcs along its +x axis.
            trail = Ui.Place(Ui.Rect("LeadDashes", parent), mid, mid, Vector2.zero, Vector2.zero);
            trailGroup = trail.gameObject.AddComponent<CanvasGroup>();
            trailGroup.alpha = 1f;
            trailGroup.interactable = trailGroup.blocksRaycasts = false;
            for (int i = 0; i < 3; i++)
            {
                arcs[i] = Ui.Image(trail, "Arc" + i, Ui.HudInk);
                Ui.Place(arcs[i].rectTransform, mid, mid, Vector2.zero, Vector2.zero);
            }
            trail.gameObject.SetActive(false);

            // Flight path marker, under the nose marker and aim ring (sprite baked in Rebake).
            fpm = Ui.Place(Ui.Rect("FlightPath", parent), mid, mid, Vector2.zero, Vector2.zero);
            fpmImage = Ui.Image(fpm, "Marker", Ui.HudInk);
            Ui.Fill(fpmImage.rectTransform);
            fpm.SetAsFirstSibling();
            fpm.gameObject.SetActive(false);

            // Nose marker: thin ring (sized with the aim ring in SetRingSize) + centre dot.
            nose = Ui.Place(Ui.Rect("Nose", parent), mid, mid, Vector2.zero, Vector2.zero);
            noseRing = Ui.Image(nose, "NoseRing", Ui.HudInk);
            Ui.Fill(noseRing.rectTransform);
            dot = Ui.Image(nose, "Dot", Ui.HudInk);
            float dotBox = DotSize + 4f;
            Ui.Place(dot.rectTransform, mid, mid, Vector2.zero, new Vector2(dotBox, dotBox));
            Rebake(SpriteBaker.ScreenPxPerRef(Mathf.Clamp(Plugin.Cfg.CrosshairScale.Value, 0.1f, 3f)));
        }

        /// <summary>Bake every sprite for this many screen pixels per reference pixel.</summary>
        private void Rebake(float px)
        {
            bakedPx = aaPx = px;
            foreach (var c in arcCache.Values) SpriteBaker.Free(c.Item1);
            arcCache.Clear();
            SpriteBaker.Free(dot.sprite); SpriteBaker.Free(arms[0].sprite);
            for (int i = 0; i < 3; i++) { arcKey[i] = -1; arcs[i].sprite = null; }

            float dotBox = DotSize + 4f;
            dot.sprite = SpriteBaker.Bake(aaPx, -dotBox / 2, -dotBox / 2, dotBox, dotBox, (x, y) => Mathf.Sqrt(x * x + y * y) - DotSize / 2f, 1f, 1f, 0.7f);

            // Cue arm: a 26x4 bar with slightly rounded ends and a faint dark outline.
            const float pad = 2f;
            Sprite bar = SpriteBaker.Bake(aaPx, -ArmLen / 2 - pad, -2f - pad, ArmLen + 2 * pad, 4f + 2 * pad, (x, y) =>
            {
                float qx = Mathf.Abs(x) - (ArmLen / 2f - 1f), qy = Mathf.Abs(y) - 1f;
                float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
                return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - 1f;
            }, 1f, 1f, 0.6f);
            foreach (Image a in arms) a.sprite = bar;

            // Flight path marker: ring plus two wings and a tail, all one line width, with a dark outline.
            SpriteBaker.Free(fpmImage.sprite);
            float fb = (FpmWing + FpmLine / 2f + 3f) * 2f;
            fpm.sizeDelta = new Vector2(fb, fb);
            fpmImage.sprite = SpriteBaker.Bake(aaPx, -fb / 2, -fb / 2, fb, fb, (x, y) =>
            {
                float ring = Mathf.Abs(Mathf.Sqrt(x * x + y * y) - FpmR);
                float wing = Segment(x, y, FpmR, 0f, FpmWing, 0f);
                wing = Mathf.Min(wing, Segment(x, y, -FpmR, 0f, -FpmWing, 0f));
                float tail = Segment(x, y, 0f, FpmR, 0f, FpmTail);
                return Mathf.Min(ring, Mathf.Min(wing, tail)) - FpmLine / 2f;
            }, 1f, 1f, 0.6f);

            SetRingSize(Mathf.Clamp(Plugin.Cfg.AimRingSize.Value, 20f, 300f) / 2f);
        }

        private void SetRingSize(float r)
        {
            ringR = r;
            SpriteBaker.Free(ring.sprite);
            float box = (r + RingLine / 2f + 3f) * 2f;
            aim.sizeDelta = new Vector2(box, box);
            ring.sprite = SpriteBaker.Bake(aaPx, -box / 2, -box / 2, box, box,
                (x, y) => Mathf.Abs(Mathf.Sqrt(x * x + y * y) - r) - RingLine / 2f, 0.9f, 1f, 0.27f);
            hitMarkers.Layout(aaPx, r, RingLine);

            // Nose ring follows the aim ring's size.
            float nr = r * NoseRingPerR;
            noseReach = nr + NoseLine / 2f;
            SpriteBaker.Free(noseRing.sprite);
            float nbox = (noseReach + 3f) * 2f;
            nose.sizeDelta = new Vector2(nbox, nbox);
            noseRing.sprite = SpriteBaker.Bake(aaPx, -nbox / 2, -nbox / 2, nbox, nbox,
                (x, y) => Mathf.Abs(Mathf.Sqrt(x * x + y * y) - nr) - NoseLine / 2f, 1f, 0.75f, 0.6f);
            float armStart = r + RingLine + 4f;
            for (int i = 0; i < 4; i++)
            {
                armRects[i].sizeDelta = new Vector2(armStart + ArmLen, 4);
                Ui.Fill(arms[i].rectTransform, armStart - 2f, -2f, -2f, -2f); // the sprite's 2px padding
            }
        }

        public void Update(Aircraft ac)
        {
            float scale = Mathf.Clamp(Plugin.Cfg.CrosshairScale.Value, 0.1f, 3f);
            if (root.localScale.x != scale) root.localScale = new Vector3(scale, scale, 1f);
            float px = SpriteBaker.ScreenPxPerRef(scale);
            if (Mathf.Abs(px - bakedPx) > bakedPx * 0.05f) Rebake(px); // resolution or scale changed
            float wantR = Mathf.Clamp(Plugin.Cfg.AimRingSize.Value, 20f, 300f) / 2f;
            if (!Mathf.Approximately(wantR, ringR)) SetRingSize(wantR);

            var csm = SceneSingleton<CameraStateManager>.i;
            Camera cam = csm != null ? csm.mainCamera : null;
            bool live = MouseAim.IsLive && MouseAim.Aircraft == ac && cam != null && !Cursor.visible;

            bool showAim = live && Plugin.Cfg.ShowAimReticle.Value;
            SetActive(aim, showAim);
            SetActive(cue, showAim && Bridge.CantFire());
            hitMarkers.Update(showAim);

            Transform t = ac.cockpit.transform;
            Vector2 n = default;
            // The nose 2 km out; while the chase-view gun pip shows, the gun's axis at the target's range instead
            // (NOWT-UI's GunPip), so the marker and the pip line up exactly despite the chase camera's offset.
            Vector3 nosePoint = Bridge.GunBoresight() ?? t.position + t.forward * 2000f;
            bool onScreen = live && HudCanvas.WorldToCanvas(cam, nosePoint, out n);
            n /= scale; // into the container's unscaled units
            bool showNose = onScreen && Plugin.Cfg.ShowNoseMarker.Value && !Bridge.HeliNoseShown(); // heli: the W marks the nose
            if (showNose) nose.anchoredPosition = n;
            SetActive(nose, showNose);
            NoseShown = showNose;

            UpdateFlightPath(ac, cam, live, scale);

            // Lead dashes.
            float dist = n.magnitude;
            bool trailOn = onScreen && showAim && Plugin.Cfg.ShowLeadDashes.Value;
            SetActive(trail, trailOn);
            if (!trailOn) return;
            if (dist > 0.01f) trail.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(n.y, n.x) * Mathf.Rad2Deg);

            // Three dashes from the mask edge outward, nearest first. Each shows once it fits before the
            // nose marker, so they come in one by one from the crosshair out (and leave in reverse).
            // Spacing grows with the distance (about 36px apart with the nose 270px out).
            float maskR = ringR * MaskScale;
            float spacing = Mathf.Clamp(MinSpacing + (dist - maskR) * SpacingPerPx, MinSpacing, MaxSpacing);
            // Where the nose symbol begins: the nose marker's ring, or in a heli the W and its side bars
            // (heli HUD sizes are unscaled reference px; this container is scaled by "Crosshair Scale").
            float reach = Bridge.HeliNoseShown() && dist > 0.01f ? Bridge.HeliNoseReach(-n / dist) / scale : noseReach;
            float room = dist - reach - 2f;
            for (int i = 0; i < 3; i++)
            {
                float r = maskR + TrailW / 2f + spacing * i;
                float a = Mathf.Clamp01((room - (r + TrailW / 2f)) / MaskSoft);
                var c = arcs[i].color;
                if (c.a != a) { c.a = a; arcs[i].color = c; }
                if (a <= 0f) continue;
                int key = Mathf.RoundToInt(r / 2f); // arcs baked per 2px of radius
                if (arcKey[i] != key)
                {
                    arcKey[i] = key;
                    ArcSprite(key * 2f, out Sprite sp, out Rect box);
                    arcs[i].sprite = sp;
                    arcs[i].rectTransform.sizeDelta = box.size;
                    arcs[i].rectTransform.anchoredPosition = box.center;
                }
            }
        }

        /// <summary>
        /// Puts the flight path marker where the aircraft's velocity points: a point far along it, so in the
        /// chase view the camera's offset makes no visible difference. Hidden when slower than
        /// <see cref="FpmMinSpeed"/> or when the velocity points behind the camera.
        /// </summary>
        private void UpdateFlightPath(Aircraft ac, Camera cam, bool live, float scale)
        {
            Rigidbody rb = ac.cockpit.rb;
            bool on = live && Plugin.Cfg.ShowFlightPathMarker.Value && rb != null && rb.velocity.sqrMagnitude > FpmMinSpeed * FpmMinSpeed;
            Vector2 p = default;
            if (on) on = HudCanvas.WorldToCanvas(cam, ac.cockpit.transform.position + rb.velocity.normalized * 4000f, out p);
            SetActive(fpm, on);
            if (!on) return;
            fpm.anchoredPosition = p / scale;
            // Level with the horizon: undo the camera's roll.
            fpm.localEulerAngles = new Vector3(0, 0, -cam.transform.eulerAngles.z);
        }

        /// <summary>Distance from (x, y) to the segment (ax, ay)-(bx, by).</summary>
        private static float Segment(float x, float y, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            float t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy));
            float ex = x - (ax + t * dx), ey = y - (ay + t * dy);
            return Mathf.Sqrt(ex * ex + ey * ey);
        }

        private static void SetActive(RectTransform rt, bool on)
        {
            if (rt.gameObject.activeSelf != on) rt.gameObject.SetActive(on);
        }

        // --- baked sprites ---

        private static readonly Dictionary<float, (Sprite, Rect)> arcCache = new Dictionary<float, (Sprite, Rect)>();

        /// <summary>A 22x5 rounded arc of radius r around the origin, centred on the +x axis, with a dark outline.</summary>
        private static void ArcSprite(float r, out Sprite sprite, out Rect box)
        {
            if (arcCache.TryGetValue(r, out var c) && c.Item1 != null) { sprite = c.Item1; box = c.Item2; return; }
            float half = Mathf.Max(0.001f, (TrailLen - TrailW) / 2f / r);
            float pad = TrailW / 2f + 2f;
            float x0 = r * Mathf.Cos(half) - pad, x1 = r + pad, y1 = r * Mathf.Sin(half) + pad;
            box = new Rect(x0, -y1, x1 - x0, 2f * y1);
            Vector2 endA = new Vector2(r * Mathf.Cos(half), r * Mathf.Sin(half));
            Vector2 endB = new Vector2(endA.x, -endA.y);
            sprite = SpriteBaker.Bake(aaPx, box.xMin, box.yMin, box.width, box.height, (x, y) =>
            {
                float a = Mathf.Atan2(y, x);
                if (Mathf.Abs(a) <= half) return Mathf.Abs(Mathf.Sqrt(x * x + y * y) - r) - TrailW / 2f;
                Vector2 e = a > 0 ? endA : endB;
                return Vector2.Distance(new Vector2(x, y), e) - TrailW / 2f;
            }, 1f, 1f, 0.7f);
            arcCache[r] = (sprite, box);
        }
    }
}

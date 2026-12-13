using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Helicopter HUD (design canvas "Full Hud Heli"), shown instead of the jet symbols while you fly a
    /// helicopter:
    /// • Centre: a W at the nose (where the heli points) that rolls with the heli against the horizon,
    ///   with two flat bars either side that stay level. Replaces the nose marker and lead dashes; the
    ///   aim ring (where you steer) stays.
    /// • Gun sight: a 30px square with a short tick through the middle of each side, where the gun
    ///   points: one per turret (the game's turret crosshairs, faded out here) or the fixed gun's
    ///   boresight. Amber while a turret is on target and loaded, dim while it reloads.
    /// • Altimeter, left of the crosshair (mirror of the missile range bar): a ladder that scrolls with
    ///   height above the ground (long tick every 50 ft / 25 m, short every 10 ft / 5 m), the height on a
    ///   card right of it, and a climb-rate triangle on the left with its value (ft/min or m/s, the
    ///   game's unit setting). The triangle and value turn orange sinking faster than 1000 ft/min.
    /// • Game parts faded out while it shows: turret crosshairs, the fixed-gun sight's lead line and
    ///   SHOOT / OUT OF RANGE hints, and the hover drift indicator (green line + tip at the nose).
    /// • Other aircraft flying a turret weapon (the Cricket's gun pod, ...) get the gun sight only, in
    ///   place of the game's turret crosshairs and SHOOT hint.
    /// Sizes are 1920x1080 reference pixels; shapes are baked with one-pixel soft edges (SpriteBaker).
    /// </summary>
    internal class HeliHud
    {
        /// <summary>True while the heli HUD shows (read by the crosshair and flight data this frame).</summary>
        public static bool Active { get; private set; }

        public static bool IsHeli(Aircraft ac) => ac != null && ac.GetControlsFilter() is HeloControlsFilter;

        private static readonly AccessTools.FieldRef<CombatHUD, HUDWeaponState> WeaponStateRef =
            AccessTools.FieldRefAccess<CombatHUD, HUDWeaponState>("weaponState");
        private static readonly AccessTools.FieldRef<HUDTurretState, HUDTurretCrosshair[]> CrosshairsRef =
            AccessTools.FieldRefAccess<HUDTurretState, HUDTurretCrosshair[]>("crosshairs");
        private static readonly AccessTools.FieldRef<HUDTurretCrosshair, Image> XhairRef =
            AccessTools.FieldRefAccess<HUDTurretCrosshair, Image>("crosshair");
        private static readonly AccessTools.FieldRef<HUDTurretCrosshair, Image> CircleRef =
            AccessTools.FieldRefAccess<HUDTurretCrosshair, Image>("circle");
        private static readonly AccessTools.FieldRef<HUDTurretCrosshair, Image> ReadyRef =
            AccessTools.FieldRefAccess<HUDTurretCrosshair, Image>("readinessCircle");
        private static readonly AccessTools.FieldRef<HUDBoresightState, Image> BoreLineRef =
            AccessTools.FieldRefAccess<HUDBoresightState, Image>("line");
        private static readonly AccessTools.FieldRef<HUDBoresightState, TextMeshProUGUI> BoreHintRef =
            AccessTools.FieldRefAccess<HUDBoresightState, TextMeshProUGUI>("hint");
        private static readonly AccessTools.FieldRef<HUDTurretState, TextMeshProUGUI> TurretHintRef =
            AccessTools.FieldRefAccess<HUDTurretState, TextMeshProUGUI>("hint");
        private static readonly AccessTools.FieldRef<HUDBoresightState, Vector3> GunDirRef =
            AccessTools.FieldRefAccess<HUDBoresightState, Vector3>("gunDirectionRelative");

        // Design sizes.
        private const float WHalf = 28f, WDepth = 18f, WLine = 2f;       // W: 56 wide, points 18 down
        private const float BarGap = 14f, BarLen = 28f;                  // level bars beside it
        private const float BoxSize = 30f, BoxTick = 7.5f, BoxLine = 2.5f;
        private const float TriHalf = 7f, TriLine = 2.5f;
        private const float AltX = -617f, AltY = 126f;                   // altimeter top-left from screen centre (design: left 343, top 414)
        private const float LadderTop = 40f, LadderH = 260f, Mid = 130f, PxPerStep = 13f;
        private static readonly Color Shadow = new Color(0.04f, 0.05f, 0.06f, 0.45f);
        private static readonly Color DimBox = new Color(0.72f, 0.76f, 0.8f, 0.55f);

        private readonly RectTransform root, nose, wPivot, altRoot, ladder, triRt, altCard;
        private readonly Image wImg, barsImg, triImg;
        private readonly TextMeshProUGUI altText, vsText;
        private readonly List<Image> boxes = new List<Image>();
        private readonly List<RectTransform> ticks = new List<RectTransform>();
        private readonly HashSet<CanvasGroup> hiddenGame = new HashSet<CanvasGroup>();
        private readonly List<CanvasGroup> stale = new List<CanvasGroup>();
        private Sprite wSprite, barsSprite, boxSprite, triSprite;
        private float bakedPx = -1f;
        private Aircraft hoverFor;
        private HoverIndicator[] hover = new HoverIndicator[0];
        private readonly HashSet<CanvasGroup> hoverHidden = new HashSet<CanvasGroup>();

        public HeliHud(Transform parent)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f), tl = new Vector2(0, 1);
            root = Ui.Fill(Ui.Rect("HeliHud", parent));
            root.SetAsFirstSibling(); // under the cards and the crosshair

            // Centre: level bars, and the W in a container that rolls around the nose point.
            nose = Ui.Place(Ui.Rect("Nose", root), mid, mid, Vector2.zero, Vector2.zero);
            barsImg = Ui.Image(nose, "Bars", Color.white);
            wPivot = Ui.Place(Ui.Rect("W", nose), mid, mid, Vector2.zero, Vector2.zero);
            wImg = Ui.Image(wPivot, "Shape", Color.white);

            // Altimeter.
            altRoot = Ui.Place(Ui.Rect("Altimeter", root), mid, tl, new Vector2(AltX, AltY), new Vector2(220, 320));
            Image stem = Ui.Image(altRoot, "StemShadow", Shadow);
            Ui.Place(stem.rectTransform, tl, tl, new Vector2(108, -(LadderTop - 1)), new Vector2(4, LadderH + 2));
            Ui.Fill(Ui.Image(stem.rectTransform, "Stem", Ui.CText).rectTransform, 1, 1, 1, 1);

            ladder = Ui.Place(Ui.Rect("Ladder", altRoot), tl, tl, new Vector2(111, -LadderTop), new Vector2(40, LadderH));
            var mask = ladder.gameObject.AddComponent<RectMask2D>();
            mask.softness = new Vector2Int(0, 57); // fades out at the top and bottom
            for (int i = 0; i < 26; i++)
            {
                Image sh = Ui.Image(ladder, "Tick" + i, Shadow);
                Ui.Fill(Ui.Image(sh.rectTransform, "Line", Ui.CText).rectTransform, 0, 1, 1, 1);
                ticks.Add(Ui.Place(sh.rectTransform, tl, new Vector2(0, 0.5f), Vector2.zero, new Vector2(15, 4)));
            }

            // Height card: dark, white left edge, right of the ladder at its centre.
            Image card = Ui.Image(altRoot, "AltCard", Color.clear);
            altCard = Ui.Place(card.rectTransform, tl, new Vector2(0, 0.5f), new Vector2(152, -(LadderTop + Mid)), new Vector2(64, 26));
            Image edge = Ui.Image(altCard, "Edge", Ui.CText);
            Ui.Place(edge.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(2, 26));
            altText = Ui.Label(altCard, "Value", 17, Ui.CText, TextAlignmentOptions.MidlineLeft, bold: true);
            altText.overflowMode = TextOverflowModes.Overflow;
            altText.richText = true;
            Ui.Fill(altText.rectTransform, 8, 0, 4, 1);

            // Climb rate: outlined triangle left of the ladder pointing at it, value to its left.
            triImg = Ui.Image(altRoot, "ClimbTriangle", Color.white);
            triRt = Ui.Place(triImg.rectTransform, tl, mid, new Vector2(97, -(LadderTop + Mid)), Vector2.zero);
            // Thin soft outline + drop shadow, like the kill feed: Label's outline:true (0.3) blobs small bold text.
            vsText = Ui.Label(altRoot, "ClimbRate", 15, Ui.CText, TextAlignmentOptions.MidlineRight, bold: true);
            vsText.overflowMode = TextOverflowModes.Overflow;
            vsText.richText = true;
            Ui.Outline(vsText, 0.15f);
            Ui.Smooth(vsText);
            Ui.DropShadow(vsText);
            Ui.Place(vsText.rectTransform, tl, new Vector2(1, 0.5f), new Vector2(84, -(LadderTop + Mid)), new Vector2(120, 20));

            root.gameObject.SetActive(false);
        }

        /// <summary>
        /// How far the centre symbol (W + level bars) reaches from the nose point along dir (a unit vector,
        /// y up), in reference px, so the crosshair's lead dashes stop short of it. The bars reach far
        /// sideways; the W dips down below the nose point and barely rises above it.
        /// </summary>
        internal static float ReachToward(Vector2 dir)
        {
            float x = WHalf + BarGap + BarLen + WLine + 2f;
            float y = dir.y < 0f ? WDepth + WLine + 2f : WLine + 3f;
            float tx = Mathf.Abs(dir.x) > 1e-4f ? x / Mathf.Abs(dir.x) : float.MaxValue;
            float ty = Mathf.Abs(dir.y) > 1e-4f ? y / Mathf.Abs(dir.y) : float.MaxValue;
            return Mathf.Min(tx, ty);
        }

        /// <summary>Called first in HudRoot's frame, so the crosshair and flight data see Active.</summary>
        public void Update(Aircraft ac)
        {
            UpdateHover(ac);
            Active = Plugin.Cfg.HudHeli.Value && IsHeli(ac);
            // Not a heli: still the gun sight while a turret weapon is selected.
            bool sightOnly = !Active && Plugin.Cfg.HudHeli.Value && ac != null && CurrentState() is HUDTurretState;
            if (!Active && !sightOnly) { Hide(); return; }
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            if (altRoot.gameObject.activeSelf != Active) altRoot.gameObject.SetActive(Active);

            float px = SpriteBaker.ScreenPxPerRef(1f);
            if (Mathf.Abs(px - bakedPx) > bakedPx * 0.05f) Bake(px); // resolution changed

            Camera cam = SceneSingleton<CameraStateManager>.i?.mainCamera;
            bool look = cam != null && !Cursor.visible;
            stale.Clear();
            stale.AddRange(hiddenGame);
            if (Active)
            {
                UpdateCentre(ac, cam, look);
                UpdateAltimeter(ac);
            }
            else if (nose.gameObject.activeSelf) nose.gameObject.SetActive(false);
            UpdateGun(ac, cam, look);
            foreach (CanvasGroup g in stale) // no longer there to hide (weapon switch): give it back
            {
                if (g != null) g.alpha = 1f;
                hiddenGame.Remove(g);
            }
        }

        /// <summary>
        /// The game's hover drift indicator (a green line from the nose: helicopters and VTOL jets such as
        /// the VTOL trainer), hidden in every aircraft while the new HUD shows; found once per aircraft.
        /// </summary>
        private void UpdateHover(Aircraft ac)
        {
            if (hoverFor != ac)
            {
                ShowHover();
                hoverFor = ac;
                hover = UnityEngine.Object.FindObjectsOfType<HoverIndicator>(true);
            }
            foreach (HoverIndicator h in hover)
            {
                if (h == null) continue;
                CanvasGroup g = h.GetComponent<CanvasGroup>() ?? h.gameObject.AddComponent<CanvasGroup>();
                if (g.alpha != 0f) g.alpha = 0f;
                hoverHidden.Add(g);
            }
        }

        private void ShowHover()
        {
            foreach (CanvasGroup g in hoverHidden)
                if (g != null) g.alpha = 1f;
            hoverHidden.Clear();
        }

        /// <summary>The new HUD is off: give the game's hover indicator back too.</summary>
        public void HideAll()
        {
            Hide();
            ShowHover();
            hoverFor = null;
        }

        public void Hide()
        {
            Active = false;
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
            foreach (CanvasGroup g in hiddenGame)
                if (g != null) g.alpha = 1f;
            hiddenGame.Clear();
            // hoverFor is kept: Hide runs every frame in a jet, and forgetting it re-ran UpdateHover's
            // whole-scene FindObjectsOfType each frame (5-28 ms). HideAll forgets it with the HUD.
        }

        // --- centre ---

        private void UpdateCentre(Aircraft ac, Camera cam, bool look)
        {
            Transform t = ac.cockpit != null ? ac.cockpit.transform : ac.transform;
            Vector2 p = default;
            bool on = look && HudRoot.WorldToCanvas(cam, t.position + t.forward * 2000f, out p);
            if (nose.gameObject.activeSelf != on) nose.gameObject.SetActive(on);
            if (!on) return;
            nose.anchoredPosition = p;
            // Roll as seen on screen: the angle of the heli's right wing in the camera's view.
            Vector3 r = t.right;
            float roll = Mathf.Atan2(Vector3.Dot(r, cam.transform.up), Vector3.Dot(r, cam.transform.right)) * Mathf.Rad2Deg;
            wPivot.localRotation = Quaternion.Euler(0, 0, roll);
        }

        // --- gun sight ---

        private void UpdateGun(Aircraft ac, Camera cam, bool look)
        {
            int n = 0;
            HUDWeaponState state = CurrentState();

            if (state is HUDTurretState turret)
            {
                FadeGame(TurretHintRef(turret)); // "SHOOT" / "OUT OF RANGE"
                HUDTurretCrosshair[] xs = CrosshairsRef(turret);
                if (xs != null)
                    foreach (HUDTurretCrosshair x in xs)
                    {
                        if (x == null) continue;
                        FadeGame(x);
                        Image cross = XhairRef(x);
                        if (!look || cross == null || !cross.enabled) continue; // turret aiming behind the camera
                        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(HudRoot.CanvasRect, x.transform.position, null, out Vector2 p)) continue;
                        Image ready = ReadyRef(x), circle = CircleRef(x);
                        Color c = ready != null && ready.enabled ? DimBox : circle != null && circle.enabled ? Ui.Amber : Color.white;
                        PlaceBox(n++, p, c);
                    }
            }
            else if (Active && state is HUDBoresightState bore) // jets keep their own gun sight
            {
                FadeGame(BoreLineRef(bore)); // green line from the lead pip
                FadeGame(BoreHintRef(bore)); // "SHOOT" / "OUT OF RANGE"
                Vector3 dir = ac.transform.TransformDirection(GunDirRef(bore));
                if (look && HudRoot.WorldToCanvas(cam, ac.transform.position + dir * 3000f, out Vector2 p))
                    PlaceBox(n++, p, Color.white);
            }

            for (int i = n; i < boxes.Count; i++)
                if (boxes[i].gameObject.activeSelf) boxes[i].gameObject.SetActive(false);
        }

        private static HUDWeaponState CurrentState()
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            return hud != null ? WeaponStateRef(hud) : null;
        }

        /// <summary>Fade a game HUD part out (a CanvasGroup, since the game toggles its own enabled); restored by Hide.</summary>
        private void FadeGame(Component c)
        {
            if (c == null) return;
            CanvasGroup g = c.GetComponent<CanvasGroup>() ?? c.gameObject.AddComponent<CanvasGroup>();
            if (g.alpha != 0f) g.alpha = 0f;
            hiddenGame.Add(g);
            stale.Remove(g);
        }

        private void PlaceBox(int i, Vector2 p, Color c)
        {
            if (i >= boxes.Count)
            {
                Image img = Ui.Image(root, "GunSight" + i, Color.white);
                img.sprite = boxSprite;
                Size(img, boxSprite);
                boxes.Add(img);
            }
            Image b = boxes[i];
            if (!b.gameObject.activeSelf) b.gameObject.SetActive(true);
            b.rectTransform.anchoredPosition = p;
            if (b.color != c) b.color = c;
        }

        // --- altimeter ---

        private void UpdateAltimeter(Aircraft ac)
        {
            bool metric = PlayerSettings.unitSystem == PlayerSettings.UnitSystem.Metric;
            float altM = Mathf.Max(ac.radarAlt, 0f);
            float vsMs = ac.cockpit != null && ac.cockpit.rb != null ? ac.cockpit.rb.velocity.y : 0f;
            float alt = metric ? altM : altM * 3.28084f;
            float vs = metric ? vsMs : vsMs * 196.850f; // ft/min
            float step = metric ? 5f : 10f, major = step * 5f;

            // Ladder: the current height at its centre, ticks every step scrolling past.
            float span = Mid / PxPerStep * step;
            float v = Mathf.Ceil((alt - span) / step) * step;
            int k = 0;
            for (; v <= alt + span && k < ticks.Count; v += step)
            {
                if (v < -0.01f) continue;
                RectTransform t = ticks[k++];
                if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                bool isMajor = Mathf.Abs(Mathf.Repeat(v + 0.01f, major)) < 0.05f;
                t.sizeDelta = new Vector2(isMajor ? 31f : 15f, 4f);
                t.anchoredPosition = new Vector2(0, -(Mid - (v - alt) / step * PxPerStep));
            }
            for (; k < ticks.Count; k++)
                if (ticks[k].gameObject.activeSelf) ticks[k].gameObject.SetActive(false);

            string dim = Ui.Hex(Ui.CDim);
            Ui.SetText(altText, Mathf.RoundToInt(alt) + $"<size=12><color={dim}> {(metric ? "m" : "ft")}</color></size>");
            altCard.sizeDelta = new Vector2(Mathf.Max(56f, altText.preferredWidth + 14f), 26f);

            // Climb rate: square-root scale, full travel (118 px) at 2000 ft/min.
            float full = metric ? 10f : 2000f;
            float off = Mathf.Sign(vs) * Mathf.Sqrt(Mathf.Min(Mathf.Abs(vs), full) / full) * 118f;
            float y = -(LadderTop + Mid) + off;
            triRt.anchoredPosition = new Vector2(97, y);
            ((RectTransform)vsText.transform).anchoredPosition = new Vector2(84, y);
            bool sinking = vsMs < -5.08f; // 1000 ft/min
            Color c = sinking ? Ui.Orange : Ui.CText;
            if (triImg.color != c) triImg.color = c;
            vsText.color = c;
            float shown = metric ? Mathf.Round(vs * 10f) / 10f : Mathf.Round(vs / 10f) * 10f;
            string num = metric ? shown.ToString("0.0") : shown.ToString("0");
            if (shown > 0f) num = "+" + num;
            Ui.SetText(vsText, num + $"<size=11><color={dim}> {(metric ? "m/s" : "ft/min")}</color></size>");
        }

        // --- baked shapes ---

        private void Bake(float px)
        {
            bakedPx = px;
            SpriteBaker.Free(wSprite); SpriteBaker.Free(barsSprite);
            SpriteBaker.Free(boxSprite); SpriteBaker.Free(triSprite);

            // W: flat ends, down, up to the middle, down, up (y up, so its points go negative).
            float end = WHalf * 0.22f, q = (WHalf - end) / 2f;
            Vector2[] w =
            {
                new Vector2(-WHalf, 0), new Vector2(-WHalf + end, 0), new Vector2(-WHalf + end + q, -WDepth), new Vector2(0, 0),
                new Vector2(WHalf - end - q, -WDepth), new Vector2(WHalf - end, 0), new Vector2(WHalf, 0)
            };
            float pad = WLine / 2f + 2f;
            wSprite = SpriteBaker.Bake(px, -WHalf - pad, -WDepth - pad, 2 * (WHalf + pad), WDepth + 2 * pad, Polyline(WLine, w), 1f, 1f, 0.45f);
            wImg.sprite = wSprite;
            wImg.rectTransform.sizeDelta = new Vector2(2 * (WHalf + pad), WDepth + 2 * pad);
            wImg.rectTransform.anchoredPosition = new Vector2(0, -WDepth / 2f); // box centre; the flat line sits on the pivot

            // Level bars either side.
            float x0 = WHalf + BarGap, x1 = x0 + BarLen;
            barsSprite = SpriteBaker.Bake(px, -x1 - pad, -pad, 2 * (x1 + pad), 2 * pad,
                Segments(WLine, new Vector2(-x1, 0), new Vector2(-x0, 0), new Vector2(x0, 0), new Vector2(x1, 0)), 1f, 1f, 0.45f);
            barsImg.sprite = barsSprite;
            barsImg.rectTransform.sizeDelta = new Vector2(2 * (x1 + pad), 2 * pad);

            // Gun sight: square + a tick through the middle of each side.
            float h = BoxSize / 2f, t = BoxTick / 2f, bp = h + t + BoxLine / 2f + 2f;
            boxSprite = SpriteBaker.Bake(px, -bp, -bp, 2 * bp, 2 * bp, Segments(BoxLine,
                new Vector2(-h, -h), new Vector2(h, -h), new Vector2(h, -h), new Vector2(h, h),
                new Vector2(h, h), new Vector2(-h, h), new Vector2(-h, h), new Vector2(-h, -h),
                new Vector2(0, h - t), new Vector2(0, h + t), new Vector2(0, -h - t), new Vector2(0, -h + t),
                new Vector2(-h - t, 0), new Vector2(-h + t, 0), new Vector2(h - t, 0), new Vector2(h + t, 0)), 1f, 1f, 0.45f);
            foreach (Image b in boxes) { b.sprite = boxSprite; Size(b, boxSprite); }

            // Climb-rate triangle, outline only, tip pointing right.
            float tp = TriHalf + TriLine / 2f + 2f;
            triSprite = SpriteBaker.Bake(px, -tp, -tp, 2 * tp, 2 * tp, Polyline(TriLine,
                new Vector2(TriHalf, 0), new Vector2(-TriHalf, TriHalf), new Vector2(-TriHalf, -TriHalf), new Vector2(TriHalf, 0)), 1f, 1f, 0.45f);
            triImg.sprite = triSprite;
            triRt.sizeDelta = new Vector2(2 * tp, 2 * tp);
        }

        /// <summary>The gun sight's box: the same reference-pixel box it was baked in.</summary>
        private static void Size(Image img, Sprite sp)
        {
            float side = BoxSize / 2f + BoxTick / 2f + BoxLine / 2f + 2f;
            img.rectTransform.sizeDelta = new Vector2(2 * side, 2 * side);
        }

        /// <summary>Signed distance to a line through the points (round joins and caps), line width w.</summary>
        private static Func<float, float, float> Polyline(float w, params Vector2[] pts)
        {
            return (x, y) =>
            {
                var p = new Vector2(x, y);
                float d = float.MaxValue;
                for (int i = 0; i + 1 < pts.Length; i++) d = Mathf.Min(d, SegDist(p, pts[i], pts[i + 1]));
                return d - w / 2f;
            };
        }

        /// <summary>Signed distance to separate segments given as point pairs, line width w.</summary>
        private static Func<float, float, float> Segments(float w, params Vector2[] pairs)
        {
            return (x, y) =>
            {
                var p = new Vector2(x, y);
                float d = float.MaxValue;
                for (int i = 0; i + 1 < pairs.Length; i += 2) d = Mathf.Min(d, SegDist(p, pairs[i], pairs[i + 1]));
                return d - w / 2f;
            };
        }

        private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return Vector2.Distance(p, a + ab * t);
        }
    }
}

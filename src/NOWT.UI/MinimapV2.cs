using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C minimap v2 (design artboard CMinimapV2), drawn by the mod instead of moving the
    /// game's minimap into a frame. Bottom-right, 300x340: one block on a faint scrim with its header row (MAP + zoom width, HDG) inside
    /// over a 288x282 map.
    ///
    /// Heading-up, you a little below centre. Terrain is the big map's own picture
    /// (MapSettings.MapImage on DynamicMap.mapImage), in its theme tint and darkened 30%; world →
    /// picture uses the same scale as DynamicMap.GetCursorCoordinates. Grid every quarter of the
    /// zoom width, world-aligned. Units come from DynamicMap's own icon list (what your side knows),
    /// placed like UnitMapIcon.UpdateIcon (enemies at their tracked position): blue friendly,
    /// orange enemy; chevron = aircraft (pointing its heading), square = ground/ship, triangle =
    /// radar unit (SAM). Airbases: square + runway bar. Mission objectives: amber diamond and label,
    /// pinned to the edge when off the map. Your locks get amber corner brackets. White wedge = where
    /// the camera looks; ring + scale bar = a quarter of the zoom width; amber N chip rides the edge.
    /// The game's minimap is hidden (CanvasGroup alpha 0 on its HUD anchor) while this shows.
    /// </summary>
    internal class MinimapV2
    {
        public const float W = 300, H = 340;
        private const float MapW = 288, MapH = 282, MaxIcons = 60;
        private static readonly Vector2 Own = new Vector2(MapW / 2f, -176f);       // your position in the map area
        private static readonly Vector2 MapMid = new Vector2(MapW / 2f, -MapH / 2f);
        private static readonly float[] Zooms = { 2f, 4f, 8f, 16f };
        private static readonly Color Blue = new Color32(0x6C, 0xB8, 0xFF, 255);
        private static readonly Color Neutral = new Color32(0xB8, 0xC3, 0xCC, 255);
        private static readonly Color Ink = new Color(0.05f, 0.06f, 0.08f, 1f);

        private static readonly AccessTools.FieldRef<DynamicMap, Dictionary<Unit, UnitMapIcon>> IconsRef =
            AccessTools.FieldRefAccess<DynamicMap, Dictionary<Unit, UnitMapIcon>>("iconLookup");
        private static readonly AccessTools.FieldRef<DynamicMap, Dictionary<Airbase, AirbaseMapIcon>> BasesRef =
            AccessTools.FieldRefAccess<DynamicMap, Dictionary<Airbase, AirbaseMapIcon>>("airbaseIconLookup");

        private readonly RectTransform root, area, rotor;
        private readonly TextMeshProUGUI zoomText, heading, ringLabel, scaleLabel;
        private readonly RawImage terrain;
        private readonly Image ring, scaleBar;
        private readonly Wedge wedge;
        private readonly RectTransform north;
        private readonly List<Image> gridV = new List<Image>(), gridH = new List<Image>();
        private readonly List<UnitView> views = new List<UnitView>();
        private readonly List<Image> bases = new List<Image>(), runways = new List<Image>();
        private readonly List<ObjView> objectives = new List<ObjView>();
        private readonly List<RectTransform> brackets = new List<RectTransform>();

        private int zoomIndex;
        private CanvasGroup hiddenGameMap;
        private Sprite terrainSprite;

        private class UnitView
        {
            public RectTransform Rt;
            public Chevron Chevron;
            public Image Box, BoxEdge;
            public TriangleUp Tri, TriEdge;
        }

        private class ObjView
        {
            public RectTransform Rt;
            public SlantCard Card;
            public TextMeshProUGUI Label;
        }

        public MinimapV2(Transform parent)
        {
            root = Ui.Place(Ui.Rect("MinimapV2", parent), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-32, 32), new Vector2(W, H));
            zoomIndex = Mathf.Clamp(System.Array.IndexOf(Zooms, Plugin.Cfg.MinimapZoom.Value), 0, Zooms.Length - 1);

            // One card: the header row (MAP zoom, HDG) inside it, above the map.
            Ui.Fill(Ui.Image(root, "Card", Ui.HudScrim).rectTransform);
            RectTransform h = Ui.Place(Ui.Rect("Header", root), new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 0), new Vector2(W, H - 294));
            Key(h, "MAP", new Vector2(14, 0), TextAlignmentOptions.MidlineLeft, new Vector2(0, 0));
            zoomText = Ui.Label(h, "Zoom", 20, Ui.HudPaper, TextAlignmentOptions.MidlineLeft, bold: true);
            Ui.Place(zoomText.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(52, 2), new Vector2(80, 34));
            Key(h, "HDG", new Vector2(-62, 0), TextAlignmentOptions.MidlineRight, new Vector2(1, 0));
            heading = Ui.Label(h, "Hdg", 24, Ui.HudPaper, TextAlignmentOptions.MidlineRight, bold: true);
            Ui.Place(heading.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-14, 2), new Vector2(50, 34));

            // Box + map area (clips everything inside it).
            Image box = Ui.Image(root, "Box", Color.clear);
            Ui.Place(box.rectTransform, new Vector2(0, 0), new Vector2(0, 0), Vector2.zero, new Vector2(W, 294));
            Image water = Ui.Image(box.rectTransform, "Area", new Color32(0x1D, 0x2F, 0x3B, 255));
            area = Ui.Place(water.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(6, -6), new Vector2(MapW, MapH));
            area.gameObject.AddComponent<RectMask2D>();
            // Open frame on an unmasked sibling over the map area: children of the masked area would be clipped away.
            RectTransform frame = Ui.Place(Ui.Rect("Frame", box.rectTransform), new Vector2(0, 1), new Vector2(0, 1), new Vector2(6, -6), new Vector2(MapW, MapH));
            Ui.Brackets(frame, Ui.HudLine);

            // Rotating layer: terrain and grid, turned so your heading is up.
            rotor = Ui.Place(Ui.Rect("Rotor", area), new Vector2(0, 1), new Vector2(0.5f, 0.5f), Own, Vector2.zero);
            terrain = Ui.Rect("Terrain", rotor).gameObject.AddComponent<RawImage>();
            terrain.raycastTarget = false;
            float s = 2f * 240f;
            Ui.Place(terrain.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(s, s));
            Image dark = Ui.Image(rotor, "Darken", new Color(8 / 255f, 12 / 255f, 16 / 255f, 0.30f));
            Ui.Place(dark.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(s, s));
            Color grid = new Color(0.95f, 0.96f, 0.97f, 0.10f);
            for (int i = 0; i < 14; i++)
            {
                gridV.Add(Line(rotor, grid, new Vector2(1, s)));
                gridH.Add(Line(rotor, grid, new Vector2(s, 1)));
            }

            // Camera wedge, range ring.
            wedge = Ui.Rect("Wedge", area).gameObject.AddComponent<Wedge>();
            wedge.raycastTarget = false;
            Ui.Place(wedge.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0f), Own, new Vector2(200, 140));
            ring = Ui.Image(area, "Ring", new Color(1f, 1f, 1f, 0.35f));
            ring.sprite = MissileRadar.ThinRing(144f, 1f);
            Ui.Place(ring.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Own, new Vector2(144, 144));
            ringLabel = Ui.Label(area, "RingLabel", 9, new Color(1f, 1f, 1f, 0.7f), TextAlignmentOptions.BottomLeft, bold: true);
            Ui.Place(ringLabel.rectTransform, new Vector2(0, 1), new Vector2(0, 0), Own, new Vector2(30, 12));

            for (int i = 0; i < 6; i++)
            {
                runways.Add(Ui.Image(area, "Runway", Blue));
                bases.Add(Ui.Image(area, "Base", Blue));
            }
            for (int i = 0; i < MaxIcons; i++) views.Add(MakeView(area));
            for (int i = 0; i < 4; i++) brackets.Add(MakeBracket(area));
            for (int i = 0; i < 4; i++) objectives.Add(MakeObjective(area));

            Chevron own = Chevron.Make(area, "Own", Color.white, Ink);
            Ui.Place(own.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Own, new Vector2(22, 22));

            // North chip.
            Image n = Ui.Image(area, "North", Ui.HudCaution);
            north = Ui.Place(n.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), MapMid, new Vector2(20, 20));
            var nt = Ui.Label(north, "N", 14, Ink, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(nt.rectTransform);
            nt.text = "N";

            // Scale bar, bottom-left.
            scaleBar = Ui.Image(area, "ScaleBar", Ui.HudPaper);
            Ui.Place(scaleBar.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(10, 10), new Vector2(72, 2));
            scaleLabel = Ui.Label(area, "Scale", 10, Ui.HudPaper, TextAlignmentOptions.BottomLeft, bold: true, outline: true);
            Ui.Place(scaleLabel.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(88, 6), new Vector2(60, 14));

            root.gameObject.SetActive(false);
        }

        private static void Key(RectTransform parent, string text, Vector2 pos, TextAlignmentOptions align, Vector2 anchor)
        {
            var k = Ui.Label(parent, text, 12, Ui.HudLabel, align, bold: true);
            k.characterSpacing = 9;
            k.text = text;
            Ui.Place(k.rectTransform, anchor, anchor, pos + new Vector2(0, 2), new Vector2(44, 34));
        }

        private static Image Line(RectTransform parent, Color c, Vector2 size)
        {
            Image img = Ui.Image(parent, "Grid", c);
            Ui.Place(img.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
            return img;
        }

        private static UnitView MakeView(RectTransform parent)
        {
            var v = new UnitView { Rt = Ui.Place(Ui.Rect("Unit", parent), new Vector2(0, 1), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18, 18)) };
            v.Chevron = Chevron.Make(v.Rt, "Chevron", Ui.Orange, Ink);
            Ui.Fill(v.Chevron.rectTransform);
            v.BoxEdge = Ui.Image(v.Rt, "BoxEdge", Ink);
            Ui.Place(v.BoxEdge.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12, 12));
            v.Box = Ui.Image(v.Rt, "Box", Ui.Orange);
            Ui.Place(v.Box.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(9, 9));
            v.TriEdge = Ui.Rect("TriEdge", v.Rt).gameObject.AddComponent<TriangleUp>();
            v.TriEdge.color = Ink; v.TriEdge.raycastTarget = false;
            Ui.Place(v.TriEdge.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(17, 15));
            v.Tri = Ui.Rect("Tri", v.Rt).gameObject.AddComponent<TriangleUp>();
            v.Tri.raycastTarget = false;
            Ui.Place(v.Tri.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -0.5f), new Vector2(13, 11));
            v.Rt.gameObject.SetActive(false);
            return v;
        }

        private static RectTransform MakeBracket(RectTransform parent)
        {
            RectTransform b = Ui.Place(Ui.Rect("Lock", parent), new Vector2(0, 1), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(28, 28));
            for (int i = 0; i < 4; i++)
            {
                var corner = new Vector2(i % 2, i / 2);
                foreach (bool horiz in new[] { true, false })
                {
                    Image img = Ui.Image(b, "Corner", Ui.HudCaution);
                    RectTransform rt = img.rectTransform;
                    rt.anchorMin = rt.anchorMax = rt.pivot = corner;
                    rt.anchoredPosition = Vector2.zero;
                    rt.sizeDelta = horiz ? new Vector2(8, 2) : new Vector2(2, 8);
                }
            }
            b.gameObject.SetActive(false);
            return b;
        }

        private static ObjView MakeObjective(RectTransform parent)
        {
            var o = new ObjView { Rt = Ui.Place(Ui.Rect("Objective", parent), new Vector2(0, 1), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(14, 14)) };
            Image edge = Ui.Image(o.Rt, "DiamondEdge", Ink);
            Ui.Place(edge.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(14, 14));
            edge.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
            Image d = Ui.Image(o.Rt, "Diamond", Ui.HudCaution);
            Ui.Place(d.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(11, 11));
            d.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
            o.Card = Ui.Slant(o.Rt, "Card", new Color(Ui.HudInk.r, Ui.HudInk.g, Ui.HudInk.b, 0.85f), Color.clear, 0f);
            Ui.Place(o.Card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12, 0), new Vector2(90, 18));
            o.Label = Ui.Label(o.Card.rectTransform, "Label", 13, Ui.HudPaper, TextAlignmentOptions.MidlineLeft, bold: true);
            Ui.Fill(o.Label.rectTransform, 6, 0, 4, 0);
            o.Rt.gameObject.SetActive(false);
            return o;
        }

        // ---------- per frame ----------

        public void Update(Aircraft ac)
        {
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            HideGameMinimap(true);

            if (Plugin.Cfg.MinimapZoomKey.Value != KeyCode.None && Input.GetKeyDown(Plugin.Cfg.MinimapZoomKey.Value) && !Cursor.visible)
            {
                zoomIndex = (zoomIndex + 1) % Zooms.Length;
                Plugin.Cfg.MinimapZoom.Value = Zooms[zoomIndex];
            }
            float zoomKm = Zooms[zoomIndex];
            float mpp = zoomKm * 1000f / MapW; // metres per pixel
            float quarterKm = zoomKm / 4f;

            Vector3 f = ac.transform.forward;
            float hdg = Mathf.Repeat(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 360f);
            Ui.SetText(heading, (Mathf.RoundToInt(hdg) % 360).ToString("000"));
            Ui.SetText(zoomText, $"{zoomKm:0} KM");

            Vector3 me = ac.GlobalPosition().AsVector3();
            rotor.localEulerAngles = new Vector3(0, 0, hdg);
            Terrain(me, mpp);
            Grid(me, mpp, quarterKm * 1000f);

            // Camera wedge: where the camera looks, relative to the nose.
            var csm = SceneSingleton<CameraStateManager>.i;
            if (csm != null && csm.mainCamera != null)
            {
                Vector3 cf = csm.mainCamera.transform.forward;
                float camYaw = Mathf.Atan2(cf.x, cf.z) * Mathf.Rad2Deg;
                wedge.rectTransform.localEulerAngles = new Vector3(0, 0, -Mathf.DeltaAngle(hdg, camYaw));
                float half = Mathf.Atan(Mathf.Tan(csm.mainCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * csm.mainCamera.aspect) * Mathf.Rad2Deg;
                wedge.HalfAngle = Mathf.Clamp(half, 10f, 70f);
            }

            float ringPx = quarterKm * 1000f / mpp;
            ring.rectTransform.sizeDelta = new Vector2(ringPx * 2f, ringPx * 2f);
            ringLabel.rectTransform.anchoredPosition = Own + new Vector2(4, ringPx);
            Ui.SetText(ringLabel, Km(quarterKm));
            scaleBar.rectTransform.sizeDelta = new Vector2(ringPx, 2);
            scaleLabel.rectTransform.anchoredPosition = new Vector2(16 + ringPx, 6);
            Ui.SetText(scaleLabel, Km(quarterKm) + " KM");

            float a = hdg * Mathf.Deg2Rad;
            Vector2 nDir = new Vector2(-Mathf.Sin(a), Mathf.Cos(a));
            north.anchoredPosition = MapMid + nDir * (128f / Mathf.Max(Mathf.Abs(nDir.x), Mathf.Abs(nDir.y)));

            Units(ac, me, mpp, hdg);
            Airbases(me, mpp, hdg);
            Objectives(me, mpp, hdg);
        }

        public void Hide()
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
            HideGameMinimap(false);
        }

        /// <summary>Hide the game's own minimap (not the big map, which lives under another anchor).</summary>
        private void HideGameMinimap(bool hide)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (hide)
            {
                if (map == null || map.hudMapAnchor == null) return;
                if (hiddenGameMap == null || hiddenGameMap.gameObject != map.hudMapAnchor.gameObject)
                {
                    hiddenGameMap = map.hudMapAnchor.GetComponent<CanvasGroup>();
                    if (hiddenGameMap == null) hiddenGameMap = map.hudMapAnchor.gameObject.AddComponent<CanvasGroup>();
                }
                hiddenGameMap.alpha = 0f;
            }
            else if (hiddenGameMap != null)
            {
                hiddenGameMap.alpha = 1f;
            }
        }

        /// <summary>Point a world position (metres) at the map area, heading-up, you at Own.</summary>
        private static Vector2 ToMap(Vector3 world, Vector3 me, float mpp, float hdg)
        {
            float dx = (world.x - me.x) / mpp, dy = (world.z - me.z) / mpp;
            float a = hdg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return Own + new Vector2(dx * c - dy * s, dx * s + dy * c);
        }

        private static bool Inside(Vector2 p, float pad) =>
            p.x > -pad && p.x < MapW + pad && p.y < pad && p.y > -MapH - pad;

        private void Terrain(Vector3 me, float mpp)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            Image src = map != null && map.mapImage != null ? map.mapImage.GetComponent<Image>() : null;
            if (src == null || src.sprite == null || map.mapDimension <= 0f)
            {
                terrain.enabled = false;
                return;
            }
            Sprite sp = src.sprite;
            if (terrainSprite != sp)
            {
                terrainSprite = sp;
                terrain.texture = sp.texture;
                if (sp.texture != null) sp.texture.wrapMode = TextureWrapMode.Clamp;
            }
            terrain.enabled = true;
            terrain.color = src.color;

            // World metres → the map image's local units (as GetCursorCoordinates, reversed) → 0..1 across the image.
            Rect r = ((RectTransform)map.mapImage.transform).rect;
            float k = 900f / map.mapDimension;
            float half = terrain.rectTransform.sizeDelta.x * 0.5f * mpp;
            float u0 = ((me.x - half) * k - r.xMin) / r.width, u1 = ((me.x + half) * k - r.xMin) / r.width;
            float v0 = ((me.z - half) * k - r.yMin) / r.height, v1 = ((me.z + half) * k - r.yMin) / r.height;

            // Then into the sprite's own part of its texture (it may be packed).
            Rect tr = sp.textureRect;
            float tw = sp.texture.width, th = sp.texture.height;
            float x0 = (tr.x + u0 * tr.width) / tw, x1 = (tr.x + u1 * tr.width) / tw;
            float y0 = (tr.y + v0 * tr.height) / th, y1 = (tr.y + v1 * tr.height) / th;
            terrain.uvRect = new Rect(x0, y0, x1 - x0, y1 - y0);
        }

        private void Grid(Vector3 me, float mpp, float stepM)
        {
            float half = terrain.rectTransform.sizeDelta.x * 0.5f;
            Place(gridV, me.x, mpp, stepM, half, vertical: true);
            Place(gridH, me.z, mpp, stepM, half, vertical: false);
        }

        private static void Place(List<Image> lines, float centre, float mpp, float stepM, float half, bool vertical)
        {
            float first = Mathf.Ceil((centre - half * mpp) / stepM) * stepM;
            for (int i = 0; i < lines.Count; i++)
            {
                float w = first + i * stepM;
                float px = (w - centre) / mpp;
                bool on = px <= half;
                if (lines[i].gameObject.activeSelf != on) lines[i].gameObject.SetActive(on);
                if (on) lines[i].rectTransform.anchoredPosition = vertical ? new Vector2(px, 0) : new Vector2(0, px);
            }
        }

        private void Units(Aircraft ac, Vector3 me, float mpp, float hdg)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            Dictionary<Unit, UnitMapIcon> icons = map != null ? IconsRef(map) : null;
            List<Unit> locks = ac.weaponManager != null ? ac.weaponManager.GetTargetList() : null;
            int used = 0, lockUsed = 0;
            if (icons != null)
            {
                foreach (var kv in icons)
                {
                    if (used >= views.Count) break;
                    Unit u = kv.Key;
                    UnitMapIcon icon = kv.Value;
                    if (u == null || u == ac || u.disabled || icon == null || !icon.gameObject.activeSelf) continue;
                    if (icon.iconImage != null && !icon.iconImage.enabled) continue; // hidden by the map's filters
                    if (u is Missile || u is Building || u is PilotDismounted) continue;

                    Vector3 pos = Position(map, u);
                    Vector2 p = ToMap(pos, me, mpp, hdg);
                    if (!Inside(p, 8f)) continue;

                    UnitView v = views[used++];
                    if (!v.Rt.gameObject.activeSelf) v.Rt.gameObject.SetActive(true);
                    v.Rt.anchoredPosition = p;
                    Color c = FactionColor(u.NetworkHQ);
                    bool air = u is Aircraft, radar = !air && u.radar != null;
                    v.Chevron.enabled = air;
                    v.Box.enabled = v.BoxEdge.enabled = !air && !radar;
                    v.Tri.enabled = v.TriEdge.enabled = radar;
                    if (air)
                    {
                        Vector3 uf = u.transform.forward;
                        float yaw = Mathf.Atan2(uf.x, uf.z) * Mathf.Rad2Deg;
                        v.Chevron.Fill = c;
                        v.Chevron.rectTransform.localEulerAngles = new Vector3(0, 0, -Mathf.DeltaAngle(hdg, yaw));
                    }
                    else if (radar) v.Tri.color = c;
                    else v.Box.color = c;

                    if (locks != null && lockUsed < brackets.Count && locks.Contains(u))
                    {
                        RectTransform b = brackets[lockUsed++];
                        if (!b.gameObject.activeSelf) b.gameObject.SetActive(true);
                        b.anchoredPosition = p;
                    }
                }
            }
            for (int i = used; i < views.Count; i++)
                if (views[i].Rt.gameObject.activeSelf) views[i].Rt.gameObject.SetActive(false);
            for (int i = lockUsed; i < brackets.Count; i++)
                if (brackets[i].gameObject.activeSelf) brackets[i].gameObject.SetActive(false);
        }

        /// <summary>Where the map shows a unit: your side's at its real position, others where your side tracks them.</summary>
        private static Vector3 Position(DynamicMap map, Unit u)
        {
            FactionHQ hq = map.HQ;
            if (hq != null && u.NetworkHQ != hq)
            {
                TrackingInfo t = hq.GetTrackingData(u.persistentID);
                if (t != null) return t.GetPosition().AsVector3();
            }
            return u.GlobalPosition().AsVector3();
        }

        private static Color FactionColor(FactionHQ hq)
        {
            switch (DynamicMap.GetFactionMode(hq))
            {
                case FactionMode.Friendly: return Blue;
                case FactionMode.Enemy: return Ui.Orange;
                default: return Neutral;
            }
        }

        private void Airbases(Vector3 me, float mpp, float hdg)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            Dictionary<Airbase, AirbaseMapIcon> list = map != null ? BasesRef(map) : null;
            int used = 0;
            if (list != null)
            {
                foreach (Airbase ab in list.Keys)
                {
                    if (used >= bases.Count) break;
                    if (ab == null || ab.center == null) continue;
                    Vector2 p = ToMap(ab.center.GlobalPosition().AsVector3(), me, mpp, hdg);
                    if (!Inside(p, 12f)) continue;

                    Color c = FactionColor(ab.CurrentHQ);
                    Image sq = bases[used], rw = runways[used];
                    used++;
                    sq.gameObject.SetActive(true);
                    sq.color = new Color(c.r, c.g, c.b, 0.35f);
                    Ui.Place(sq.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), p, new Vector2(16, 16));

                    var runway = ab.runways != null && ab.runways.Length > 0 ? ab.runways[0] : null;
                    bool hasRw = runway != null && runway.Start != null && runway.End != null;
                    rw.gameObject.SetActive(true);
                    rw.color = c;
                    float rwYaw = 30f;
                    if (hasRw)
                    {
                        Vector3 d = runway.End.position - runway.Start.position;
                        rwYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    }
                    Ui.Place(rw.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), p, new Vector2(3, 28));
                    rw.rectTransform.localEulerAngles = new Vector3(0, 0, -Mathf.DeltaAngle(hdg, rwYaw));
                }
            }
            for (int i = used; i < bases.Count; i++)
            {
                if (bases[i].gameObject.activeSelf) bases[i].gameObject.SetActive(false);
                if (runways[i].gameObject.activeSelf) runways[i].gameObject.SetActive(false);
            }
        }

        private void Objectives(Vector3 me, float mpp, float hdg)
        {
            int used = 0;
            foreach (ObjectiveMarkers.Data d in ObjectiveMarkers.Live.Values)
            {
                if (used >= objectives.Count) break;
                if (!d.HasGlobal || Time.frameCount - d.Frame > 2) continue;
                Vector2 p = ToMap(d.Global, me, mpp, hdg);
                if (!Inside(p, 0f))
                {
                    // Off the map: pin to the edge, toward it.
                    Vector2 dir = p - MapMid;
                    float t = Mathf.Min((MapW / 2f - 10f) / Mathf.Max(Mathf.Abs(dir.x), 0.01f), (MapH / 2f - 10f) / Mathf.Max(Mathf.Abs(dir.y), 0.01f));
                    p = MapMid + dir * t;
                }
                ObjView o = objectives[used++];
                if (!o.Rt.gameObject.activeSelf) o.Rt.gameObject.SetActive(true);
                o.Rt.anchoredPosition = p;
                string text = (d.Target.Length > 0 ? d.Target : d.Verb) + (d.Dist.Length > 0 ? " · " + d.Dist : "");
                Ui.SetText(o.Label, text.ToUpperInvariant());
                float w = Mathf.Min(o.Label.preferredWidth + 12f, 150f);
                bool left = p.x > MapW - w - 20f; // label on the left when near the right edge
                o.Card.rectTransform.pivot = new Vector2(left ? 1f : 0f, 0.5f);
                o.Card.rectTransform.anchoredPosition = new Vector2(left ? -12f : 12f, 0f);
                o.Card.rectTransform.sizeDelta = new Vector2(w, 18f);
            }
            for (int i = used; i < objectives.Count; i++)
                if (objectives[i].Rt.gameObject.activeSelf) objectives[i].Rt.gameObject.SetActive(false);
        }

        private static string Km(float km) => km < 1f ? km.ToString("0.#") : km.ToString("0");
    }

    /// <summary>Camera view wedge: apex at the bottom centre, opening upward, fading out toward the top.</summary>
    internal class Wedge : MaskableGraphic
    {
        private float halfAngle = 35f;
        public float HalfAngle { get => halfAngle; set { if (!Mathf.Approximately(halfAngle, value)) { halfAngle = value; SetVerticesDirty(); } } }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            float len = r.height, spread = Mathf.Tan(halfAngle * Mathf.Deg2Rad) * len;
            var apex = new Vector2(r.center.x, r.yMin);
            Color near = new Color(0.95f, 0.96f, 0.97f, 0.16f), far = new Color(0.95f, 0.96f, 0.97f, 0f);
            vh.AddVert(apex, near, Vector2.zero);
            vh.AddVert(apex + new Vector2(-spread, len), far, Vector2.zero);
            vh.AddVert(apex + new Vector2(spread, len), far, Vector2.zero);
            vh.AddTriangle(0, 1, 2);
        }
    }

    /// <summary>Solid triangle pointing up, filling its rect (SAM / radar unit on the minimap).</summary>
    internal class TriangleUp : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            vh.AddVert(new Vector3(r.xMin, r.yMin), color, Vector2.zero);
            vh.AddVert(new Vector3(r.center.x, r.yMax), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, r.yMin), color, Vector2.zero);
            vh.AddTriangle(0, 1, 2);
        }
    }
}

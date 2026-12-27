using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C minimap v2 (design artboard CMinimapV2), drawn by the mod instead of moving the
    /// game's minimap into a frame. Bottom-right, 300x340: slanted header (MAP + zoom width, HDG)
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
    /// Incoming missiles the game has warned you about: dart, line to you, seeker and time-to-impact tag (MinimapMissiles).
    /// The game's minimap is hidden (CanvasGroup alpha 0 on its HUD anchor) while this shows.
    /// </summary>
    internal class MinimapV2
    {
        public const float W = 300, H = 340;
        internal const float MapW = 282, MapH = 282, Radius = MapW / 2f;
        private const float MaxIcons = 60;
        internal static readonly Vector2 Own = new Vector2(MapW / 2f, -176f);       // your position in the map area
        internal static readonly Vector2 MapMid = new Vector2(MapW / 2f, -MapH / 2f);
        private static readonly float[] Zooms = { 2f, 4f, 8f, 16f };
        private static Color Ink => HudB.Dark; // icon edges

        private static readonly AccessTools.FieldRef<DynamicMap, Dictionary<Unit, UnitMapIcon>> IconsRef =
            AccessTools.FieldRefAccess<DynamicMap, Dictionary<Unit, UnitMapIcon>>("iconLookup");
        private static readonly AccessTools.FieldRef<DynamicMap, Dictionary<Airbase, AirbaseMapIcon>> BasesRef =
            AccessTools.FieldRefAccess<DynamicMap, Dictionary<Airbase, AirbaseMapIcon>>("airbaseIconLookup");

        private readonly RectTransform root, area, rotor;
        private readonly TextMeshProUGUI zoomText, ringLabel, scaleLabel;
        private readonly RawImage terrain;
        private readonly Image ring, scaleBar;
        private readonly Wedge wedge;
        private readonly RectTransform north;
        private readonly List<Image> gridV = new List<Image>(), gridH = new List<Image>();
        private readonly List<UnitView> views = new List<UnitView>();
        private readonly List<Image> bases = new List<Image>(), runways = new List<Image>();
        private readonly List<ObjView> objectives = new List<ObjView>();
        private readonly List<Image> reports = new List<Image>(); // rings around what the radio reports
        private readonly List<RectTransform> brackets = new List<RectTransform>();
        private readonly MinimapMissiles missiles;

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
            public RectTransform Card;
            public TextMeshProUGUI Label;
            public bool Pinned; // off the map, drawn at its edge
        }

        public MinimapV2(Transform parent)
        {
            root = Ui.Place(Ui.Rect("MinimapV2", parent), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-32, 32), new Vector2(W, H));
            HudPieces.Add(root);
            zoomIndex = Mathf.Clamp(System.Array.IndexOf(Zooms, Plugin.Cfg.MinimapZoom.Value), 0, Zooms.Length - 1);

            // Header: one glowing line above the scope.
            zoomText = HudB.LabelAt(root, "Zoom", 12, (W - MapW) / 2f - 30f, H - MapH - 8f, 160f, TextAlignmentOptions.BottomLeft, 0.85f);
            zoomText.characterSpacing = 6;

            // Round scope (clips everything inside it), tinted, thin ink rim.
            Image disc = Ui.Image(root, "Area", new Color(4 / 255f, 14 / 255f, 8 / 255f, 0.72f));
            disc.sprite = Ui.BigDisc;
            area = Ui.Place(disc.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 6), new Vector2(MapW, MapH));
            area.gameObject.AddComponent<Mask>().showMaskGraphic = true;

            // Rotating layer: terrain and grid, turned so your heading is up.
            rotor = Ui.Place(Ui.Rect("Rotor", area), new Vector2(0, 1), new Vector2(0.5f, 0.5f), Own, Vector2.zero);
            terrain = Ui.Rect("Terrain", rotor).gameObject.AddComponent<RawImage>();
            terrain.raycastTarget = false;
            float s = 2f * 240f;
            Ui.Place(terrain.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(s, s));
            Image dark = Ui.Image(rotor, "Darken", new Color(4 / 255f, 14 / 255f, 8 / 255f, 0.45f));
            Ui.Place(dark.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(s, s));
            Color grid = new Color(HudB.Ink.r, HudB.Ink.g, HudB.Ink.b, 0.12f);
            for (int i = 0; i < 14; i++)
            {
                gridV.Add(Line(rotor, grid, new Vector2(1, s)));
                gridH.Add(Line(rotor, grid, new Vector2(s, 1)));
            }

            // Camera wedge, range ring.
            wedge = Ui.Rect("Wedge", area).gameObject.AddComponent<Wedge>();
            wedge.raycastTarget = false;
            Ui.Place(wedge.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0f), Own, new Vector2(200, 140));
            ring = Ui.Image(area, "Ring", HudB.InkDim);
            ring.sprite = MissileRadar.ThinRing(144f, 1f);
            Ui.Place(ring.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Own, new Vector2(144, 144));
            ringLabel = HudB.Label(area, "RingLabel", 10, TextAlignmentOptions.BottomLeft, 0.7f);
            Ui.Place(ringLabel.rectTransform, new Vector2(0, 1), new Vector2(0, 0), Own, new Vector2(30, 12));

            for (int i = 0; i < 6; i++)
            {
                runways.Add(Ui.Image(area, "Runway", HudB.InkDim));
                bases.Add(Ui.Image(area, "Base", HudB.InkDim));
            }
            RectTransform missileLines = Ui.Rect("MissileLines", area); // under the units
            Ui.Fill(missileLines);
            for (int i = 0; i < MaxIcons; i++) views.Add(MakeView(area));
            for (int i = 0; i < 4; i++) brackets.Add(MakeBracket(area));
            for (int i = 0; i < 4; i++)
            {
                Image report = Ui.Image(area, "Report", HudB.Ink);
                report.sprite = MissileRadar.ThinRing(24f, 2f);
                Ui.Place(report.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24, 24));
                reports.Add(report);
            }
            for (int i = 0; i < 4; i++) objectives.Add(MakeObjective(area));
            RectTransform missileIcons = Ui.Rect("MissileIcons", area); // over the units and objectives
            Ui.Fill(missileIcons);
            missiles = new MinimapMissiles(missileLines, missileIcons);

            Chevron own = Chevron.Make(area, "Own", HudB.Ink, HudB.Dark);
            Ui.Place(own.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), Own, new Vector2(20, 20));

            // North: a plain glowing N riding just inside the rim.
            var nt = HudB.Label(area, "North", 13, TextAlignmentOptions.Center);
            north = Ui.Place(nt.rectTransform, new Vector2(0, 1), new Vector2(0.5f, 0.5f), MapMid, new Vector2(20, 20));
            nt.text = "N";

            // Scale bar, under the scope's centre.
            scaleBar = Ui.Image(area, "ScaleBar", HudB.Ink);
            Ui.Place(scaleBar.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(MapW / 2f - 60f, 22), new Vector2(72, 1.5f));
            scaleLabel = HudB.Label(area, "Scale", 10, TextAlignmentOptions.BottomLeft, 0.85f);
            Ui.Place(scaleLabel.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(MapW / 2f, 17), new Vector2(60, 14));

            // Rim on top of everything, outside the mask.
            Image rim = Ui.Image(root, "Rim", HudB.Ink);
            rim.sprite = MissileRadar.ThinRing(MapW + 2f, 1.5f);
            Ui.Place(rim.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 5), new Vector2(MapW + 2f, MapH + 2f));

            root.gameObject.SetActive(false);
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
            v.Chevron = Chevron.Make(v.Rt, "Chevron", HudB.Ink, Ink);
            Ui.Fill(v.Chevron.rectTransform);
            v.BoxEdge = Ui.Image(v.Rt, "BoxEdge", Ink);
            Ui.Place(v.BoxEdge.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12, 12));
            v.Box = Ui.Image(v.Rt, "Box", HudB.Ink);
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
                    Image img = Ui.Image(b, "Corner", HudB.Ink);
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
            Image d = Ui.Image(o.Rt, "Diamond", HudB.Ink);
            Ui.Place(d.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(11, 11));
            d.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
            o.Card = Ui.Place(Ui.Rect("Card", o.Rt), new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12, 0), new Vector2(90, 18));
            o.Label = HudB.Label(o.Card, "Label", 12);
            Ui.Fill(o.Label.rectTransform);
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
            Ui.SetText(zoomText, $"MAP  {zoomKm:0} KM");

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
            scaleBar.rectTransform.sizeDelta = new Vector2(ringPx, 1.5f);
            scaleBar.rectTransform.anchoredPosition = new Vector2(MapW / 2f - (ringPx + 50f) / 2f, 22f);
            scaleLabel.rectTransform.anchoredPosition = new Vector2(MapW / 2f - (ringPx + 50f) / 2f + ringPx + 6f, 17f);
            Ui.SetText(scaleLabel, Km(quarterKm) + " KM");

            float a = hdg * Mathf.Deg2Rad;
            Vector2 nDir = new Vector2(-Mathf.Sin(a), Mathf.Cos(a));
            north.anchoredPosition = MapMid + nDir * (Radius - 13f);

            Units(ac, me, mpp, hdg);
            Airbases(me, mpp, hdg);
            Objectives(ac, me, mpp, hdg);
            Reports(me, mpp, hdg);
            if (Plugin.Cfg.MinimapMissiles.Value) missiles.Update(ac, me, mpp, hdg);
            else missiles.Hide();
        }

        public void Hide()
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
            missiles.Hide();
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
        internal static Vector2 ToMap(Vector3 world, Vector3 me, float mpp, float hdg)
        {
            float dx = (world.x - me.x) / mpp, dy = (world.z - me.z) / mpp;
            float a = hdg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return Own + new Vector2(dx * c - dy * s, dx * s + dy * c);
        }

        internal static bool Inside(Vector2 p, float pad) => (p - MapMid).magnitude < Radius + pad;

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
            terrain.color = new Color(0.55f, 1f, 0.7f, 0.55f) * new Color(1f, 1f, 1f, src.color.a);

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

        /// <summary>A ring around each place the radio talks about, at the edge if it is off the map (see <see cref="MapReports"/>).</summary>
        private void Reports(Vector3 me, float mpp, float hdg)
        {
            int used = 0;
            foreach ((Vector3 place, float alpha, string _) in MapReports.Current())
            {
                if (used == reports.Count) break;
                Vector2 p = ToMap(place, me, mpp, hdg);
                if (!Inside(p, 0f)) p = MapMid + (p - MapMid).normalized * (Radius - 12f);
                Image ring = reports[used++];
                if (!ring.gameObject.activeSelf) ring.gameObject.SetActive(true);
                ring.rectTransform.anchoredPosition = p;
                ring.color = HudB.WithAlpha(HudB.Ink, alpha);
            }
            for (int i = used; i < reports.Count; i++)
                if (reports[i].gameObject.activeSelf) reports[i].gameObject.SetActive(false);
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
                case FactionMode.Friendly: return HudB.InkDim;
                case FactionMode.Enemy: return HudB.Ink;
                default: return HudB.InkFaint;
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

        /// <summary>What an objective's name can't be drawn over, in pixels from the map's top left corner (y down).</summary>
        private readonly List<ScreenRect> taken = new List<ScreenRect>();

        private static ScreenRect Around(Vector2 p, float half) => new ScreenRect(p.x - half, p.x + half, -p.y - half, -p.y + half);

        /// <summary>
        /// Mission objectives for the map, read from the mission itself a few times a second. Not from the
        /// game's HUD objective overlays: those stop in the cockpit (the 3D HUD glass draws objectives there),
        /// and optimisation mods (NO_Optimisation's "Objective HUD Update Rate", 2/s by default) run the full
        /// overlay update only now and then, which made map objectives blink in and out.
        /// </summary>
        private readonly List<MissionPosition.PositionResult> objectiveCache = new List<MissionPosition.PositionResult>();
        private readonly List<MissionPosition.PositionResult> objectiveScratch = new List<MissionPosition.PositionResult>();
        private float nextObjectiveRead;
        private const float ObjectiveReadInterval = 0.25f;

        private void ReadObjectives(Aircraft ac)
        {
            if (Time.unscaledTime < nextObjectiveRead) return;
            nextObjectiveRead = Time.unscaledTime + ObjectiveReadInterval;
            objectiveCache.Clear();
            if (ac == null || ac.NetworkHQ == null || MissionManager.Runner == null) return;
            MissionPosition.GetAllPositionsResults(ac, includeHidden: false, objectiveScratch);
            objectiveScratch.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            for (int i = 0; i < objectiveScratch.Count && i < objectives.Count; i++) objectiveCache.Add(objectiveScratch[i]);
        }

        private void Objectives(Aircraft ac, Vector3 me, float mpp, float hdg)
        {
            ReadObjectives(ac);
            taken.Clear();
            taken.Add(Around(Own, 11f));
            taken.Add(Around(north.anchoredPosition, 9f));
            float scaleLeft = scaleBar.rectTransform.anchoredPosition.x;
            taken.Add(new ScreenRect(scaleLeft, scaleLeft + scaleBar.rectTransform.sizeDelta.x + 50f, MapH - 32f, MapH - 16f));

            // The diamonds first, so that no name covers one.
            int used = Mathf.Min(objectiveCache.Count, objectives.Count);
            for (int i = 0; i < used; i++)
            {
                Vector2 p = ToMap(objectiveCache[i].Position.AsVector3(), me, mpp, hdg);
                objectives[i].Pinned = !Inside(p, 0f);
                if (objectives[i].Pinned) p = MapMid + (p - MapMid).normalized * (Radius - 12f); // off the map: at the edge, toward it
                ObjView o = objectives[i];
                if (!o.Rt.gameObject.activeSelf) o.Rt.gameObject.SetActive(true);
                o.Rt.anchoredPosition = p;
                taken.Add(Around(p, 9f));
            }

            // Then the names, nearest first. Off the map only the nearest has one: they'd pile up along the edge.
            bool pinnedNamed = false;
            for (int i = 0; i < used; i++)
            {
                MissionPosition.PositionResult r = objectiveCache[i];
                ObjView o = objectives[i];
                bool named = !o.Pinned || !pinnedNamed;
                pinnedNamed |= o.Pinned;
                if (named)
                {
                    string name = r.Objective != null ? r.Objective.SavedObjective.DisplayName : "Waypoint";
                    ObjectiveType? type = r.Objective != null ? r.Objective.SavedObjective.ObjectiveTypeEnum : (ObjectiveType?)null;
                    ObjectiveMarkers.Split(name, type, out string verb, out string target, out _);
                    string dist = UnitConverter.DistanceReading(Vector3.Distance(r.Position.AsVector3(), me));
                    Ui.SetText(o.Label, (MarkerText.ForMap(target.Length > 0 ? target : verb) + " · " + dist).ToUpperInvariant());
                    Vector2 p = o.Rt.anchoredPosition;
                    float w = o.Label.GetPreferredValues(o.Label.text).x + 4f;
                    named = ScopeLabels.Place(p.x, -p.y, w, MapW, taken, out ScreenRect at);
                    if (named)
                    {
                        taken.Add(at);
                        o.Card.anchoredPosition = new Vector2(at.Left - p.x, -(at.Top + at.Bottom) / 2f - p.y);
                        o.Card.sizeDelta = new Vector2(w, 18f);
                    }
                }
                if (o.Card.gameObject.activeSelf != named) o.Card.gameObject.SetActive(named);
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
            Color near = new Color(HudB.Ink.r, HudB.Ink.g, HudB.Ink.b, 0.14f), far = new Color(HudB.Ink.r, HudB.Ink.g, HudB.Ink.b, 0f);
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

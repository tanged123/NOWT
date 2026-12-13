using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Style C overlay for the spawn map (the big map with no aircraft): the mod's kill feed top-left
    /// in place of the game's, and under it a list of your side's airbases (design "C · Airbase list").
    /// Clicking a row slides the map to that airbase without zooming and, when it has a free hangar,
    /// selects it exactly as clicking its map icon does (which opens the game's aircraft selection).
    /// Names, status and grid squares come from the game (SavedAirbase.DisplayName, hangars, GridLabels).
    /// </summary>
    internal static class SpawnScreen
    {
        private static readonly AccessTools.FieldRef<DynamicMap, Dictionary<Airbase, AirbaseMapIcon>> AirbaseIconsRef =
            AccessTools.FieldRefAccess<DynamicMap, Dictionary<Airbase, AirbaseMapIcon>>("airbaseIconLookup");
        private static readonly AccessTools.FieldRef<DynamicMap, Vector2> PositionOffsetRef =
            AccessTools.FieldRefAccess<DynamicMap, Vector2>("positionOffset");
        private static readonly AccessTools.FieldRef<DynamicMap, Vector2> StationaryOffsetRef =
            AccessTools.FieldRefAccess<DynamicMap, Vector2>("stationaryOffset");
        private static readonly AccessTools.FieldRef<DynamicMap, bool> FollowingCameraRef =
            AccessTools.FieldRefAccess<DynamicMap, bool>("followingCamera");

        private enum State { Selected, Ready, Full, Disabled }

        private class Row
        {
            public RectTransform rt;
            public SlantCard card;
            public SlantCard barCard;
            public Image chip;
            public string lastStatus;
            public TextMeshProUGUI grid, name, status;
            public Airbase airbase;
            public bool hover;
        }

        /// <summary>Pointer target for one row; reports hover and clicks back to the list.</summary>
        private class RowHit : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
        {
            public Row row;
            public void OnPointerEnter(PointerEventData e) { row.hover = true; hovered = row; }
            public void OnPointerExit(PointerEventData e) { row.hover = false; if (hovered == row) hovered = null; }
            public void OnPointerClick(PointerEventData e)
            {
                if (e.button == PointerEventData.InputButton.Left) Click(row.airbase);
            }
        }

        private const float RowH = 40f, RowGap = 5f, ListW = 360f, HeaderH = 44f;
        private const int MaxRows = 15;
        private static readonly Color Blue = new Color32(0x6C, 0xB8, 0xFF, 255);
        private static readonly Color Dim = new Color32(0x8D, 0x99, 0xA3, 255);

        public static bool Visible { get; private set; }

        private static GameObject root;
        private static KillLog killLog;
        private static RectTransform listRoot;
        private static TextMeshProUGUI countText;
        private static Image countChip;
        private static FeatherPanel shade;
        private static readonly List<Row> rows = new List<Row>();
        private static readonly List<Airbase> bases = new List<Airbase>();
        private static readonly Dictionary<Airbase, string> gridCache = new Dictionary<Airbase, string>();
        private static Row hovered;
        private static bool pressOnList;
        private static float nextRefresh;
        private static bool failed;

        // slide-to-airbase animation, in map units (global position * mapDisplayFactor)
        private static bool sliding;
        private static Vector2 slideTarget;
        private static float slideEnd;

        /// <summary>Right edge of the airbase list, in screen pixels; 0 when hidden.</summary>
        internal static float ListRight
        {
            get
            {
                if (!Visible || listRoot == null) return 0f;
                listRoot.GetWorldCorners(corners);
                return corners[2].x; // overlay canvas: world units are screen pixels
            }
        }
        private static readonly Vector3[] corners = new Vector3[4];

        /// <summary>True while a click or drag started on the list, so the map's mouse drag ignores it.</summary>
        internal static bool BlocksMapDrag => Visible && (hovered != null || pressOnList);

        public static void LateUpdate()
        {
            if (failed) return;
            try
            {
                if (!ShouldShow(out DynamicMap map, out FactionHQ hq))
                {
                    if (Visible) Hide();
                    return;
                }
                if (root == null) Build();
                if (!root.activeSelf) root.SetActive(true);
                if (!Visible) { nextRefresh = 0f; gridCache.Clear(); }
                Visible = true;

                if (Input.GetMouseButtonDown(0)) pressOnList = hovered != null;
                if (!Input.GetMouseButton(0)) pressOnList = false;

                killLog.Update();
                if (Time.unscaledTime >= nextRefresh)
                {
                    nextRefresh = Time.unscaledTime + 0.5f;
                    Collect(map, hq);
                }
                Draw(map);
                Slide(map);
            }
            catch (System.Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Spawn screen error, turning it off for this session: {e}");
                try { Hide(); } catch { /* ignore */ }
            }
        }

        private static bool ShouldShow(out DynamicMap map, out FactionHQ hq)
        {
            map = null;
            hq = null;
            if (!Plugin.Cfg.SpawnScreen.Value || !Plugin.Cfg.NewHud.Value) return false;
            if (!HudShare.Runs(Plugin.Cfg.KeepSpawnScreen) || !Plugin.AllowedHere()) return false;
            if (!DynamicMap.mapMaximized || GameplayUI.GameIsPaused) return false;
            if (GameManager.GetLocalAircraft(out Aircraft ac) && ac != null && !ac.disabled) return false;
            if (!GameManager.GetLocalHQ(out hq) || hq == null) return false;
            map = SceneSingleton<DynamicMap>.i;
            return map != null;
        }

        private static void Hide()
        {
            Visible = false;
            sliding = false;
            hovered = null;
            pressOnList = false;
            if (root != null) root.SetActive(false);
        }

        // ---------- data ----------

        private static void Collect(DynamicMap map, FactionHQ hq)
        {
            bases.Clear();
            foreach (var kv in AirbaseIconsRef(map))
            {
                Airbase a = kv.Key;
                if (a == null || a.SavedAirbase == null || a.CurrentHQ != hq) continue;
                bases.Add(a);
            }
            // spawnable first, then no hangars, then disabled; alphabetical inside each group (stable, no jumping)
            bases.Sort((x, y) =>
            {
                int c = Rank(x).CompareTo(Rank(y));
                return c != 0 ? c : string.Compare(Name(x), Name(y), System.StringComparison.OrdinalIgnoreCase);
            });
        }

        private static int Rank(Airbase a) => a.disabled ? 2 : a.AnyHangarsAvailable() ? 0 : 1;

        private static string Name(Airbase a)
        {
            string n = a.SavedAirbase?.DisplayName;
            return string.IsNullOrEmpty(n) ? a.name : n;
        }

        private static string Grid(DynamicMap map, Airbase a)
        {
            if (gridCache.TryGetValue(a, out string g)) return g;
            g = "";
            try
            {
                if (map.gridLabels != null && a.center != null) g = map.gridLabels.GetGridPosition(a.center.GlobalPosition()) ?? "";
            }
            catch { g = ""; }
            gridCache[a] = g;
            return g;
        }

        private static State StateOf(DynamicMap map, Airbase a)
        {
            if (a.disabled) return State.Disabled;
            if (!a.AnyHangarsAvailable()) return State.Full;
            if (AirbaseIconsRef(map).TryGetValue(a, out AirbaseMapIcon icon) && icon != null && map.selectedIcons.Contains(icon))
                return State.Selected;
            return State.Ready;
        }

        // ---------- clicking ----------

        private static void Click(Airbase a)
        {
            var map = SceneSingleton<DynamicMap>.i;
            if (a == null || map == null || a.center == null) return;
            Vector3 g = a.center.GlobalPosition().AsVector3() * map.mapDisplayFactor;
            slideTarget = new Vector2(g.x, g.z);
            sliding = true;
            slideEnd = Time.unscaledTime + 1f;
            if (a.AnyHangarsAvailable() && AirbaseIconsRef(map).TryGetValue(a, out AirbaseMapIcon icon) && icon != null)
                icon.ClickIcon(MapIcon.ClickSource.Mouse);
            nextRefresh = 0f;
        }

        /// <summary>
        /// The map draws itself at pos = -stationaryOffset - positionOffset (DynamicMap.UpdateMap), so the
        /// airbase is centred when pos = -target. Eased over a few frames; the map is told to redraw now.
        /// </summary>
        private static void Slide(DynamicMap map)
        {
            if (!sliding) return;
            Vector2 stationary = StationaryOffsetRef(map);
            Vector2 pos = -stationary - PositionOffsetRef(map);
            Vector2 goal = -slideTarget;
            float t = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);
            pos = Vector2.Lerp(pos, goal, t);
            if ((pos - goal).sqrMagnitude < 0.25f || Time.unscaledTime > slideEnd)
            {
                pos = goal;
                sliding = false;
            }
            Vector2 offset = -stationary - pos;
            if (offset == Vector2.zero) offset = new Vector2(0.001f, 0f); // zero would mean "follow the camera" again
            PositionOffsetRef(map) = offset;
            FollowingCameraRef(map) = false;
            map.mapLastUpdated = 0f; // redraw on the map's next Update instead of within 0.1 s
        }

        // ---------- drawing ----------

        private static void Build()
        {
            root = new GameObject("NOWT.SpawnScreen");
            Object.DontDestroyOnLoad(root);
            root.layer = 5;
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<MenuKit.AspectFit>(); // full 1080 height on ultrawide, full 1920 width on taller screens
            root.AddComponent<GraphicRaycaster>();

            Transform t = root.transform;
            killLog = new KillLog(t, new Vector2(30, -20));

            Vector2 tl = new Vector2(0, 1);
            listRoot = Ui.Place(Ui.Rect("AirbaseList", t), tl, tl, new Vector2(22, -240), new Vector2(ListW + 20, 900));

            // Backdrop behind the whole list: solid with rounded top corners, fading out just past the last row.
            var shadeRt = Ui.Place(Ui.Rect("Shade", listRoot), tl, tl, Vector2.zero, new Vector2(ListW + 20, 200));
            shade = shadeRt.gameObject.AddComponent<FeatherPanel>();
            shade.color = new Color(8 / 255f, 10 / 255f, 12 / 255f, 0.72f);
            shade.raycastTarget = false;

            // Header: flat title over an amber rule, no card, so it doesn't read as another row.
            RectTransform head = Ui.Place(Ui.Rect("Header", listRoot), tl, tl, new Vector2(6, -10), new Vector2(ListW + 8, 40));
            Image rule = Ui.Image(head, "Rule", Ui.Amber);
            Ui.Place(rule.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(ListW + 8, 2));
            rule.rectTransform.anchorMax = new Vector2(1, 0);
            rule.rectTransform.sizeDelta = new Vector2(0, 2);
            Image tick = Ui.Image(head, "Tick", Ui.Amber);
            Ui.Place(tick.rectTransform, Vector2.zero, Vector2.zero, new Vector2(4, 8), new Vector2(4, 22));
            TextMeshProUGUI title = Ui.Label(head, "Title", 26, Ui.CText, TextAlignmentOptions.BottomLeft, bold: true, outline: true);
            title.text = "<cspace=0.16em>AIRBASES</cspace>";
            Ui.Place(title.rectTransform, Vector2.zero, Vector2.zero, new Vector2(18, 6), new Vector2(170, 28));
            float titleW = title.GetPreferredValues(title.text).x;
            countChip = Ui.Image(head, "CountChip", Ui.Amber);
            Ui.Place(countChip.rectTransform, Vector2.zero, Vector2.zero, new Vector2(18 + titleW + 10, 9), new Vector2(26, 20));
            countText = Ui.Label(countChip.rectTransform, "Count", 13, Ui.CInk, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(countText.rectTransform);
            TextMeshProUGUI hint = Ui.Label(head, "Hint", 10, Ui.CDim, TextAlignmentOptions.BottomRight, bold: true);
            hint.text = "<cspace=0.1em>CLICK TO FOCUS</cspace>";
            Ui.Place(hint.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-4, 8), new Vector2(160, 16));
            Plugin.Log.LogInfo("Spawn screen built.");
        }

        private static Row MakeRow(int i)
        {
            var r = new Row();
            Vector2 tl = new Vector2(0, 1);
            r.rt = Ui.Place(Ui.Rect("Row" + i, listRoot), tl, tl, new Vector2(10, -(8 + HeaderH + 10) - i * (RowH + RowGap)), new Vector2(ListW, RowH));
            r.card = Ui.Slant(r.rt, "Card", Ui.CCard, Ui.CEdge, 2f);
            r.card.Slant = 0f; // straight rows (design: no tilt)
            Ui.Fill(r.card.rectTransform);
            r.card.raycastTarget = true; // the row's click and hover area
            r.card.gameObject.AddComponent<RowHit>().row = r;

            // left status bar
            var bar = Ui.Slant(r.rt, "Bar", Blue, Color.clear, 0f);
            bar.Slant = 0f;
            Ui.Place(bar.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(4, RowH));
            r.barCard = bar;

            r.grid = Ui.Label(r.rt, "Grid", 10, Ui.CDim, TextAlignmentOptions.MidlineLeft, bold: true);
            Ui.Place(r.grid.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18, -1), new Vector2(44, 20));
            r.name = Ui.Label(r.rt, "Name", 19, Ui.CText, TextAlignmentOptions.MidlineLeft, bold: true);
            r.name.rectTransform.anchorMin = new Vector2(0, 0);
            r.name.rectTransform.anchorMax = new Vector2(1, 1);
            r.name.rectTransform.offsetMin = new Vector2(64, 0);
            r.name.rectTransform.offsetMax = new Vector2(-104, -1);

            r.chip = Ui.Image(r.rt, "Chip", Blue);
            Ui.Place(r.chip.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-12, -1), new Vector2(80, 18));
            r.status = Ui.Label(r.chip.rectTransform, "Status", 10, Ui.CInk, TextAlignmentOptions.Center, bold: true);
            Ui.Fill(r.status.rectTransform);
            return r;
        }

        private static void Draw(DynamicMap map)
        {
            int n = Mathf.Min(bases.Count, MaxRows);
            float shadeH = 8 + HeaderH + 10 + Mathf.Max(n, 1) * (RowH + RowGap) - RowGap + 56f;
            if (!Mathf.Approximately(shade.rectTransform.sizeDelta.y, shadeH))
                shade.rectTransform.sizeDelta = new Vector2(ListW + 20, shadeH);
            string count = bases.Count.ToString();
            if (countText.text != count)
            {
                countText.text = count;
                countChip.rectTransform.sizeDelta = new Vector2(countText.GetPreferredValues(count).x + 14f, 20f);
            }
            for (int i = 0; i < n; i++)
            {
                if (i >= rows.Count) rows.Add(MakeRow(i));
                Row r = rows[i];
                Airbase a = bases[i];
                if (a == null) { r.rt.gameObject.SetActive(false); continue; }
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                if (r.airbase != a)
                {
                    r.airbase = a;
                    r.name.text = Name(a).ToUpperInvariant();
                    r.grid.text = Grid(map, a);
                }
                Style(r, StateOf(map, a));
            }
            for (int i = n; i < rows.Count; i++)
            {
                if (rows[i].rt.gameObject.activeSelf) rows[i].rt.gameObject.SetActive(false);
                rows[i].airbase = null;
                if (hovered == rows[i]) hovered = null;
                rows[i].hover = false;
            }
        }

        private static void Style(Row r, State s)
        {
            bool hover = r.hover && s == State.Ready;
            Color bg, edge, bar, name, chipBg, chipText;
            string status;
            switch (s)
            {
                case State.Selected:
                    bg = new Color(20 / 255f, 24 / 255f, 28 / 255f, 0.92f); edge = Ui.Amber; bar = Ui.Amber;
                    name = Ui.CText; chipBg = Ui.Amber; chipText = Ui.CInk; status = "SELECTED";
                    break;
                case State.Full:
                    bg = new Color(12 / 255f, 16 / 255f, 20 / 255f, 0.60f); edge = new Color(0.95f, 0.96f, 0.97f, 0.10f);
                    bar = new Color(0.95f, 0.96f, 0.97f, 0.25f); name = Dim; chipBg = new Color(0.95f, 0.96f, 0.97f, 0.10f);
                    chipText = Dim; status = "NO HANGARS";
                    break;
                case State.Disabled:
                    bg = new Color(12 / 255f, 16 / 255f, 20 / 255f, 0.60f); edge = Ui.Orange.WithAlphaC(0.45f); bar = Ui.Orange;
                    name = Dim; chipBg = Ui.Orange.WithAlphaC(0.18f); chipText = Ui.Orange; status = "DISABLED";
                    break;
                default:
                    bg = hover ? new Color(44 / 255f, 50 / 255f, 56 / 255f, 0.92f) : Ui.CCard;
                    edge = hover ? new Color(0.95f, 0.96f, 0.97f, 0.55f) : Ui.CEdge;
                    bar = Blue; name = Ui.CText; chipBg = Blue.WithAlphaC(0.22f); chipText = Blue; status = "READY";
                    break;
            }
            if (s != State.Ready && s != State.Selected && r.hover) bg = Color.Lerp(bg, new Color(44 / 255f, 50 / 255f, 56 / 255f, 0.8f), 0.5f);

            r.card.color = bg;
            r.card.Edge = edge;
            r.barCard.color = bar;
            r.name.color = name;
            r.chip.color = chipBg;
            r.status.color = chipText;
            if (r.lastStatus != status)
            {
                r.lastStatus = status;
                r.status.text = $"<cspace=0.08em>{status}</cspace>";
                float w = r.status.GetPreferredValues(r.status.text).x + 14f;
                r.chip.rectTransform.sizeDelta = new Vector2(w, 18f);
            }
        }
    }

    /// <summary>
    /// Backdrop panel: rounded top corners, solid colour down to Feather px above the bottom, then
    /// fading to clear (design: solid until 24px past the last row, then 0.72 → 0.35 at -16px → 0).
    /// </summary>
    internal class FeatherPanel : MaskableGraphic
    {
        public float Radius = 12f, Feather = 32f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            float rad = Mathf.Min(Radius, r.width / 2f, r.height / 2f);
            float feather = Mathf.Min(Feather, r.height - rad);
            float solidBottom = r.yMin + feather;
            Color c = color, mid = color, clear = color;
            mid.a *= 0.35f / 0.72f;
            clear.a = 0f;

            // solid part: convex outline (rounded top, flat bottom) filled as a fan from its centre
            var pts = new System.Collections.Generic.List<Vector2>();
            pts.Add(new Vector2(r.xMin, solidBottom));
            const int seg = 8;
            for (int i = 0; i <= seg; i++) // top-left corner, 180° → 90°
            {
                float a = Mathf.PI - i * (Mathf.PI / 2f) / seg;
                pts.Add(new Vector2(r.xMin + rad + Mathf.Cos(a) * rad, r.yMax - rad + Mathf.Sin(a) * rad));
            }
            for (int i = 0; i <= seg; i++) // top-right corner, 90° → 0°
            {
                float a = Mathf.PI / 2f - i * (Mathf.PI / 2f) / seg;
                pts.Add(new Vector2(r.xMax - rad + Mathf.Cos(a) * rad, r.yMax - rad + Mathf.Sin(a) * rad));
            }
            pts.Add(new Vector2(r.xMax, solidBottom));
            int centre = vh.currentVertCount;
            vh.AddVert(new Vector3(r.center.x, (solidBottom + r.yMax) / 2f), c, Vector2.zero);
            for (int i = 0; i < pts.Count; i++) vh.AddVert(pts[i], c, Vector2.zero);
            for (int i = 0; i < pts.Count; i++)
                vh.AddTriangle(centre, centre + 1 + i, centre + 1 + (i + 1) % pts.Count);

            // feather: two strips, solid → 35/72 halfway → clear at the bottom
            float half = r.yMin + feather / 2f;
            Strip(vh, r.xMin, r.xMax, solidBottom, half, c, mid);
            Strip(vh, r.xMin, r.xMax, half, r.yMin, mid, clear);
        }

        private static void Strip(VertexHelper vh, float x0, float x1, float yTop, float yBot, Color top, Color bot)
        {
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, yTop), top, Vector2.zero);
            vh.AddVert(new Vector3(x1, yTop), top, Vector2.zero);
            vh.AddVert(new Vector3(x1, yBot), bot, Vector2.zero);
            vh.AddVert(new Vector3(x0, yBot), bot, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }

    internal static class ColorExt
    {
        public static Color WithAlphaC(this Color c, float a) { c.a = a; return c; }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using F = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// The spawn map (the big map with no aircraft) in the Sortie neon look, from the NOWT Screens board
    /// "Spawn map · Select airbase" (board px x 1.4 on this 1920x1080 canvas):
    /// your side's airbases on the left, the game's own map moved into a lit box in the middle, the picked
    /// base with its hangar counts on the right, and under it the game's map panels as tabs (mission and
    /// objectives, both sides' figures, map options). The world stays clear behind the boxes.
    /// Picking a base works as clicking its map icon does (GameplayUI.SelectAirbase); TO HANGAR presses the
    /// game's own Select Aircraft (GameplayUI.SelectAircraft). The game's MFD buttons, clock and airbase
    /// prompt are hidden while this shows. Everything shown is read from the game.
    /// </summary>
    internal static class SpawnScreen
    {
        // ---------- game fields ----------

        private static readonly AccessTools.FieldRef<DynamicMap, Dictionary<Airbase, AirbaseMapIcon>> AirbaseIconsRef =
            AccessTools.FieldRefAccess<DynamicMap, Dictionary<Airbase, AirbaseMapIcon>>("airbaseIconLookup");
        private static readonly AccessTools.FieldRef<DynamicMap, Vector2> PositionOffsetRef =
            AccessTools.FieldRefAccess<DynamicMap, Vector2>("positionOffset");
        private static readonly AccessTools.FieldRef<DynamicMap, Vector2> StationaryOffsetRef =
            AccessTools.FieldRefAccess<DynamicMap, Vector2>("stationaryOffset");
        private static readonly AccessTools.FieldRef<DynamicMap, bool> FollowingCameraRef =
            AccessTools.FieldRefAccess<DynamicMap, bool>("followingCamera");
        private static readonly FieldInfo HomeAirbaseF = AccessTools.Field(typeof(GameplayUI), "homeAirbase");
        private static readonly FieldInfo SelectPanelF = AccessTools.Field(typeof(GameplayUI), "selectAirbasePanel");
        private static readonly FieldInfo MfdTimeF = AccessTools.Field(typeof(VirtualMFD), "missionTime");

        public static bool Visible { get; private set; }

        /// <summary>Right edge of the airbase list, in screen pixels; 0 when hidden (Ground Control's CMD button moves past it).</summary>
        internal static float ListRight
        {
            get
            {
                if (!Visible || leftBox == null) return 0f;
                leftBox.GetWorldCorners(corners);
                return corners[2].x; // overlay canvas: world units are screen pixels
            }
        }
        private static readonly Vector3[] corners = new Vector3[4];

        /// <summary>True while the pointer is on one of the panels (or a press started there), so the map's mouse drag ignores it.</summary>
        internal static bool BlocksMapDrag => Visible && (overPanel || pressOnPanel);

        // ---------- layout (board px x 1.4) ----------

        private const float X0 = 34, Top = 106, MapS = 864, Bot = Top + MapS, FootY = 994, FootH = 56;
        private const float LeftX = X0, HeadW = 700;
        // the map is as tall as fits; a wider screen's extra goes to the two side columns, half each
        private static float R => MenuKit.Wide - 34;
        private static float LeftW => 448 + MenuKit.Extra / 2f;
        private static float MapX => LeftX + LeftW + 34;
        private static float RightX => MapX + MapS + 34;
        private static float RightW => R - RightX;
        private const float DetH = 364, TabY = Top + DetH + 22, TabH = Bot - TabY;
        private const float RowH = 62, PanelY = 64, PanelH = TabH - PanelY - 44;
        private static float RowW => LeftW - 32 - 12;
        private static float PanelW => RightW - 40;
        private static readonly string[] CountLabels = { "HELIPADS", "REVETMENTS", "MEDIUM HANGARS", "HEAVY SHELTERS", "CARRIER SPOTS", "WARHEADS" };
        private static readonly string[] CountShort = { "HPAD", "REV", "HGR-M", "HGR-H", "SHIP", "WHD" };
        private static readonly string[] Views = { "FORCES", "PLAYERS", "AIRBASES", "RESERVES", "LOSSES", "VALUE", "MANPOWER" };
        private static readonly string[] MapOpts = { "Objectives", "Target info", "Jamming", "Pilot icons", "Grid labels", "Airbase icons" };
        private static readonly string[] Tips = { "NONE", "INFO", "AMMO", "ORDER" };

        // ---------- state ----------

        private enum State { Ready, Full, Disabled }

        private class BaseInfo
        {
            public Airbase airbase;
            public bool air; // the test range's air start, by way of this base's hangars
            public string name, grid;
            public State state;
            public readonly int[] counts = new int[6];
        }

        private static readonly List<BaseInfo> bases = new List<BaseInfo>();
        private static readonly Dictionary<Airbase, string> gridCache = new Dictionary<Airbase, string>();
        private static FactionHQ hq, enemy;
        private static Airbase home;
        private static int tab, view;
        private static bool overPanel, pressOnPanel, failed, mapMoved, gameBitsHidden;
        private static float nextRefresh;
        private static VirtualMFD mfd;
        private static AircraftSelectionMenu gameMenu;

        // slide-to-airbase animation, in map units (global position * mapDisplayFactor)
        private static bool sliding;
        private static Vector2 slideTarget;
        private static float slideEnd;

        // ---------- UI ----------

        private static GameObject root;
        private static RectTransform frame, leftBox, mapBox, mapOverlay, detBox, tabBox, rowContent;
        private static TextMeshProUGUI crumb, crumbTitle, clock, prompt, listCount, mapGrid;
        private static TextMeshProUGUI detStatus, detName, detGrid;
        private static readonly TextMeshProUGUI[] detVals = new TextMeshProUGUI[6];
        private static readonly TextMeshProUGUI[] cardVals = new TextMeshProUGUI[6];
        private static RectTransform headRight, ring, card;
        private static Image airTag;
        private static TextMeshProUGUI airTagText;
        private static Hit airTagHit;
        private static HangarScreen.SBtn goBtn;
        private static readonly List<Row> rows = new List<Row>();
        private static readonly List<TabBtn> tabs = new List<TabBtn>();
        private static readonly RectTransform[] panels = new RectTransform[4];

        private class Row { public Image bg, line; public Neon neon; public TextMeshProUGUI grid, name, status; public Hit hit; public BaseInfo info; }
        private class TabBtn { public Image bg, under; public TextMeshProUGUI label; public Hit hit; }
        private class Seg { public Image bg; public Neon neon; public TextMeshProUGUI label; public Hit hit; }

        public static void LateUpdate()
        {
            if (failed) return;
            try
            {
                if (!ShouldShow(out DynamicMap map))
                {
                    if (Visible) Hide();
                    return;
                }
                if (root == null) Build();
                if (!root.activeSelf) root.SetActive(true);
                if (!Visible) { nextRefresh = 0f; gridCache.Clear(); }
                Visible = true;

                Vector3 mouse = Input.mousePosition;
                overPanel = Over(leftBox, mouse) || Over(detBox, mouse) || Over(tabBox, mouse) || Over(headRight, mouse) || Over(goBtn.rt, mouse)
                    || Over(airTag.rectTransform, mouse);
                if (Input.GetMouseButtonDown(0)) pressOnPanel = overPanel;
                if (!Input.GetMouseButton(0)) pressOnPanel = false;

                HideGameBits(true);
                FitMap(map);
                home = HomeAirbase();
                if (Time.unscaledTime >= nextRefresh)
                {
                    nextRefresh = Time.unscaledTime + 0.5f;
                    Collect(map);
                    RefreshHeader();
                    RefreshPanel(map);
                }
                Draw(map);
                Slide(map);
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) GoHangar();
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Spawn screen error, turning it off for this session: {e}");
                try { Hide(); } catch { /* ignore */ }
            }
        }

        private static bool ShouldShow(out DynamicMap map)
        {
            map = null;
            if (!Plugin.Cfg.SpawnScreen.Value || !Plugin.Cfg.NewHud.Value) return false;
            if (ModCompat.UiPlus.OwnsHud || !Plugin.AllowedHere()) return false;
            if (!DynamicMap.mapMaximized || GameplayUI.GameIsPaused) return false;
            if (GameManager.GetLocalAircraft(out Aircraft ac) && ac != null && !ac.disabled) return false;
            if (!GameManager.GetLocalHQ(out hq) || hq == null) return false;
            if (HangarScreen.Visible) return false;
            if (gameMenu != null && gameMenu.isActiveAndEnabled) return false; // the game's own aircraft menu (NOWT hangar off)
            map = SceneSingleton<DynamicMap>.i;
            return map != null;
        }

        private static void Hide()
        {
            Visible = false;
            sliding = false;
            overPanel = pressOnPanel = false;
            if (root != null) root.SetActive(false);
            RestoreMap();
            HideGameBits(false);
        }

        private static bool Over(RectTransform rt, Vector3 mouse) =>
            rt != null && rt.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rt, mouse, null);

        // ---------- the game's own pieces ----------

        /// <summary>Hides (or gives back) the game's MFD side buttons and screens, its mission clock and its airbase prompt.</summary>
        private static void HideGameBits(bool hide)
        {
            if (!hide && !gameBitsHidden) return;
            gameBitsHidden = hide;
            if (mfd == null) mfd = UnityEngine.Object.FindObjectOfType<VirtualMFD>();
            GameplayUI ui = SceneSingleton<GameplayUI>.i;
            if (hide)
            {
                if (mfd != null)
                {
                    mfd.ToggleAllButtons(false);
                    mfd.HideAllLeftScreens();
                    mfd.HideAllRightScreens();
                    if (MfdTimeF?.GetValue(mfd) is TMP_Text time && time.transform.parent != null && time.transform.parent.gameObject.activeSelf)
                        time.transform.parent.gameObject.SetActive(false);
                }
                if (ui != null && SelectPanelF?.GetValue(ui) is GameObject panel && panel.activeSelf) panel.SetActive(false);
            }
            else
            {
                // the game turns its clock back on by itself; the buttons and prompt come back only while the map is still up
                if (DynamicMap.mapMaximized)
                {
                    if (mfd != null) mfd.ToggleAllButtons(true);
                    if (ui != null && !(GameManager.GetLocalAircraft(out Aircraft ac) && ac != null && !ac.disabled)) ui.ShowSelectAirbase();
                }
            }
        }

        private static Airbase HomeAirbase()
        {
            var ui = SceneSingleton<GameplayUI>.i;
            var a = ui != null ? HomeAirbaseF?.GetValue(ui) as Airbase : null;
            return a != null && a.CurrentHQ == hq ? a : null;
        }

        /// <summary>
        /// Moves the game's map into the lit box: its background square scaled to fill the box and centred on it.
        /// The map sets its own position and scale only when it opens (DynamicMap.Maximize), so this holds.
        /// </summary>
        private static void FitMap(DynamicMap map)
        {
            if (map.mapBackground == null || map.maximizedMapAnchor == null) return;
            Camera cam = MapCamera(map);
            RectTransform bg = map.mapBackground.rectTransform;
            Rect want = ScreenRect(mapBox, null);
            want = new Rect(want.x + 3f, want.y + 3f, want.width - 6f, want.height - 6f);
            Rect have = ScreenRect(bg, cam);
            if (have.width < 1f || want.width < 1f) return;
            float s = want.width / have.width;
            if (Mathf.Abs(s - 1f) > 0.001f)
            {
                map.transform.localScale *= s;
                have = ScreenRect(bg, cam);
            }
            if ((have.center - want.center).sqrMagnitude > 0.25f
                && RectTransformUtility.ScreenPointToWorldPointInRectangle(map.maximizedMapAnchor, want.center, cam, out Vector3 to)
                && RectTransformUtility.ScreenPointToWorldPointInRectangle(map.maximizedMapAnchor, have.center, cam, out Vector3 from))
                map.transform.position += to - from;
            mapMoved = true;
        }

        /// <summary>Puts the map back where the game keeps it, if it's still open (the hangar, or a setting turned this screen off).</summary>
        private static void RestoreMap()
        {
            if (!mapMoved) return;
            mapMoved = false;
            var map = SceneSingleton<DynamicMap>.i;
            if (map == null || !DynamicMap.mapMaximized || map.maximizedMapAnchor == null) return;
            map.transform.localScale = Vector3.one;
            map.transform.position = map.maximizedMapAnchor.position;
        }

        private static Camera MapCamera(DynamicMap map)
        {
            Canvas c = map.maximizedMapCanvas;
            return c != null && c.renderMode != RenderMode.ScreenSpaceOverlay ? c.worldCamera : null;
        }

        private static Rect ScreenRect(RectTransform rt, Camera cam)
        {
            rt.GetWorldCorners(corners);
            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        // ---------- data ----------

        private static void Collect(DynamicMap map)
        {
            bases.Clear();
            foreach (var kv in AirbaseIconsRef(map))
            {
                Airbase a = kv.Key;
                if (a == null || a.SavedAirbase == null || a.CurrentHQ != hq) continue;
                var b = new BaseInfo { airbase = a, name = Name(a), grid = Grid(map, a) };
                b.state = a.disabled ? State.Disabled : a.AnyHangarsAvailable() ? State.Ready : State.Full;
                Count(a, b.counts);
                bases.Add(b);
            }
            // spawnable first, then no hangars, then disabled; alphabetical inside each group (stable, no jumping)
            bases.Sort((x, y) =>
            {
                int c = x.state.CompareTo(y.state);
                return c != 0 ? c : string.Compare(x.name, y.name, StringComparison.OrdinalIgnoreCase);
            });
            Airbase hangars = TestRange.Active ? AirStart.Hangars(bases.Where(b => b.state == State.Ready).Select(b => b.airbase)) : null;
            if (hangars != null)
                bases.Insert(0, new BaseInfo { airbase = hangars, air = true, name = AirStart.Name, grid = map.gridLabels != null ? map.gridLabels.GetGridPosition(AirStart.At) ?? "" : "" });
            enemy = null;
            foreach (FactionHQ h in FactionRegistry.GetAllHQs())
                if (h != null && h != hq) { enemy = h; break; }
            // The game puts its menu straight on this canvas. Searching the whole scene for it took 17 ms, twice a second.
            Canvas canvas = SceneSingleton<GameplayUI>.i?.gameplayCanvas;
            if (gameMenu == null && canvas != null) gameMenu = canvas.GetComponentInChildren<AircraftSelectionMenu>();
        }

        /// <summary>Usable hangars by kind and the base's warheads, counted as the game's airbase panel counts them.</summary>
        private static void Count(Airbase a, int[] c)
        {
            Array.Clear(c, 0, c.Length);
            if (a.hangars != null)
                foreach (Hangar h in a.hangars)
                {
                    if (h == null || h.Disabled || h.attachedUnit == null || h.attachedUnit.definition == null) continue;
                    switch (h.attachedUnit.definition.code)
                    {
                        case "HPAD": c[0]++; break;
                        case "REV": c[1]++; break;
                        case "HGR-M": c[2]++; break;
                        case "HGR-H": c[3]++; break;
                        case "SHP": c[4]++; break;
                    }
                }
            c[5] = a.GetWarheads();
        }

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

        private static string Status(State s) => s == State.Ready ? "READY" : s == State.Full ? "NO HANGARS" : "DISABLED";
        private static Color StatusColor(State s) => s == State.Ready ? Neon.Green : s == State.Full ? S.Dim : S.Red;
        private static string Tag(FactionHQ h) => h != null && h.faction != null && !string.IsNullOrEmpty(h.faction.factionTag) ? h.faction.factionTag.ToUpperInvariant() : "-";

        // ---------- actions ----------

        private static void Click(BaseInfo b)
        {
            Airbase a = b.airbase;
            var map = SceneSingleton<DynamicMap>.i;
            if (a == null || map == null || a.center == null) return;
            Vector3 g = (b.air ? AirStart.At : a.center.GlobalPosition()).AsVector3() * map.mapDisplayFactor;
            slideTarget = new Vector2(g.x, g.z);
            sliding = true;
            slideEnd = Time.unscaledTime + 1f;
            // picking: exactly what clicking the base's map icon does (sets the game's home airbase)
            if (a.AnyHangarsAvailable() && AirbaseIconsRef(map).TryGetValue(a, out AirbaseMapIcon icon) && icon != null)
                icon.ClickIcon(MapIcon.ClickSource.Mouse);
            if (b.air) AirStart.Pick(); // after the icon's click, which picks the base itself
            nextRefresh = 0f;
        }

        private static bool Picked(BaseInfo b) => b.airbase == home && b.air == AirStart.On;

        private static bool CanGo => home != null && !home.disabled && home.AnyHangarsAvailable() && GameManager.gameResolution != GameResolution.Defeat;

        /// <summary>The game's own Select Aircraft button.</summary>
        private static void GoHangar()
        {
            if (!CanGo) return;
            SceneSingleton<GameplayUI>.i?.SelectAircraft();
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

        // ---------- build ----------

        private static void Build()
        {
            root = MenuKit.Canvas("NOWT.SpawnScreen", 100);
            frame = Ui.Place(Ui.Rect("Frame", root.transform), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(MenuKit.Wide, 1080));
            Transform t = frame;

            // the world stays clear behind the boxes; clicks beside them still reach the game's map
            MenuKit.Strips(t, 82, FootY - 12);

            BuildHeader(t);
            BuildList(t);
            BuildMapBox(t);
            BuildDetail(t);
            BuildPanels(t);
            BuildFooter(t);
            SelectTab(0);
            Plugin.Log.LogInfo("Spawn screen built.");
        }

        private static void BuildHeader(Transform t)
        {
            crumb = SS.W(t, "Crumb", 13, S.Dim, X0, 22, 900, 50, TextAlignmentOptions.MidlineLeft, 0.1f);
            crumbTitle = SS.W(t, "CrumbTitle", 13, S.Gold, X0, 22, 600, 50, TextAlignmentOptions.MidlineLeft, 0.1f);
            crumbTitle.text = "SELECT AIRBASE";
            clock = SS.W(t, "Clock", 20, S.White, MenuKit.Wide / 2f - 200, 22, 400, 50, TextAlignmentOptions.Center, 0.16f);
            headRight = MenuKit.TL(t, "Side", R - HeadW, 22, HeadW, 50);
            NeonRule.Add(t, X0, 80, R - X0);
        }

        private static void BuildList(Transform t)
        {
            Image box = SS.NBox(t, "Airbases", LeftX, Top, LeftW, MapS, out _, SS.Cut);
            box.raycastTarget = true;
            leftBox = box.rectTransform;
            SS.W(leftBox, "Title", 17, S.White, 22, 18, 300, 40).text = "AIRBASES";
            listCount = SS.W(leftBox, "Count", 11, S.Dim, LeftW - 22 - 200, 18, 200, 40, TextAlignmentOptions.MidlineRight, 0.18f);

            Image vp = MenuKit.Box(leftBox, "Viewport", 16, 76, LeftW - 32, MapS - 76 - 130, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            rowContent = MenuKit.TL(vp.transform, "Rows", 0, 0, LeftW - 32, 0);
            var sr = vp.gameObject.AddComponent<ScrollRect>();
            sr.content = rowContent;
            sr.viewport = vp.rectTransform;
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = RowH;

            var note = SS.P(leftBox, "Note", 16, S.Faint, 22, MapS - 120, LeftW - 44 - 40, 60);
            note.text = "Click a base to centre the map on it and pick it. Only your side's bases are listed.";
        }

        private static Row MakeRow()
        {
            var r = new Row();
            r.bg = MenuKit.Box(rowContent, "Row", 2, 0, RowW, RowH, Color.clear);
            r.neon = Neon.Add(r.bg.transform, true, behind: true); // gold tube round the picked base
            r.neon.enabled = false;
            r.line = MenuKit.Box(r.bg.transform, "Line", 0, RowH - 1, RowW, 1, SS.RowLine);
            r.grid = SS.W(r.bg.transform, "Grid", 11, S.Dim, 16, 0, 60, RowH, TextAlignmentOptions.MidlineLeft, 0.08f);
            r.name = SS.L(r.bg.transform, "Name", 22, S.Body, 84, 0, RowW - 84 - 130, RowH);
            r.name.overflowMode = TextOverflowModes.Ellipsis;
            r.name.enableWordWrapping = false;
            r.status = SS.W(r.bg.transform, "Status", 11, Neon.Green, RowW - 16 - 130, 0, 130, RowH, TextAlignmentOptions.MidlineRight, 0.12f);
            Row rr = r;
            r.hit = MenuKit.Hit(r.bg, () => { if (rr.info != null) Click(rr.info); });
            rows.Add(r);
            return r;
        }

        private static void BuildMapBox(Transform t)
        {
            Image box = SS.NBox(t, "MapFrame", MapX, Top, MapS, MapS, out _, fill: Color.clear);
            box.raycastTarget = false; // clicks, drags and the wheel go through to the game's map
            mapBox = box.rectTransform;
            mapOverlay = MenuKit.TL(mapBox, "Overlay", 0, 0, MapS, MapS);
            mapOverlay.gameObject.AddComponent<RectMask2D>();

            // gold ring round the picked base's map icon
            var ringImg = Ui.Rect("Ring", mapOverlay).gameObject.AddComponent<RawImage>();
            ringImg.texture = RingTexture();
            ringImg.color = Neon.Gold;
            ringImg.raycastTarget = false;
            ring = ringImg.rectTransform;
            ring.anchorMin = ring.anchorMax = ring.pivot = new Vector2(0.5f, 0.5f);
            ring.sizeDelta = new Vector2(96, 96);

            // the picked base's hangar counts beside it, as the game's map tooltip shows them
            Image c = SS.NBox(mapOverlay, "Card", 0, 0, 190, 6 * 26 + 20, out Neon cn, fill: new Color(10 / 255f, 12 / 255f, 14 / 255f, 0.92f));
            c.raycastTarget = false;
            cn.SetTube(Neon.Green, Neon.GreenCore, 0.6f);
            card = c.rectTransform;
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.pivot = new Vector2(0f, 1f);
            for (int i = 0; i < 6; i++)
            {
                SS.W(card, "K", 10, S.Dim, 14, 10 + i * 26, 110, 26, TextAlignmentOptions.MidlineLeft, 0.12f).text = CountShort[i];
                cardVals[i] = SS.L(card, "V", 19, S.White, 190 - 14 - 60, 10 + i * 26, 60, 26, TextAlignmentOptions.MidlineRight);
            }
            // the test range's air start: a tag to click, where the bases have the game's icons
            airTag = MenuKit.Box(mapOverlay, "AirStart", 0, 0, 104, 26, new Color(10 / 255f, 12 / 255f, 14 / 255f, 0.92f));
            airTag.rectTransform.anchorMin = airTag.rectTransform.anchorMax = airTag.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            airTagText = SS.W(airTag.transform, "Text", 11, Neon.Green, 0, 0, 104, 26, TextAlignmentOptions.Center, 0.1f);
            airTagText.text = "AIR START";
            airTagHit = MenuKit.Hit(airTag, () => { if (bases.Count > 0 && bases[0].air) Click(bases[0]); });
            airTag.gameObject.SetActive(false);

            mapGrid = SS.W(mapBox, "Grid", 12, S.Dim, MapS - 16 - 200, MapS - 14 - 28, 200, 28, TextAlignmentOptions.MidlineRight, 0.18f);
        }

        /// <summary>A white ring with a soft glow both ways (tinted gold by the RawImage).</summary>
        private static Texture2D RingTexture()
        {
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f)); // 0..90
                    float core = Mathf.Clamp01(1f - Mathf.Abs(d - 46f) / 2.5f);
                    float glow = Mathf.Clamp01(1f - Mathf.Abs(d - 46f) / 14f);
                    float a = Mathf.Max(core, glow * glow * 0.45f);
                    px[y * N + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels(px);
            tex.Apply();
            UnityEngine.Object.DontDestroyOnLoad(tex);
            return tex;
        }

        private static void BuildDetail(Transform t)
        {
            Image box = SS.NBox(t, "Base", RightX, Top, RightW, DetH, out _);
            box.raycastTarget = true;
            detBox = box.rectTransform;
            SS.W(detBox, "Lbl", 11, S.Dim, 20, 14, 250, 30, TextAlignmentOptions.MidlineLeft, 0.18f).text = "HOME AIRBASE";
            detStatus = SS.W(detBox, "Status", 11, Neon.Green, RightW - 20 - 220, 14, 220, 30, TextAlignmentOptions.MidlineRight, 0.18f);
            detName = SS.W(detBox, "Name", 18, S.Gold, 20, 46, RightW - 40, 32);
            detName.overflowMode = TextOverflowModes.Ellipsis;
            detGrid = SS.W(detBox, "Grid", 11, S.Dim, 20, 78, 300, 26, TextAlignmentOptions.MidlineLeft, 0.18f);
            for (int i = 0; i < 6; i++)
            {
                float y = 110 + i * 40;
                SS.W(detBox, "K", 11, S.Dim, 20, y, 300, 40, TextAlignmentOptions.MidlineLeft, 0.18f).text = CountLabels[i];
                detVals[i] = SS.L(detBox, "V", 22, S.White, RightW - 20 - 100, y, 100, 40, TextAlignmentOptions.MidlineRight);
                MenuKit.Box(detBox, "Line", 20, y + 39, RightW - 40, 1, SS.RowLine);
            }
        }

        private static void BuildFooter(Transform t)
        {
            prompt = SS.W(t, "Prompt", 14, S.Body, X0, FootY, 500, FootH, TextAlignmentOptions.MidlineLeft, 0.14f);
            goBtn = HangarScreen.MakeBtn(t, "Go", 0, FootY, FootH, "TO HANGAR ›", true, GoHangar, size: 15f, shape: HangarScreen.Shape.Next);
            float gw = goBtn.rt.sizeDelta.x;
            MenuKit.Move(goBtn.rt, R - gw, FootY, gw, FootH);
            RectTransform hints = MenuKit.TL(t, "Hints", 0, FootY, 10, FootH);
            float hx = 0;
            foreach (var (key, what) in new[] { ("DRAG", "PAN"), ("WHEEL", "ZOOM"), ("ENTER", "HANGAR"), ("ESC", "MENU") })
                hx = KeyHint(hints, hx, key, what) + 30;
            hx -= 30;
            MenuKit.Move(hints, (MenuKit.Wide - hx) / 2f, FootY, hx, FootH);
        }

        /// <summary>A key cap in a dim tube with its action after it; returns the right edge.</summary>
        private static float KeyHint(Transform p, float x, string key, string what)
        {
            Image cap = SS.NBtn(p, "Cap", x, 13, 40, 30, out Neon n);
            n.SetTube(S.Edge, S.Edge, 0f);
            var k = SS.W(cap.transform, "Key", 11, S.White, 0, 0, 40, 30, TextAlignmentOptions.Center, 0.08f);
            k.text = key;
            float kw = Mathf.Max(40f, S.Width(k) + 22f);
            cap.rectTransform.sizeDelta = new Vector2(kw, 30);
            k.rectTransform.sizeDelta = new Vector2(kw, 30);
            var l = SS.W(p, "What", 12, S.Dim, x + kw + 10, 0, 300, 56, TextAlignmentOptions.MidlineLeft, 0.18f);
            l.text = what;
            return x + kw + 10 + S.Width(l);
        }

        // ---------- the map panels (tabs) ----------

        private static RectTransform misContent;
        private static TextMeshProUGUI misEsc, misName, misDesc, misTime, misObjLbl;
        private static readonly List<ObjRow> objRows = new List<ObjRow>();
        private static readonly List<PosRow> posRows = new List<PosRow>();
        private static readonly HashSet<Objective> closed = new HashSet<Objective>();
        private static readonly List<Objective> seenObjectives = new List<Objective>();
        private static readonly List<MissionPosition.PositionResult> posCache = new List<MissionPosition.PositionResult>();

        private class ObjRow { public Image bg, line; public TextMeshProUGUI caret, name, state, pct; public Hit hit; public Objective obj; }
        private class PosRow { public Image bg; public TextMeshProUGUI type, grid, dist; public Hit hit; public GlobalPosition pos; }

        private static TextMeshProUGUI facName, facSide;
        private static readonly TextMeshProUGUI[] facVals = new TextMeshProUGUI[3];
        private static readonly List<Seg> viewChips = new List<Seg>();
        private static RectTransform facListContent;
        private static readonly List<(TextMeshProUGUI k, TextMeshProUGUI v, TextMeshProUGUI v2, Image line)> facRows = new List<(TextMeshProUGUI, TextMeshProUGUI, TextMeshProUGUI, Image)>();

        private static readonly List<(Seg off, Seg on)> optSegs = new List<(Seg, Seg)>();
        private static readonly List<Seg> tipSegs = new List<Seg>();
        private static readonly List<Seg> sizeSegs = new List<Seg>();

        private static void BuildPanels(Transform t)
        {
            Image box = SS.NBox(t, "Panels", RightX, TabY, RightW, TabH, out _, SS.Cut);
            box.raycastTarget = true;
            tabBox = box.rectTransform;
            MenuKit.Box(tabBox, "TabRule", 14, 52, RightW - 28, 1, Neon.Faint(0.55f));
            for (int i = 0; i < 4; i++)
            {
                var b = new TabBtn();
                b.bg = MenuKit.Box(tabBox, "Tab", 0, 10, 60, 42, Color.clear);
                b.label = SS.W(b.bg.transform, "T", 13, S.Dim, 0, 0, 60, 42, TextAlignmentOptions.Center, 0.12f);
                b.under = MenuKit.Box(b.bg.transform, "Under", 0, 38, 60, 4, S.Gold); // the picked tab's gold underline
                b.under.raycastTarget = false;
                int idx = i;
                b.hit = MenuKit.Hit(b.bg, () => SelectTab(idx));
                tabs.Add(b);
                panels[i] = MenuKit.TL(tabBox, "Panel" + i, 20, PanelY, PanelW, PanelH);
            }
            BuildMission(panels[0]);
            BuildFaction(panels[1]); // BDF and PALA share one panel: it shows whichever tab is picked
            BuildMapOptions(panels[3]);
        }

        private static void SelectTab(int i)
        {
            tab = i;
            for (int k = 0; k < 4; k++)
            {
                bool show = k == i || (k == 1 && i == 2);
                if (panels[k].gameObject.activeSelf != show) panels[k].gameObject.SetActive(show);
            }
            nextRefresh = 0f;
        }

        private static void LayoutTabs()
        {
            string[] names = { "MIS", Tag(hq), Tag(enemy), "MAP" };
            float x = 12;
            for (int i = 0; i < 4; i++)
            {
                TabBtn b = tabs[i];
                Ui.SetText(b.label, names[i]);
                float w = S.Width(b.label) + 24f;
                MenuKit.Move(b.bg.rectTransform, x, 10, w, 42);
                b.label.rectTransform.sizeDelta = new Vector2(w, 42);
                b.under.rectTransform.sizeDelta = new Vector2(w, 4);
                b.label.color = i == tab ? S.Gold : b.hit.hover ? S.White : S.Dim;
                x += w;
            }
        }

        private static void BuildMission(RectTransform p)
        {
            Image vp = MenuKit.Box(p, "Viewport", 0, 0, PanelW, PanelH, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            misContent = MenuKit.TL(vp.transform, "Content", 0, 0, PanelW - 12, 10);
            var sr = vp.gameObject.AddComponent<ScrollRect>();
            sr.content = misContent;
            sr.viewport = vp.rectTransform;
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 40f;

            SS.W(misContent, "Lbl", 11, S.Dim, 0, 0, 200, 26, TextAlignmentOptions.MidlineLeft, 0.18f).text = "MISSION";
            misEsc = SS.W(misContent, "Esc", 11, S.Dim, PanelW - 12 - 320, 0, 320, 26, TextAlignmentOptions.MidlineRight, 0.12f);
            misName = SS.W(misContent, "Name", 15, S.White, 0, 32, PanelW - 12, 26);
            misName.enableWordWrapping = true;
            misDesc = SS.P(misContent, "Desc", 18, S.Body, 0, 64, PanelW - 12, 40);
            misTime = SS.L(misContent, "Time", 18, S.White, 0, 0, PanelW - 12, 30);
            misTime.richText = true;
            misObjLbl = SS.W(misContent, "ObjLbl", 11, S.Dim, 0, 0, 200, 26, TextAlignmentOptions.MidlineLeft, 0.18f);
            misObjLbl.text = "OBJECTIVES";
        }

        private static ObjRow MakeObjRow()
        {
            var r = new ObjRow();
            float w = PanelW - 12;
            r.bg = MenuKit.Box(misContent, "Obj", 0, 0, w, 42, Color.clear);
            r.line = MenuKit.Box(r.bg.transform, "Line", 0, 41, w, 1, SS.RowLine);
            r.caret = SS.W(r.bg.transform, "Caret", 11, S.Dim, 0, 0, 20, 42);
            r.name = SS.L(r.bg.transform, "Name", 19, S.Body, 24, 0, w - 24 - 170, 42);
            r.name.overflowMode = TextOverflowModes.Ellipsis;
            r.name.enableWordWrapping = false;
            r.state = SS.W(r.bg.transform, "State", 10, S.Dim, w - 170, 0, 100, 42, TextAlignmentOptions.MidlineRight, 0.12f);
            r.pct = SS.L(r.bg.transform, "Pct", 19, S.White, w - 62, 0, 62, 42, TextAlignmentOptions.MidlineRight);
            ObjRow rr = r;
            r.hit = MenuKit.Hit(r.bg, () =>
            {
                if (rr.obj == null) return;
                if (!closed.Remove(rr.obj)) closed.Add(rr.obj);
                nextRefresh = 0f;
            });
            objRows.Add(r);
            return r;
        }

        private static PosRow MakePosRow()
        {
            var r = new PosRow();
            float w = PanelW - 12;
            r.bg = MenuKit.Box(misContent, "Pos", 0, 0, w, 34, Color.clear);
            var x = SS.L(r.bg.transform, "X", 15, S.White, 24, 0, 16, 34, TextAlignmentOptions.Center);
            x.text = "x";
            r.type = SS.L(r.bg.transform, "Type", 17, S.Body, 48, 0, w - 48 - 170, 34);
            r.type.overflowMode = TextOverflowModes.Ellipsis;
            r.grid = SS.W(r.bg.transform, "Grid", 10, S.Dim, w - 170, 0, 90, 34, TextAlignmentOptions.MidlineRight, 0.08f);
            r.dist = SS.W(r.bg.transform, "Dist", 10, S.Dim, w - 70, 0, 70, 34, TextAlignmentOptions.MidlineRight, 0.08f);
            PosRow rr = r;
            r.hit = MenuKit.Hit(r.bg, () => SceneSingleton<DynamicMap>.i?.SetMapTarget(rr.pos)); // as the game's row does
            posRows.Add(r);
            return r;
        }

        private static void BuildFaction(RectTransform p)
        {
            facName = SS.W(p, "Name", 15, S.White, 0, 0, PanelW - 160, 30);
            facSide = SS.W(p, "Side", 11, S.Dim, PanelW - 160, 0, 160, 30, TextAlignmentOptions.MidlineRight, 0.18f);
            string[] keys = { "FUNDS", "SCORE", "WARHEADS" };
            float cw = (PanelW - 24) / 3f;
            for (int i = 0; i < 3; i++)
            {
                float x = i * (cw + 12);
                SS.W(p, "K", 11, S.Dim, x, 38, cw, 22, TextAlignmentOptions.MidlineLeft, 0.18f).text = keys[i];
                facVals[i] = SS.L(p, "V", 22, S.White, x, 60, cw, 32);
                MenuKit.Box(p, "Line", x, 96, cw, 1, SS.RowLine);
            }
            // the game's display picker, as chips
            float cx = 0, cy = 110;
            for (int i = 0; i < Views.Length; i++)
            {
                var s = MakeSeg(p, Views[i], 11);
                float w = s.bg.rectTransform.sizeDelta.x;
                if (cx + w > PanelW) { cx = 0; cy += 40; }
                MenuKit.Move(s.bg.rectTransform, cx, cy, w, 32);
                int idx = i;
                s.hit.click = () => { view = idx; nextRefresh = 0f; };
                viewChips.Add(s);
                cx += w + 7;
            }
            float ly = cy + 46;
            Image vp = MenuKit.Box(p, "List", 0, ly, PanelW, PanelH - ly, Color.clear);
            vp.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();
            facListContent = MenuKit.TL(vp.transform, "Rows", 0, 0, PanelW - 12, 10);
            var sr = vp.gameObject.AddComponent<ScrollRect>();
            sr.content = facListContent;
            sr.viewport = vp.rectTransform;
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 36f;
        }

        private static void BuildMapOptions(RectTransform p)
        {
            const float H = 44;
            for (int i = 0; i < MapOpts.Length; i++)
            {
                float y = i * H;
                SS.L(p, "Opt", 19, S.Body, 0, y, 240, H).text = MapOpts[i];
                MenuKit.Box(p, "Line", 0, y + H - 1, PanelW, 1, SS.RowLine);
                Seg on = MakeSeg(p, "ON", 10, 62), off = MakeSeg(p, "OFF", 10, 62);
                MenuKit.Move(on.bg.rectTransform, PanelW - 62, y + 7, 62, 30);
                MenuKit.Move(off.bg.rectTransform, PanelW - 62 - 6 - 62, y + 7, 62, 30);
                int idx = i;
                on.hit.click = () => SetOpt(idx, true);
                off.hit.click = () => SetOpt(idx, false);
                optSegs.Add((off, on));
            }
            float ty = MapOpts.Length * H;
            SS.L(p, "Tip", 19, S.Body, 0, ty, 140, H).text = "Tooltip";
            MenuKit.Box(p, "Line", 0, ty + H - 1, PanelW, 1, SS.RowLine);
            float x = PanelW;
            for (int i = Tips.Length - 1; i >= 0; i--)
            {
                Seg s = MakeSeg(p, Tips[i], 10);
                float w = s.bg.rectTransform.sizeDelta.x;
                x -= w;
                MenuKit.Move(s.bg.rectTransform, x, ty + 7, w, 30);
                x -= 4;
                int idx = i;
                s.hit.click = () => { SceneSingleton<MapOptions>.i?.SetToolTipType(idx); nextRefresh = 0f; };
                tipSegs.Insert(0, s);
            }
            float sy = ty + H;
            SS.L(p, "Size", 19, S.Body, 0, sy, 140, H).text = "Icon size";
            x = PanelW;
            for (int i = 4; i >= 0; i--)
            {
                Seg s = MakeSeg(p, (i + 1).ToString(), 10, 40);
                x -= 40;
                MenuKit.Move(s.bg.rectTransform, x, sy + 7, 40, 30);
                x -= 4;
                int idx = i;
                s.hit.click = () => { SceneSingleton<MapOptions>.i?.SetIconSize(idx); nextRefresh = 0f; };
                sizeSegs.Insert(0, s);
            }
        }

        /// <summary>A small outline segment / chip with Michroma text; gold tube when on.</summary>
        private static Seg MakeSeg(Transform p, string text, float size, float w = 0f)
        {
            var s = new Seg();
            s.bg = SS.NBtn(p, "Seg " + text, 0, 0, 40, 30, out s.neon);
            s.label = SS.W(s.bg.transform, "T", size, S.Body, 0, 0, 40, 30, TextAlignmentOptions.Center, 0.12f);
            s.label.text = text;
            if (w <= 0f) w = S.Width(s.label) + 24f;
            s.bg.rectTransform.sizeDelta = new Vector2(w, 30);
            s.label.rectTransform.sizeDelta = new Vector2(w, 30);
            s.hit = MenuKit.Hit(s.bg, null);
            return s;
        }

        private static void PaintSeg(Seg s, bool on)
        {
            SS.PaintNeon(s.bg, s.neon, on, s.hit.hover);
            if (!on) s.neon.SetTube(S.Edge, S.Edge, 0f);
            s.label.color = on ? S.Gold : s.hit.hover ? S.White : S.Body;
        }

        private static void SetOpt(int i, bool value)
        {
            var o = SceneSingleton<MapOptions>.i;
            if (o == null || OptValue(o, i) == value) return;
            switch (i)
            {
                case 0: o.ToggleShowObjectives(); break;
                case 1: o.ToggleShowTargetInfo(); break;
                case 2: o.ToggleShowJamming(); break;
                case 3: o.ToggleShowPilotIcons(); break;
                case 4: o.ToggleShowGridLabels(); break;
                case 5: o.ToggleShowAirbaseIcons(); break;
            }
            nextRefresh = 0f;
        }

        private static bool OptValue(MapOptions o, int i)
        {
            switch (i)
            {
                case 0: return o.showObjectives;
                case 1: return o.showTargetInfo;
                case 2: return o.showJamming;
                case 3: return o.showPilotIcons;
                case 4: return o.showGridLabels;
                default: return o.showAirbaseIcon;
            }
        }

        // ---------- refresh (twice a second) ----------

        private static void RefreshHeader()
        {
            string mission = MissionManager.CurrentMission?.Name;
            Ui.SetText(crumb, MissionsScreen.Esc((string.IsNullOrEmpty(mission) ? "MISSION" : mission.ToUpperInvariant()) + " /"));
            float cw = S.Width(crumb);
            MenuKit.Move(crumbTitle.rectTransform, X0 + cw + 16, 22, 600, 50);
            var mm = NetworkSceneSingleton<MissionManager>.i;
            Ui.SetText(clock, mm != null ? UnitConverter.TimeOfDay(mm.MissionTime / 3600f, includeSeconds: true) : "");

            // right: your side, funds, score, warheads (laid out from the right)
            string[] k = { Tag(hq), "FUNDS", "SCORE", "WARHEADS" };
            string[] v = { "", UnitConverter.ValueReading(hq.factionFunds), hq.factionScore.ToString("N1"), hq.GetWarheadStockpile().ToString() };
            while (headRight.childCount < 8)
            {
                int i = headRight.childCount;
                if (i % 2 == 0) SS.W(headRight, "K", 12, S.Dim, 0, 0, 10, 50, TextAlignmentOptions.MidlineLeft, 0.18f);
                else SS.L(headRight, "V", 21, S.White, 0, 0, 10, 50);
            }
            float x = HeadW;
            for (int i = 3; i >= 0; i--)
            {
                var kl = headRight.GetChild(i * 2).GetComponent<TextMeshProUGUI>();
                var vl = headRight.GetChild(i * 2 + 1).GetComponent<TextMeshProUGUI>();
                Ui.SetText(kl, k[i]);
                Ui.SetText(vl, v[i]);
                float vw = string.IsNullOrEmpty(v[i]) ? 0f : S.Width(vl);
                x -= vw;
                MenuKit.Move(vl.rectTransform, x, 0, vw + 2, 50);
                x -= vw > 0f ? 10f : 0f;
                float kw = S.Width(kl);
                x -= kw;
                MenuKit.Move(kl.rectTransform, x, 0, kw + 2, 50);
                x -= 30f;
            }

            bool defeat = GameManager.gameResolution == GameResolution.Defeat;
            Ui.SetText(prompt, defeat ? "MISSION FAILED · NO SPAWN POINTS" : home == null ? "SELECT HOME AIRBASE" : "HOME AIRBASE SET");
            prompt.color = defeat ? S.Red : S.Body;
            Ui.SetText(listCount, bases.Count + (bases.Count == 1 ? " BASE" : " BASES"));
            LayoutTabs();
        }

        private static void RefreshPanel(DynamicMap map)
        {
            if (tab == 0) RefreshMission(map);
            else if (tab == 1 || tab == 2) RefreshFaction(tab == 1 ? hq : enemy, tab == 1);
            else RefreshMapOptions();
        }

        private static void RefreshMission(DynamicMap map)
        {
            var mm = NetworkSceneSingleton<MissionManager>.i;
            Mission mission = MissionManager.CurrentMission;
            float w = PanelW - 12;
            if (mm != null)
            {
                float e = mm.currentEscalation;
                string level = e > mm.strategicThreshold ? "STRATEGIC" : e > mm.tacticalThreshold ? "TACTICAL" : "CONVENTIONAL";
                Ui.SetText(misEsc, $"SCORE {e:F1} · {level} LEVEL");
            }
            Ui.SetText(misName, MissionsScreen.Esc((mission?.Name ?? "").ToUpperInvariant()));
            float nameH = Mathf.Max(26f, MenuKit.Height(misName, misName.text, w));
            MenuKit.Move(misName.rectTransform, 0, 32, w, nameH);
            float y = 32 + nameH + 6;
            string desc = mission?.missionSettings?.description ?? "";
            Ui.SetText(misDesc, MissionsScreen.Esc(desc));
            float dh = MenuKit.Height(misDesc, misDesc.text, w);
            MenuKit.Move(misDesc.rectTransform, 0, y, w, dh);
            y += dh + (dh > 0 ? 8 : 0);
            var level2 = NetworkSceneSingleton<LevelInfo>.i;
            string time = level2 != null ? UnitConverter.TimeOfDay(level2.timeOfDay, includeSeconds: true) : "-";
            string dur = mm != null ? UnitConverter.TimeOfDay(mm.MissionTime / 3600f, includeSeconds: true) : "-";
            Ui.SetText(misTime, $"<color=#8C9096><size=14>TIME</size></color>  {time}      <color=#8C9096><size=14>DURATION</size></color>  {dur}");
            MenuKit.Move(misTime.rectTransform, 0, y, w, 30);
            y += 42;
            MenuKit.Move(misObjLbl.rectTransform, 0, y, 200, 26);
            y += 30;

            // objectives: your side's visible ones with a position, kept once seen (completed ones stay, ticked)
            if (MissionPosition.TryGetActiveObjectives(hq, out List<Objective> active) && active != null)
                foreach (Objective o in active)
                    if (o is IObjectiveWithPosition && o.SavedObjective != null && !o.SavedObjective.Hidden && o.FactionHQ == hq && !seenObjectives.Contains(o))
                        seenObjectives.Add(o);
            seenObjectives.RemoveAll(o => o == null || o.FactionHQ != hq); // gone, or from the side you left
            posCache.Clear();
            try { MissionPosition.GetAllPositionsResults(hq, Datum.originPosition.ToGlobalPosition(), false, posCache); }
            catch { posCache.Clear(); }

            int oi = 0, pi = 0;
            foreach (Objective o in seenObjectives)
            {
                if (oi >= objRows.Count) MakeObjRow();
                ObjRow r = objRows[oi++];
                r.obj = o;
                r.bg.gameObject.SetActive(true);
                bool done = o.Status == ObjectiveStatus.Complete;
                bool open = !done && !closed.Contains(o);
                MenuKit.Move(r.bg.rectTransform, 0, y, w, 42);
                Ui.SetText(r.caret, done ? "" : open ? "-" : "+");
                Ui.SetText(r.name, MissionsScreen.Esc(o.SavedObjective.DisplayName ?? ""));
                Ui.SetText(r.state, done ? "COMPLETE" : o.Status.ToString().ToUpperInvariant());
                Ui.SetText(r.pct, done ? "100%" : $"{100f * o.CompletePercent:F0}%");
                Color c = done ? Neon.Green : S.White;
                r.name.color = done ? Neon.Green : r.hit.hover ? S.White : S.Body;
                r.state.color = done ? Neon.Green : S.Dim;
                r.pct.color = c;
                y += 42;
                if (!open) continue;
                var seen = new HashSet<string>();
                foreach (MissionPosition.PositionResult pr in posCache)
                {
                    if (pr.Objective != o) continue;
                    string grid = "";
                    try { grid = map.gridLabels != null ? map.gridLabels.GetGridPosition(pr.Position) ?? "" : ""; } catch { }
                    if (pi >= posRows.Count) MakePosRow();
                    PosRow p = posRows[pi++];
                    p.pos = pr.Position;
                    p.bg.gameObject.SetActive(true);
                    MenuKit.Move(p.bg.rectTransform, 0, y, w, 34);
                    Ui.SetText(p.type, o.SavedObjective.ObjectiveTypeEnum.ToString());
                    Ui.SetText(p.grid, grid);
                    Ui.SetText(p.dist, "-"); // the game shows the distance from your aircraft; on the spawn map there's none
                    p.type.color = p.hit.hover ? S.White : S.Body;
                    y += 34;
                }
            }
            for (int i = oi; i < objRows.Count; i++) { objRows[i].bg.gameObject.SetActive(false); objRows[i].obj = null; }
            for (int i = pi; i < posRows.Count; i++) posRows[i].bg.gameObject.SetActive(false);
            misObjLbl.gameObject.SetActive(seenObjectives.Count > 0);
            misContent.sizeDelta = new Vector2(w, y + 8);
        }

        private static void RefreshFaction(FactionHQ h, bool ours)
        {
            if (h == null)
            {
                Ui.SetText(facName, "-");
                return;
            }
            Ui.SetText(facName, MissionsScreen.Esc((h.faction?.factionName ?? Tag(h)).ToUpperInvariant()));
            Ui.SetText(facSide, ours ? "YOUR SIDE" : "ENEMY");
            Ui.SetText(facVals[0], UnitConverter.ValueReading(h.factionFunds));
            Ui.SetText(facVals[1], h.factionScore.ToString("N1"));
            Ui.SetText(facVals[2], h.GetWarheadStockpile().ToString());
            for (int i = 0; i < viewChips.Count; i++) PaintSeg(viewChips[i], i == view);

            var list = new List<(string k, string v, string v2)>();
            MissionStatsTracker st = h.missionStatsTracker;
            string[] kinds = { "Buildings", "Vehicles", "Ships", "Aircraft" };
            switch (view)
            {
                case 0: // forces
                case 4: // losses
                    if (st != null)
                    {
                        var u = st.units;
                        var s = new[] { u.buildings, u.vehicles, u.ships, u.aircraft };
                        for (int i = 0; i < 4; i++) list.Add((kinds[i], (view == 0 ? s[i].current : s[i].lost).ToString("N0"), ""));
                    }
                    break;
                case 1: // players
                    foreach (var pref in h.factionPlayers)
                    {
                        var pl = pref.Player;
                        if (pl == null) continue;
                        string ac = pl.Aircraft != null && pl.Aircraft.definition != null ? pl.Aircraft.definition.code : "-";
                        list.Add((pl.GetDisplayName(NuclearOption.Networking.PlayerNameContext.Other), pl.PlayerScore.ToString("N1"), ac));
                    }
                    break;
                case 2: // airbases
                    foreach (Airbase a in h.GetAirbases())
                        if (a != null && a.SavedAirbase != null)
                            list.Add((Name(a), a.disabled ? "DISABLED" : a.AnyHangarsAvailable() ? "READY" : "NO HANGARS", ""));
                    break;
                case 3: // reserves: aircraft and vehicles the side has in supply
                    var enc = Encyclopedia.i;
                    if (enc != null)
                    {
                        foreach (AircraftDefinition d in enc.aircraft) { int n = h.GetUnitSupply(d); if (n > 0) list.Add((d.unitName, n.ToString("N0"), "")); }
                        foreach (VehicleDefinition d in enc.vehicles) { int n = h.GetUnitSupply(d); if (n > 0) list.Add((d.unitName, n.ToString("N0"), "")); }
                    }
                    break;
                case 5: // value
                case 6: // manpower
                    if (st != null)
                    {
                        var ts = view == 5 ? st.value : st.manpower;
                        var s = new[] { ts.total, ts.buildings, ts.vehicles, ts.ships, ts.aircraft };
                        string[] names = { "Total", "Buildings", "Vehicles", "Ships", "Aircraft" };
                        for (int i = 0; i < 5; i++)
                            list.Add((names[i], view == 5 ? UnitConverter.ValueReading(s[i].current) : s[i].current.ToString("N0"),
                                "lost " + (view == 5 ? UnitConverter.ValueReading(s[i].lost) : s[i].lost.ToString("N0"))));
                    }
                    break;
            }
            float w = PanelW - 12, y = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (i >= facRows.Count)
                {
                    var k = SS.L(facListContent, "K", 18, S.Body, 0, 0, w - 190, 36);
                    k.overflowMode = TextOverflowModes.Ellipsis;
                    var v = SS.L(facListContent, "V", 18, S.White, 0, 0, 100, 36, TextAlignmentOptions.MidlineRight);
                    var v2 = SS.L(facListContent, "V2", 15, S.Dim, 0, 0, 90, 36, TextAlignmentOptions.MidlineRight);
                    var line = MenuKit.Box(facListContent, "Line", 0, 0, w, 1, SS.RowLine);
                    facRows.Add((k, v, v2, line));
                }
                var row = facRows[i];
                row.k.gameObject.SetActive(true); row.v.gameObject.SetActive(true); row.v2.gameObject.SetActive(true); row.line.gameObject.SetActive(true);
                Ui.SetText(row.k, MissionsScreen.Esc(list[i].k ?? ""));
                Ui.SetText(row.v, list[i].v);
                Ui.SetText(row.v2, list[i].v2);
                bool two = !string.IsNullOrEmpty(list[i].v2);
                MenuKit.Move(row.k.rectTransform, 0, y, w - (two ? 230 : 120), 36);
                MenuKit.Move(row.v.rectTransform, two ? w - 230 : w - 110, y, 110, 36);
                MenuKit.Move(row.v2.rectTransform, w - 110, y, 110, 36);
                MenuKit.Move(row.line.rectTransform, 0, y + 35, w, 1);
                y += 36;
            }
            for (int i = list.Count; i < facRows.Count; i++)
            {
                var row = facRows[i];
                row.k.gameObject.SetActive(false); row.v.gameObject.SetActive(false); row.v2.gameObject.SetActive(false); row.line.gameObject.SetActive(false);
            }
            facListContent.sizeDelta = new Vector2(w, y);
        }

        private static void RefreshMapOptions()
        {
            var o = SceneSingleton<MapOptions>.i;
            if (o == null) return;
            for (int i = 0; i < optSegs.Count; i++)
            {
                bool on = OptValue(o, i);
                PaintSeg(optSegs[i].on, on);
                PaintSeg(optSegs[i].off, !on);
            }
            for (int i = 0; i < tipSegs.Count; i++) PaintSeg(tipSegs[i], (int)o.tooltipType == i);
            int size = Mathf.Clamp(Mathf.RoundToInt((o.iconSize - 0.6f) / 0.2f), 0, 4);
            for (int i = 0; i < sizeSegs.Count; i++) PaintSeg(sizeSegs[i], i == size);
        }

        // ---------- the test range's air start on the map ----------

        /// <summary>Its place on the map, in world units: an airbase's icon is placed the same way (AirbaseMapIcon.UpdateIcon).</summary>
        private static Vector3 AirStartOnMap(DynamicMap map, AirbaseMapIcon icon)
        {
            Vector3 g = AirStart.At.AsVector3() * map.mapDisplayFactor;
            return icon.iconImage.transform.parent.TransformPoint(g.x, g.z, 0f);
        }

        /// <summary>A place on the map measured from the overlay's centre; false when it is outside the box.</summary>
        private static bool OnOverlay(DynamicMap map, Vector3 world, out Vector2 at)
        {
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(MapCamera(map), world);
            bool hit = RectTransformUtility.ScreenPointToLocalPointInRectangle(mapOverlay, screen, null, out at);
            at -= mapOverlay.rect.center;
            return hit && Mathf.Abs(at.x) < MapS / 2f && Mathf.Abs(at.y) < MapS / 2f;
        }

        private static void DrawAirStart(DynamicMap map)
        {
            BaseInfo b = bases.Count > 0 && bases[0].air ? bases[0] : null;
            Vector2 at = default;
            bool show = b != null && b.airbase != null && AirbaseIconsRef(map).TryGetValue(b.airbase, out AirbaseMapIcon icon)
                && icon != null && icon.iconImage != null && OnOverlay(map, AirStartOnMap(map, icon), out at);
            if (airTag.gameObject.activeSelf != show) airTag.gameObject.SetActive(show);
            if (!show) return;
            airTag.rectTransform.anchoredPosition = at;
            airTagText.color = AirStart.On ? S.Gold : airTagHit.hover ? S.White : Neon.Green;
        }

        // ---------- draw (every frame) ----------

        private static void Draw(DynamicMap map)
        {
            // the airbase list
            float y = 0;
            for (int i = 0; i < bases.Count; i++)
            {
                if (i >= rows.Count) MakeRow();
                Row r = rows[i];
                BaseInfo b = bases[i];
                if (!r.bg.gameObject.activeSelf) r.bg.gameObject.SetActive(true);
                r.info = b;
                MenuKit.Move(r.bg.rectTransform, 2, y, RowW, RowH);
                y += RowH;
                bool picked = Picked(b);
                Ui.SetText(r.grid, b.grid);
                Ui.SetText(r.name, MissionsScreen.Esc(b.name.ToUpperInvariant()));
                Ui.SetText(r.status, Status(b.state));
                r.neon.enabled = picked;
                r.line.enabled = !picked;
                r.name.color = picked ? S.Gold : b.state != State.Ready ? S.Dim : r.hit.hover ? S.White : S.Body;
                r.status.color = picked ? S.Gold : StatusColor(b.state);
                r.neon.SetFill(picked && r.hit.hover ? MenuKit.A(S.Gold, 0.12f) : Color.clear);
            }
            for (int i = bases.Count; i < rows.Count; i++)
                if (rows[i].bg.gameObject.activeSelf) { rows[i].bg.gameObject.SetActive(false); rows[i].info = null; rows[i].hit.hover = false; }
            rowContent.sizeDelta = new Vector2(LeftW - 32, y);

            // the picked base
            BaseInfo sel = home != null ? bases.FirstOrDefault(Picked) : null;
            Ui.SetText(detName, sel != null ? MissionsScreen.Esc(sel.name.ToUpperInvariant()) : "NO BASE PICKED");
            detName.color = sel != null ? S.Gold : S.Dim;
            Ui.SetText(detGrid, sel != null && sel.grid.Length > 0 ? "GRID " + sel.grid : "");
            Ui.SetText(detStatus, sel != null ? Status(sel.state) : "");
            detStatus.color = sel != null ? StatusColor(sel.state) : S.Dim;
            for (int i = 0; i < 6; i++)
            {
                int n = sel != null && !sel.air ? sel.counts[i] : -1;
                Ui.SetText(detVals[i], n < 0 ? "-" : n.ToString());
                detVals[i].color = n > 0 ? S.White : S.Faint;
                Ui.SetText(cardVals[i], n < 0 ? "-" : n.ToString());
                cardVals[i].color = n > 0 ? S.White : S.Faint;
            }
            Ui.SetText(mapGrid, sel != null ? sel.grid : "");

            // ring and card follow the picked base's icon on the map
            bool place = false;
            if (sel != null && AirbaseIconsRef(map).TryGetValue(sel.airbase, out AirbaseMapIcon icon) && icon != null && icon.iconImage != null
                && (sel.air || icon.isActiveAndEnabled))
            {
                if (OnOverlay(map, sel.air ? AirStartOnMap(map, icon) : icon.iconImage.rectTransform.position, out Vector2 c))
                {
                    place = true;
                    ring.anchoredPosition = c;
                    float cw = card.sizeDelta.x, ch = card.sizeDelta.y;
                    float cx = c.x + 62f, cy = c.y + ch / 2f;
                    if (cx + cw > MapS / 2f - 10f) cx = c.x - 62f - cw;        // flip to the left near the right edge
                    cy = Mathf.Clamp(cy, -MapS / 2f + ch + 10f, MapS / 2f - 10f);
                    card.anchoredPosition = new Vector2(cx, cy);
                }
            }
            if (ring.gameObject.activeSelf != place) ring.gameObject.SetActive(place);
            bool showCard = place && !sel.air; // the air start has no hangars to count
            if (card.gameObject.activeSelf != showCard) card.gameObject.SetActive(showCard);
            DrawAirStart(map);

            // tabs hover, the button
            for (int i = 0; i < tabs.Count; i++)
            {
                tabs[i].label.color = i == tab ? S.Gold : tabs[i].hit.hover ? S.White : S.Dim;
                if (tabs[i].under.enabled != (i == tab)) tabs[i].under.enabled = i == tab;
            }
            HangarScreen.Paint(goBtn, CanGo);
        }
    }
}

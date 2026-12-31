using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using C = NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using K = NOWT.UI.EncyclopediaKit;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The spawn map (the big map with no aircraft), in the sizes of the compact menus: the game's own map moved into a
    /// box in the middle, as tall as the screen allows; your side's airbases on the left; on the right the game's
    /// map panels as tabs (mission and objectives, both sides' figures, map options). Both columns are only as tall as
    /// what is in them, and the world stays clear behind. The picked base's hangar counts stand beside it on the map.
    /// Picking a base works as clicking its map icon does (GameplayUI.SelectAirbase); TO HANGAR presses the
    /// game's own Select Aircraft (GameplayUI.SelectAircraft). The game's MFD buttons, clock and airbase
    /// prompt are hidden while this shows. Everything shown is read from the game.
    /// </summary>
    internal static class SpawnScreen
    {
        // ---------- game fields ----------

        internal static readonly AccessTools.FieldRef<DynamicMap, Dictionary<Airbase, AirbaseMapIcon>> AirbaseIconsRef =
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

        private static readonly Vector3[] corners = new Vector3[4];

        /// <summary>True while the pointer is on one of the panels (or a press started there), so the map's mouse drag ignores it.</summary>
        internal static bool BlocksMapDrag => Visible && (overPanel || pressOnPanel);

        // ---------- layout (Compact's canvas, 2160 high) ----------

        private static float ColW => W < 3400f ? 640f : 800f; // narrower on a 4:3 screen, which leaves the map more
        private static float InW => ColW - 2f * C.Pad;
        private static float MapS => Mathf.Min(C.FootY - C.Edge - C.PanelY, W - 2f * (ColW + 2f * C.Edge));
        private const float RowH = 68f, LineH = 48f;
        private const float HeadW = 1100f, ClockW = 300f, ListTop = C.Pad + C.HeadingH + C.Gap, TabY = C.Pad - 16f, BodyY = TabY + C.TabH + C.Gap;
        private const float CardW = 420f;
        private static float W => C.ScreenW;
        private static float MapX => (W - MapS) / 2f;
        private static float RightX => W - C.Edge - ColW;
        private static readonly string[] CountLabels = { "Helipads", "Revetments", "Medium hangars", "Heavy shelters", "Carrier spots", "Warheads" };
        private static readonly string[] Views = { "Forces", "Players", "Airbases", "Reserves", "Losses", "Value", "Manpower" };
        private static readonly string[] MapOpts = { "Objectives", "Target info", "Jamming", "Pilot icons", "Grid labels", "Airbase icons" };
        private static readonly string[] Tips = { "None", "Info", "Ammo", "Order" };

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
        private static readonly Color MapPanel = HudB.WithAlpha(S.Panel, 1f); // the panels let a little of the world through
        private static Color mapBack; // the game's own colour behind its map
        private static float nextRefresh;
        private static VirtualMFD mfd;
        private static AircraftSelectionMenu gameMenu;

        // slide-to-airbase animation, in map units (global position * mapDisplayFactor)
        private static bool sliding;
        private static Vector2 slideTarget;
        private static float slideEnd;

        // ---------- UI ----------

        private static GameObject root;
        private static RectTransform frame, leftBox, mapBox, mapOverlay, tabBox, rowContent, body, facHead;
        private static ScrollRect rowScroll, bodyScroll;
        private static TextMeshProUGUI crumb, crumbTitle, clock, listCount;
        private static readonly TextMeshProUGUI[] cardVals = new TextMeshProUGUI[6];
        private static RectTransform headRight, ring, card;
        private static C.KeyStrip keys;
        private static AirStartIcon airIcon; // on the game's map
        internal static MapIcon AirIcon => airIcon;
        private static HangarScreen.SBtn goBtn, commandBtn;
        private static readonly List<Row> rows = new List<Row>();
        private static readonly K.Tab[] tabs = new K.Tab[4];
        private static readonly RectTransform[] panels = new RectTransform[4];
        private static readonly float[] heights = new float[4]; // of what is in each panel

        private class Row { public Plate bg; public TextMeshProUGUI grid, name, status; public Hit hit; public BaseInfo info; }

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
                if (MenuKit.Outdated(ref root)) { if (Visible) Hide(); Build(); }
                if (!root.activeSelf) root.SetActive(true);
                if (!Visible) { nextRefresh = 0f; gridCache.Clear(); }
                Visible = true;

                Vector3 mouse = Input.mousePosition;
                overPanel = Over(leftBox, mouse) || Over(tabBox, mouse) || Over(headRight, mouse) || Over(keys.back, mouse) || Over(keys.hints, mouse) || Over(goBtn.rt, mouse) || Over(commandBtn.rt, mouse);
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
            if (ModCompat.UiPlus.OwnsHud || !Plugin.AllowedHere() || ModCompat.GroundControl.CommanderActive) return false;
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
            HideAirStart();
            RestoreMap();
            HideGameBits(false);
        }

        internal static bool Owns(Canvas c) => root != null && c != null && c.gameObject == root;

        /// <summary>Puts the screen away and the map back at once: an RTS mod's command view is about to open and takes the map.</summary>
        internal static void StepAside()
        {
            if (Visible) Hide();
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
            if (!mapMoved) mapBack = map.mapBackground.color;
            if (map.mapBackground.color != MapPanel) map.mapBackground.color = MapPanel; // solid, so the world doesn't show through
            mapMoved = true;
        }

        /// <summary>Puts the map back where the game keeps it, if it's still open (the hangar, or a setting turned this screen off).</summary>
        private static void RestoreMap()
        {
            if (!mapMoved) return;
            mapMoved = false;
            var map = SceneSingleton<DynamicMap>.i;
            if (map == null) return;
            if (map.mapBackground != null && map.mapBackground.color == MapPanel) map.mapBackground.color = mapBack; // unless the game has set its own
            if (!DynamicMap.mapMaximized || map.maximizedMapAnchor == null) return;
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

        private static string Status(State s) => s == State.Ready ? "Ready" : s == State.Full ? "No hangars" : "Disabled";
        private static Color StatusColor(State s) => s == State.Ready ? S.Good : s == State.Full ? S.Dim : S.Red;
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
            if (b.air) // after the icon's click, which picks the base itself
            {
                AirStart.Pick();
                map.DeselectAllIcons();
            }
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

        /// <summary>The game's pause menu, as Esc opens it.</summary>
        private static void OpenMenu()
        {
            GameplayUI ui = SceneSingleton<GameplayUI>.i;
            if (ui != null && GameplayUI.AllowPauseKeybind) ui.PauseGame();
        }

        // ---------- build ----------

        private static void Build()
        {
            // nothing of a page built before for another screen
            rows.Clear();
            viewChips.Clear();
            facRows.Clear();
            objRows.Clear();
            posRows.Clear();
            optSegs.Clear();
            tipSegs.Clear();
            sizeSegs.Clear();
            root = MenuKit.Canvas("NOWT.SpawnScreen", 100, C.Scale);
            frame = Ui.Place(Ui.Rect("Frame", root.transform), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, C.ScreenH));

            // the world stays clear behind the boxes; clicks beside them still reach the game's map
            BuildHeader(frame);
            BuildList(frame);
            BuildMapBox(frame);
            BuildPanels(frame);
            BuildFooter(frame);
            SelectTab(tab);
            Plugin.Log.LogInfo("Spawn screen built.");
        }

        private static void BuildHeader(Transform t)
        {
            MenuKit.HeadStrip(t, C.Strip);
            crumb = HangarScreen.Cut(t, "Crumb", Fc.Text, C.Label, S.Dim, C.Edge, 0, 10, C.Strip);
            crumbTitle = S.Label(t, "CrumbTitle", Fc.TextMedium, C.Label, S.White, C.Edge, 0, 600, C.Strip);
            clock = S.Label(t, "Clock", Fc.TextMedium, 38f, S.White, (W - ClockW) / 2f, 0, ClockW, C.Strip, 0f, TextAlignmentOptions.Center);
            headRight = MenuKit.TL(t, "Side", W - C.Edge - HeadW, 0, HeadW, C.Strip);
        }

        private static void BuildList(Transform t)
        {
            leftBox = C.Panel(t, "Airbases", C.Edge, C.PanelY, ColW, 100);
            S.Label(leftBox, "Title", Fc.TextMedium, C.Title, S.White, C.Pad, C.Pad - 8f, 300, C.HeadingH).text = "Airbases";
            listCount = S.Label(leftBox, "Count", Fc.Text, C.Caption, S.Dim, ColW - C.Pad - 300, C.Pad - 8f, 300, C.HeadingH, 0f, TextAlignmentOptions.MidlineRight);
            rowScroll = C.Scroller(leftBox, "Rows", C.Pad - RowSide, ListTop, InW + 2f * RowSide, 100, out rowContent);
        }

        private const float RowSide = 16f, StatusW = 180f;

        private static Row MakeRow()
        {
            var r = new Row();
            r.bg = SettingsScreen.NBox(rowContent, "Row", 0, 0, InW + 2f * RowSide, RowH, Color.clear);
            r.grid = S.Label(r.bg.transform, "Grid", Fc.Text, C.Caption, S.Dim, RowSide, 0, 84, RowH);
            r.name = HangarScreen.Cut(r.bg.transform, "Name", Fc.TextMedium, C.Reading, S.Body, RowSide + 84f, 0, InW - 84f - StatusW - 12f, RowH);
            HangarScreen.ShrinkToFit(r.name, 24f);
            r.status = S.Label(r.bg.transform, "Status", Fc.Text, C.Caption, S.Dim, RowSide + InW - StatusW, 0, StatusW, RowH, 0f, TextAlignmentOptions.MidlineRight);
            r.hit = MenuKit.Hit(r.bg, () => { if (r.info != null) Click(r.info); });
            rows.Add(r);
            return r;
        }

        private static void BuildMapBox(Transform t)
        {
            // no pointer target: clicks, drags and the wheel go through to the game's map
            mapBox = MenuKit.TL(t, "MapFrame", MapX, C.PanelY, MapS, MapS);
            mapOverlay = MenuKit.TL(mapBox, "Overlay", 0, 0, MapS, MapS);
            mapOverlay.gameObject.AddComponent<RectMask2D>();

            // a ring round the picked base's map icon
            var ringImg = Ui.Rect("Ring", mapOverlay).gameObject.AddComponent<RawImage>();
            ringImg.texture = RingTexture();
            ringImg.color = S.White;
            ringImg.raycastTarget = false;
            ring = ringImg.rectTransform;
            ring.anchorMin = ring.anchorMax = ring.pivot = new Vector2(0.5f, 0.5f);
            ring.sizeDelta = new Vector2(192, 192);

            // the picked base's hangar counts beside it
            card = HangarScreen.SBox(mapOverlay, "Card", 0, 0, CardW, 6 * LineH + 2f * C.Gap);
            card.GetComponent<Image>().raycastTarget = false;
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.pivot = new Vector2(0f, 1f);
            for (int i = 0; i < 6; i++)
            {
                float y = C.Gap + i * LineH;
                S.Label(card, "K", Fc.Text, C.Caption, S.Dim, C.Pad, y, 270, LineH).text = CountLabels[i];
                cardVals[i] = S.Label(card, "V", Fc.TextMedium, C.Reading, S.White, CardW - C.Pad - 80, y, 80, LineH, 0f, TextAlignmentOptions.MidlineRight);
            }
        }

        /// <summary>A white ring with a soft glow both ways.</summary>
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

        private static void BuildFooter(Transform t)
        {
            keys = new C.KeyStrip(t, "Menu", OpenMenu, ("Drag", "Pan"), ("Wheel", "Zoom"), ("Enter", "Hangar"));
            goBtn = HangarScreen.MakeBtn(t, "Go", 0, C.GoY, C.GoH, "TO HANGAR", true, GoHangar, padding: 48f);
            float gw = goBtn.rt.sizeDelta.x;
            MenuKit.Move(goBtn.rt, W - C.Edge - gw, C.GoY, gw, C.GoH);
            // the way into an RTS mod's command view, in the missions made for it
            string shortcut = ModCompat.GroundControl.ToggleCommanderKey.ToString();
            commandBtn = HangarScreen.MakeBtn(t, "Command", 0, C.GoY, C.GoH, shortcut.Length > 0 ? $"Command  [{shortcut}]" : "Command", false,
                ModCompat.GroundControl.ToggleCommander, loose: true);
            float cw = commandBtn.rt.sizeDelta.x;
            MenuKit.Move(commandBtn.rt, W - C.Edge - gw - C.Gap - cw, C.GoY, cw, C.GoH);
        }

        // ---------- the map panels (tabs) ----------

        private static TextMeshProUGUI misEsc, misName, misDesc, misTime, misObjLbl;
        private static readonly List<ObjRow> objRows = new List<ObjRow>();
        private static readonly List<PosRow> posRows = new List<PosRow>();
        private static readonly HashSet<Objective> closed = new HashSet<Objective>();
        private static readonly List<Objective> seenObjectives = new List<Objective>();
        private static readonly List<MissionPosition.PositionResult> posCache = new List<MissionPosition.PositionResult>();

        private class ObjRow { public Image bg; public TextMeshProUGUI caret, name, state, pct; public Hit hit; public Objective obj; }
        private class PosRow { public Image bg; public TextMeshProUGUI type, grid; public Hit hit; public GlobalPosition pos; }

        private static TextMeshProUGUI facName, facSide;
        private static readonly TextMeshProUGUI[] facVals = new TextMeshProUGUI[3];
        private static readonly List<HangarScreen.SBtn> viewChips = new List<HangarScreen.SBtn>();
        private static float facHeadH;
        private static readonly List<(TextMeshProUGUI k, TextMeshProUGUI v, TextMeshProUGUI v2)> facRows = new List<(TextMeshProUGUI, TextMeshProUGUI, TextMeshProUGUI)>();

        private static readonly List<(HangarScreen.SBtn off, HangarScreen.SBtn on)> optSegs = new List<(HangarScreen.SBtn, HangarScreen.SBtn)>();
        private static readonly List<HangarScreen.SBtn> tipSegs = new List<HangarScreen.SBtn>();
        private static readonly List<HangarScreen.SBtn> sizeSegs = new List<HangarScreen.SBtn>();

        private static TextMeshProUGUI Caption(Transform p, string text, float x, float y, float w, float h, TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft)
        {
            TextMeshProUGUI l = S.Label(p, "Lbl", Fc.Text, C.Caption, S.Dim, x, y, w, h, 0f, a);
            l.text = text;
            return l;
        }

        private static void BuildPanels(Transform t)
        {
            tabBox = C.Panel(t, "Panels", RightX, C.PanelY, ColW, 100);
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                tabs[i] = new K.Tab { bg = MenuKit.Box(tabBox, "Tab", 0, 0, 10, C.TabH, Color.clear) };
                tabs[i].label = S.Label(tabs[i].bg.transform, "L", Fc.TextMedium, C.Label, S.Dim, 0, 0, 10, C.TabH, 0f, TextAlignmentOptions.Center);
                tabs[i].hit = MenuKit.Hit(tabs[i].bg, () => SelectTab(idx));
            }
            bodyScroll = C.Scroller(tabBox, "Body", C.Pad, BodyY, InW, 100, out body);
            for (int i = 0; i < 4; i++) panels[i] = MenuKit.TL(body, "Panel" + i, 0, 0, InW, 10);
            BuildMission(panels[0]);
            BuildFaction(panels[1]); // both sides share one panel: it shows whichever tab is picked
            BuildMapOptions(panels[3]);
        }

        /// <summary>The panel that belongs to the picked tab.</summary>
        private static int Shown => tab == 2 ? 1 : tab;

        private static void SelectTab(int i)
        {
            tab = i;
            for (int k = 0; k < 4; k++) panels[k].gameObject.SetActive(k == Shown);
            facHead.gameObject.SetActive(Shown == 1); // stays in view while the side's list scrolls
            body.anchoredPosition = Vector2.zero;
            nextRefresh = 0f;
        }

        /// <summary>Makes the panel on the right as tall as what the picked tab shows, down to the buttons; then it scrolls.</summary>
        private static void FitPanel()
        {
            float head = Shown == 1 ? facHeadH : 0f, h = heights[Shown];
            float view = PanelFit.Height(h, C.GoY - C.Edge - C.PanelY - BodyY - head - C.Pad);
            body.sizeDelta = new Vector2(InW, h);
            C.MoveScroller(bodyScroll, C.Pad, BodyY + head, InW, view);
            tabBox.sizeDelta = new Vector2(ColW, BodyY + head + view + C.Pad);
        }

        private static void BuildMission(RectTransform p)
        {
            misName = S.Label(p, "Name", Fc.TextMedium, C.Title, S.White, 0, 0, InW, 48);
            misName.enableWordWrapping = true;
            misEsc = Caption(p, "", 0, 0, InW, 34);
            misDesc = S.Label(p, "Desc", Fc.Text, 30f, S.Body, 0, 0, InW, 40, 0f, TextAlignmentOptions.TopLeft);
            misDesc.enableWordWrapping = true;
            misTime = S.Label(p, "Time", Fc.Text, 30f, S.White, 0, 0, InW, LineH);
            misTime.richText = true;
            misObjLbl = Caption(p, "Objectives", 0, 0, 300, C.HeadingH);
        }

        /// <summary>"CaptureAirbase" as "Capture Airbase".</summary>
        private static string Spaced(string name) => Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");

        private static ObjRow MakeObjRow()
        {
            var r = new ObjRow();
            r.bg = MenuKit.Box(panels[0], "Obj", 0, 0, InW, C.RowH, Color.clear);
            r.caret = S.Label(r.bg.transform, "Caret", Fc.TextMedium, C.Label, S.Dim, 0, 0, 24, C.RowH);
            r.name = HangarScreen.Cut(r.bg.transform, "Name", Fc.TextMedium, 30f, S.Body, 32, 0, InW - 32 - 266, C.RowH);
            HangarScreen.ShrinkToFit(r.name, 22f);
            r.state = S.Label(r.bg.transform, "State", Fc.Text, C.Caption, S.Dim, InW - 90 - 170, 0, 170, C.RowH, 0f, TextAlignmentOptions.MidlineRight);
            HangarScreen.ShrinkToFit(r.state, 20f);
            r.pct = S.Label(r.bg.transform, "Pct", Fc.TextMedium, 30f, S.White, InW - 86, 0, 86, C.RowH, 0f, TextAlignmentOptions.MidlineRight);
            r.hit = MenuKit.Hit(r.bg, () =>
            {
                if (r.obj == null) return;
                if (!closed.Remove(r.obj)) closed.Add(r.obj);
                nextRefresh = 0f;
            });
            objRows.Add(r);
            return r;
        }

        private static PosRow MakePosRow()
        {
            var r = new PosRow();
            r.bg = MenuKit.Box(panels[0], "Pos", 0, 0, InW, LineH, Color.clear);
            r.type = HangarScreen.Cut(r.bg.transform, "Type", Fc.Text, C.Caption, S.Body, 32, 0, InW - 32 - 130, LineH);
            r.grid = S.Label(r.bg.transform, "Grid", Fc.Text, C.Caption, S.Dim, InW - 124, 0, 124, LineH, 0f, TextAlignmentOptions.MidlineRight);
            r.hit = MenuKit.Hit(r.bg, () => SceneSingleton<DynamicMap>.i?.SetMapTarget(r.pos)); // as the game's row does
            posRows.Add(r);
            return r;
        }

        private static void BuildFaction(RectTransform p)
        {
            facHead = MenuKit.TL(tabBox, "Side", C.Pad, BodyY, InW, 100);
            facName = S.Label(facHead, "Name", Fc.TextMedium, C.Title, S.White, 0, 0, InW - 180, C.HeadingH);
            HangarScreen.ShrinkToFit(facName, 24f);
            facSide = Caption(facHead, "", InW - 170, 0, 170, C.HeadingH, TextAlignmentOptions.MidlineRight);
            string[] names = { "Funds", "Score", "Warheads" };
            float cw = (InW - 2f * C.Pad) / 3f;
            for (int i = 0; i < 3; i++)
            {
                float x = i * (cw + C.Pad);
                Caption(facHead, names[i], x, 60, cw, 36);
                facVals[i] = S.Label(facHead, "V", Fc.TextMedium, C.Reading, S.White, x, 94, cw, 48);
                HangarScreen.ShrinkToFit(facVals[i], 24f);
            }
            // the game's display picker, as chips
            for (int i = 0; i < Views.Length; i++)
            {
                int idx = i;
                viewChips.Add(HangarScreen.MakeBtn(facHead, "View", 0, 0, C.ChipH, Views[i], false, () => { view = idx; nextRefresh = 0f; },
                    size: 32f, padding: 18f));
            }
            int at = 0;
            float cy = 142f + C.Gap;
            foreach (int n in PanelFit.Lines(viewChips.ConvertAll(b => b.rt.sizeDelta.x), C.TileGap, InW))
            {
                float cx = 0f;
                for (int k = 0; k < n; k++, at++)
                {
                    float w = viewChips[at].rt.sizeDelta.x;
                    MenuKit.Move(viewChips[at].rt, cx, cy, w, C.ChipH);
                    cx += w + C.TileGap;
                }
                cy += C.ChipH + C.TileGap;
            }
            facHeadH = cy + C.TileGap;
        }

        private static void BuildMapOptions(RectTransform p)
        {
            for (int i = 0; i < MapOpts.Length; i++)
            {
                int idx = i;
                var two = Options(p, i, MapOpts[i], new[] { "Off", "On" }, 88f, k => SetOpt(idx, k == 1));
                optSegs.Add((two[0], two[1]));
            }
            tipSegs.AddRange(Options(p, MapOpts.Length, "Tooltip", Tips, 0f, k => SceneSingleton<MapOptions>.i?.SetToolTipType(k)));
            sizeSegs.AddRange(Options(p, MapOpts.Length + 1, "Icon size", new[] { "1", "2", "3", "4", "5" }, 52f, k => SceneSingleton<MapOptions>.i?.SetIconSize(k)));
            heights[3] = (MapOpts.Length + 2) * C.RowH;
        }

        /// <summary>One line of the map's options: its name, and its choices as buttons at the right. w 0: as wide as their text.</summary>
        private static List<HangarScreen.SBtn> Options(RectTransform p, int line, string name, string[] choices, float w, Action<int> pick)
        {
            const float h = 52f;
            float y = line * C.RowH, x = InW;
            S.Label(p, "Opt", Fc.Text, 30f, S.Body, 0, y, 260, C.RowH).text = name;
            var made = new List<HangarScreen.SBtn>();
            for (int i = choices.Length - 1; i >= 0; i--)
            {
                int idx = i;
                HangarScreen.SBtn b = HangarScreen.MakeBtn(p, "Choice", 0, 0, h, choices[i], false, () => { pick(idx); nextRefresh = 0f; },
                    w, C.Caption, padding: 14f);
                float bw = b.rt.sizeDelta.x;
                x -= bw;
                MenuKit.Move(b.rt, x, y + (C.RowH - h) / 2f, bw, h);
                x -= C.TileGap;
                made.Insert(0, b);
            }
            return made;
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
            Ui.SetText(crumb, MissionsScreen.Esc((string.IsNullOrEmpty(mission) ? "Mission" : mission) + " /"));
            bool defeat = GameManager.gameResolution == GameResolution.Defeat;
            Ui.SetText(crumbTitle, defeat ? "Mission failed, no spawn points" : "Select airbase");
            crumbTitle.color = defeat ? S.Red : S.White;
            float tw = S.Width(crumbTitle), cw = Mathf.Min(S.Width(crumb) + 2f, (W - ClockW) / 2f - C.Edge - 16f - tw);
            crumb.rectTransform.sizeDelta = new Vector2(cw, C.Strip);
            MenuKit.Move(crumbTitle.rectTransform, C.Edge + cw + 16f, 0, tw + 2f, C.Strip);
            var mm = NetworkSceneSingleton<MissionManager>.i;
            Ui.SetText(clock, mm != null ? UnitConverter.TimeOfDay(mm.MissionTime / 3600f, includeSeconds: true) : "");

            // right: your side, funds, score, warheads (laid out from the right)
            string[] k = { Tag(hq), "Funds", "Score", "Warheads" };
            string[] v = { "", UnitConverter.ValueReading(hq.factionFunds), hq.factionScore.ToString("N1"), hq.GetWarheadStockpile().ToString() };
            while (headRight.childCount < 8)
            {
                int i = headRight.childCount;
                if (i % 2 == 0) S.Label(headRight, "K", Fc.Text, C.Caption, S.Dim, 0, 0, 10, C.Strip);
                else S.Label(headRight, "V", Fc.TextMedium, C.Reading, S.White, 0, 0, 10, C.Strip);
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
                MenuKit.Move(vl.rectTransform, x, 0, vw + 2, C.Strip);
                x -= vw > 0f ? 12f : 0f;
                float kw = S.Width(kl);
                x -= kw;
                MenuKit.Move(kl.rectTransform, x, 0, kw + 2, C.Strip);
                x -= 32f;
            }

            Ui.SetText(listCount, bases.Count + (bases.Count == 1 ? " base" : " bases"));
            string[] names = { "Mission", Tag(hq), Tag(enemy), "Map" };
            for (int i = 0; i < 4; i++) Ui.SetText(tabs[i].label, names[i]);
            // as wide as their words, with the room that is left between them
            float words = 0f;
            foreach (K.Tab one in tabs) words += S.Width(one.label);
            float between = Mathf.Clamp((InW - words) / 3f, 12f, 56f), left = C.Pad - between / 2f;
            foreach (K.Tab one in tabs)
            {
                float wide = S.Width(one.label) + between;
                MenuKit.Move(one.bg.rectTransform, left, TabY, wide, C.TabH);
                one.label.rectTransform.sizeDelta = new Vector2(wide, C.TabH);
                left += wide;
            }
        }

        private static void RefreshPanel(DynamicMap map)
        {
            if (tab == 0) RefreshMission(map);
            else if (tab == 1 || tab == 2) RefreshFaction(tab == 1 ? hq : enemy, tab == 1);
            else RefreshMapOptions();
            FitPanel();
        }

        private static void RefreshMission(DynamicMap map)
        {
            var mm = NetworkSceneSingleton<MissionManager>.i;
            Mission mission = MissionManager.CurrentMission;
            Ui.SetText(misName, MissionsScreen.Esc(mission?.Name ?? ""));
            float y = Mathf.Max(48f, MenuKit.Height(misName, misName.text, InW));
            misName.rectTransform.sizeDelta = new Vector2(InW, y);
            misEsc.gameObject.SetActive(mm != null);
            if (mm != null)
            {
                float e = mm.currentEscalation;
                string level = e > mm.strategicThreshold ? "Strategic" : e > mm.tacticalThreshold ? "Tactical" : "Conventional";
                Ui.SetText(misEsc, $"{level} level, score {e:F1}");
                MenuKit.Move(misEsc.rectTransform, 0, y, InW, 44);
                y += 44f;
            }
            y += C.Gap;
            string desc = mission?.missionSettings?.description ?? "";
            Ui.SetText(misDesc, MissionsScreen.Esc(desc));
            float dh = MenuKit.Height(misDesc, misDesc.text, InW);
            MenuKit.Move(misDesc.rectTransform, 0, y, InW, dh);
            y += dh + (dh > 0f ? C.Gap : 0f);
            var level2 = NetworkSceneSingleton<LevelInfo>.i;
            string time = level2 != null ? UnitConverter.TimeOfDay(level2.timeOfDay, includeSeconds: true) : "-";
            string dur = mm != null ? UnitConverter.TimeOfDay(mm.MissionTime / 3600f, includeSeconds: true) : "-";
            Ui.SetText(misTime, $"{S.DimTag}Time</color> {time}     {S.DimTag}Duration</color> {dur}");
            MenuKit.Move(misTime.rectTransform, 0, y, InW, LineH);
            y += LineH;
            if (seenObjectives.Count > 0) y += C.TileGap;
            MenuKit.Move(misObjLbl.rectTransform, 0, y, 300, C.HeadingH);
            if (seenObjectives.Count > 0) y += C.HeadingH;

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
                MenuKit.Move(r.bg.rectTransform, 0, y, InW, C.RowH);
                Ui.SetText(r.caret, done ? "" : open ? "-" : "+");
                Ui.SetText(r.name, MissionsScreen.Esc(o.SavedObjective.DisplayName ?? ""));
                Ui.SetText(r.state, done ? "Complete" : NOWT.HangarText.Sentence(Spaced(o.Status.ToString())));
                Ui.SetText(r.pct, done ? "100%" : $"{100f * o.CompletePercent:F0}%");
                Color c = done ? S.Good : S.White;
                r.name.color = done ? S.Good : r.hit.hover ? S.White : S.Body;
                r.state.color = done ? S.Good : S.Dim;
                r.pct.color = c;
                y += C.RowH;
                if (!open) continue;
                foreach (MissionPosition.PositionResult pr in posCache)
                {
                    if (pr.Objective != o) continue;
                    string grid = "";
                    try { grid = map.gridLabels != null ? map.gridLabels.GetGridPosition(pr.Position) ?? "" : ""; } catch { }
                    if (pi >= posRows.Count) MakePosRow();
                    PosRow p = posRows[pi++];
                    p.pos = pr.Position;
                    p.bg.gameObject.SetActive(true);
                    MenuKit.Move(p.bg.rectTransform, 0, y, InW, LineH);
                    Ui.SetText(p.type, Spaced(o.SavedObjective.ObjectiveTypeEnum.ToString()));
                    Ui.SetText(p.grid, grid);
                    p.type.color = p.hit.hover ? S.White : S.Body;
                    y += LineH;
                }
            }
            for (int i = oi; i < objRows.Count; i++) { objRows[i].bg.gameObject.SetActive(false); objRows[i].obj = null; }
            for (int i = pi; i < posRows.Count; i++) posRows[i].bg.gameObject.SetActive(false);
            misObjLbl.gameObject.SetActive(seenObjectives.Count > 0);
            heights[0] = y;
        }

        private static void RefreshFaction(FactionHQ h, bool ours)
        {
            if (h == null)
            {
                Ui.SetText(facName, "-");
                Ui.SetText(facSide, "");
                foreach (TextMeshProUGUI v in facVals) Ui.SetText(v, "-");
                heights[1] = 0f;
                return;
            }
            Ui.SetText(facName, MissionsScreen.Esc((h.faction?.factionName ?? Tag(h))));
            Ui.SetText(facSide, ours ? "Your side" : "Enemy");
            Ui.SetText(facVals[0], UnitConverter.ValueReading(h.factionFunds));
            Ui.SetText(facVals[1], h.factionScore.ToString("N1"));
            Ui.SetText(facVals[2], h.GetWarheadStockpile().ToString());
            for (int i = 0; i < viewChips.Count; i++) C.PaintFilter(viewChips[i], i == view);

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
                            list.Add((Name(a), a.disabled ? "Disabled" : a.AnyHangarsAvailable() ? "Ready" : "No hangars", ""));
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
            float y = 0f;
            for (int i = 0; i < list.Count; i++)
            {
                if (i >= facRows.Count)
                {
                    var k = HangarScreen.Cut(panels[1], "K", Fc.Text, 30f, S.Body, 0, 0, 100, LineH);
                    HangarScreen.ShrinkToFit(k, 22f);
                    var v = S.Label(panels[1], "V", Fc.TextMedium, 30f, S.White, 0, 0, 100, LineH, 0f, TextAlignmentOptions.MidlineRight);
                    var v2 = S.Label(panels[1], "V2", Fc.Text, C.Caption, S.Dim, 0, 0, 100, LineH, 0f, TextAlignmentOptions.MidlineRight);
                    facRows.Add((k, v, v2));
                }
                var row = facRows[i];
                row.k.gameObject.SetActive(true); row.v.gameObject.SetActive(true); row.v2.gameObject.SetActive(true);
                Ui.SetText(row.k, MissionsScreen.Esc(list[i].k ?? ""));
                Ui.SetText(row.v, list[i].v);
                Ui.SetText(row.v2, list[i].v2);
                bool two = !string.IsNullOrEmpty(list[i].v2);
                float vw = Mathf.Ceil(S.Width(row.v)) + 2f, v2w = 190f;
                float right = InW - (two ? v2w : 0f);
                MenuKit.Move(row.k.rectTransform, 0, y, right - vw - 12f, LineH);
                MenuKit.Move(row.v.rectTransform, right - vw, y, vw, LineH);
                MenuKit.Move(row.v2.rectTransform, InW - v2w, y, v2w, LineH);
                y += LineH;
            }
            for (int i = list.Count; i < facRows.Count; i++)
            {
                var row = facRows[i];
                row.k.gameObject.SetActive(false); row.v.gameObject.SetActive(false); row.v2.gameObject.SetActive(false);
            }
            heights[1] = y;
        }

        private static void RefreshMapOptions()
        {
            var o = SceneSingleton<MapOptions>.i;
            if (o == null) return;
            for (int i = 0; i < optSegs.Count; i++)
            {
                bool on = OptValue(o, i);
                C.PaintFilter(optSegs[i].on, on);
                C.PaintFilter(optSegs[i].off, !on);
            }
            for (int i = 0; i < tipSegs.Count; i++) C.PaintFilter(tipSegs[i], (int)o.tooltipType == i);
            int size = Mathf.Clamp(Mathf.RoundToInt((o.iconSize - 0.6f) / 0.2f), 0, 4);
            for (int i = 0; i < sizeSegs.Count; i++) C.PaintFilter(sizeSegs[i], i == size);
        }

        /// <summary>The test range's air start on the map, beside the game's own airbase icons.</summary>
        private static void DrawAirStart(DynamicMap map)
        {
            BaseInfo b = bases.Count > 0 && bases[0].air ? bases[0] : null;
            if (b != null && b.airbase != null && AirbaseIconsRef(map).TryGetValue(b.airbase, out AirbaseMapIcon like) && like != null && like.iconImage != null)
            {
                if (airIcon == null) airIcon = AirStartIcon.Make(like, () => { if (bases.Count > 0 && bases[0].air) Click(bases[0]); });
                airIcon.Follow(map, like);
            }
            else HideAirStart();
        }

        private static void HideAirStart()
        {
            if (airIcon != null && airIcon.gameObject.activeSelf) airIcon.gameObject.SetActive(false);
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
                MenuKit.Move(r.bg.rectTransform, 0, y, InW + 2f * RowSide, RowH);
                y += RowH;
                bool picked = Picked(b);
                Ui.SetText(r.grid, b.grid);
                Ui.SetText(r.name, MissionsScreen.Esc(b.name));
                Ui.SetText(r.status, Status(b.state));
                bool lit = picked || r.hit.hover;
                r.name.color = lit ? S.White : b.state != State.Ready ? S.Dim : S.Body;
                r.status.color = StatusColor(b.state);
                r.bg.SetPicked(picked);
                r.bg.SetFill(r.hit.hover ? S.Hover : Color.clear);
            }
            for (int i = bases.Count; i < rows.Count; i++)
                if (rows[i].bg.gameObject.activeSelf) { rows[i].bg.gameObject.SetActive(false); rows[i].info = null; rows[i].hit.hover = false; }
            rowContent.sizeDelta = new Vector2(InW + 2f * RowSide, y);
            float view = PanelFit.Height(y, C.FootY - C.Edge - C.PanelY - ListTop - C.Gap);
            C.MoveScroller(rowScroll, C.Pad - RowSide, ListTop, InW + 2f * RowSide, view);
            leftBox.sizeDelta = new Vector2(ColW, ListTop + view + C.Gap);

            // the picked base
            BaseInfo sel = home != null ? bases.FirstOrDefault(Picked) : null;
            bool counts = sel != null && !sel.air;
            for (int i = 0; counts && i < 6; i++)
            {
                int n = sel.counts[i];
                Ui.SetText(cardVals[i], n.ToString());
                cardVals[i].color = n > 0 ? S.White : S.Dim;
            }

            // ring and card follow the picked base's icon; with the icon off the map the card waits in the corner
            bool place = false;
            if (counts && AirbaseIconsRef(map).TryGetValue(sel.airbase, out AirbaseMapIcon icon) && icon != null && icon.iconImage != null
                && icon.isActiveAndEnabled)
            {
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(MapCamera(map), icon.iconImage.rectTransform.position);
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(mapOverlay, screen, null, out Vector2 local)
                    && Mathf.Abs(local.x - mapOverlay.rect.center.x) < MapS / 2f && Mathf.Abs(local.y - mapOverlay.rect.center.y) < MapS / 2f)
                {
                    place = true;
                    Vector2 c = local - mapOverlay.rect.center; // relative to the overlay's centre (the anchors)
                    ring.anchoredPosition = c;
                    float cw = card.sizeDelta.x, ch = card.sizeDelta.y;
                    float cx = c.x + 124f, cy = c.y + ch / 2f;
                    if (cx + cw > MapS / 2f - C.Pad) cx = c.x - 124f - cw; // flip to the left near the right edge
                    cy = Mathf.Clamp(cy, -MapS / 2f + ch + C.Pad, MapS / 2f - C.Pad);
                    card.anchoredPosition = new Vector2(cx, cy);
                }
            }
            if (!place) card.anchoredPosition = new Vector2(-MapS / 2f + 60f, MapS / 2f - 60f);
            if (ring.gameObject.activeSelf != place) ring.gameObject.SetActive(place);
            if (card.gameObject.activeSelf != counts) card.gameObject.SetActive(counts);
            DrawAirStart(map);

            for (int i = 0; i < 4; i++) K.PaintTab(tabs[i], i == tab);
            keys.Paint();
            HangarScreen.Paint(goBtn, CanGo);
            bool command = ModCompat.GroundControl.CommandMission;
            if (commandBtn.rt.gameObject.activeSelf != command) commandBtn.rt.gameObject.SetActive(command);
            if (command) HangarScreen.Paint(commandBtn, true);
        }
    }
}

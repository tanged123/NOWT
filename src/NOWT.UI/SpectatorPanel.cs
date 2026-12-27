using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Networking;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// The unit the camera follows when it isn't your own aircraft, as one band of live telemetry along the bottom:
    /// a damage diagram with the missiles on their way to it (<see cref="SpectatorDiagram"/>), who it is, speed, height
    /// and G with their last half minute, target, what it is doing or ordered to do, its weapons, fuel and flares (your
    /// side only, like the game) and the keys that matter there. A missile, a vehicle, a ship and a building each show
    /// what fits them. Takes the place of the game's row of boxes along the bottom (UnitDebug), which keeps running
    /// unseen: the G figure is read from it. Two keys step through the aircraft of the watched side, with Shift through
    /// the aces of every side. After an error the game's boxes return.
    ///
    /// In the command view of an RTS match the same band shows the units selected there, with orders in place of the keys
    /// (<see cref="CommandControls"/>, over <see cref="CommandBridge"/>).
    /// </summary>
    internal static class SpectatorPanel
    {
        private const float W = 1484, H = 236, Pad = 20, Bottom = 14;
        private const float X0 = 228, HeadEnd = 1164, WideX = 874, WideNear = 734, GunX = 1196, GunW = 268; // the columns while watching; CommandShape has them for the command view
        private const float RowA = 60, RowB = 120, HintY = 180;
        private const float MoreGap = 12; // between the panel, the one over it and the tooltip
        private const float GunRow = 26;
        private const int GunRows = 6;
        private const float Every = 0.1f, ScanEvery = 0.25f, SampleEvery = 0.5f, OrdersEvery = 0.2f; // seconds between two reads; two looks for missiles; two points of a graph; two looks at the orders
        private const int Samples = 60;

        private static readonly AccessTools.FieldRef<UnitDebug, GameObject> GameMain = AccessTools.FieldRefAccess<UnitDebug, GameObject>("mainPanel");
        private static readonly AccessTools.FieldRef<UnitDebug, GameObject> GameWeapons = AccessTools.FieldRefAccess<UnitDebug, GameObject>("weaponStationsPanel");
        private static readonly AccessTools.FieldRef<UnitDebug, GameObject> GameLookAt = AccessTools.FieldRefAccess<UnitDebug, GameObject>("lookAtPanel");
        private static readonly AccessTools.FieldRef<UnitDebug, TMP_Text> GameG = AccessTools.FieldRefAccess<UnitDebug, TMP_Text>("gForce");

        private static UnitDebug game;
        private static readonly List<CanvasGroup> veils = new List<CanvasGroup>();
        private const double SlowFrame = 5; // ms, worth a line in the log
        private static int slowTold;
        private static bool failed, veiled, prepared;
        private static UnitDefinition warming; // a small model drawn ahead, so that the first one followed doesn't pay for what is slow only once
        private static float nextFind, nextRead, nextScan;

        private static RectTransform layer, band, panel, foot, hints, gunRule;
        private static Image sideBar, footRule;
        private static TextMeshProUGUI name, kind, killCount, tags, squad, incoming, gunNote;
        private static SpectatorDiagram diagram;
        private static AcesLine acesLine;
        private static Cell speed, altitude, load, small, smallB, wide, wideB;
        private static Cell[] cells;
        private static readonly List<(TextMeshProUGUI name, TextMeshProUGUI count)> gunRows = new List<(TextMeshProUGUI, TextMeshProUGUI)>();

        private static Unit unit;
        private static Turret turret;
        private static readonly SpectatorBoat boat = new SpectatorBoat();
        private static bool dives, aims; // aims: its target and orders are shown
        private static bool climbs, pulls; // the second and third reading are its height and its G
        private const float TagsW = 720f, BesideMax = 170f; // the most the tags may take, and what a longer order gets beside the name
        private static float x0 = X0, headEnd = HeadEnd;
        private static ShipAI shipAI;
        private static bool hintsOwnAircraft, hintsAces, acesAbout, open, ace;
        private static readonly List<SpectatorDiagram.Threat> threats = new List<SpectatorDiagram.Threat>();
        private static readonly SpectatorRadars radars = new SpectatorRadars();
        private static readonly List<Vector3> guides = new List<Vector3>(); // the radars that steer those missiles
        private static readonly FrameCost cost = new FrameCost();
        private static int missiles;
        private static float nearest, nextSample;
        private static string order = "", work = "";
        private static float price;

        // the command view
        private static CommandControls controls;
        private static readonly List<Unit> selected = new List<Unit>();
        private static readonly List<CommandRow> rows = new List<CommandRow>();
        private static Rect room;
        private static bool commanding, several, stores; // stores: a building without weapons, which has its stocks in the middle
        private static bool wasSeveral, wasStores;
        private static CommandShape shape; // null while watching
        private static int laidGuns, laidCards; // what the shape was made for
        private static bool laidStore, laidLines;
        private static float footY = HintY, extra, nextOrders; // the lowest row's height; how much lower it has moved for what found no room

        /// <summary>One figure: its name, its value, and where it helps a bar or a graph under it.</summary>
        private sealed class Cell
        {
            public RectTransform Root, Bar;
            public Vector2 Home; // its place while watching
            public float HomeW;
            public TextMeshProUGUI Caption, Value;
            public Image BarFill;
            public SpectatorGraph Graph;
            public Trace Trace;
            public float Width;
            public bool Used;
        }

        public static void LateUpdate()
        {
            if (failed) return;
            long begin = System.Diagnostics.Stopwatch.GetTimestamp();
            double mod = CommandBridge.ModMs;
            try
            {
                bool on = Plugin.Cfg.HudSpectator.Value && Plugin.Cfg.NewHud.Value && !ModCompat.UiPlus.OwnsHud && Plugin.AllowedHere();
                Find();
                if (veiled != on) Veil(on);
                if (on && game != null && !prepared) { Prepare(); return; }
                bool before = commanding;
                commanding = on && game != null && ModCompat.GroundControl.CommanderActive && CommandBridge.Works;
                Unit watched = commanding ? Selected() : on && game != null ? Watched() : null;
                if (watched == null)
                {
                    if (warming != null)
                    {
                        SpectatorShapes.Shape s = SpectatorShapes.Of(warming);
                        if (s == null || s.View != null || s.Failed) warming = null;
                    }
                    Hide();
                    CommandBridge.Drawn(commanding && !HudCanvas.Hidden, default); // its own bar mustn't flash up when a unit is selected
                    return;
                }
                bool ownAircraft = OwnAircraft();
                if (watched != unit || !layer.gameObject.activeSelf || commanding != before || several != wasSeveral || stores != wasStores) Start(watched);
                if (commanding)
                {
                    acesLine.Hide(); // Theater Command shows them in its top strip
                    controls.Update();
                    Stand();
                    if (Time.unscaledTime < nextRead) return;
                    nextRead = Time.unscaledTime + Every;
                    Read();
                    return;
                }
                CommandBridge.Drawn(false, default);
                if (hints == null || ownAircraft != hintsOwnAircraft || acesAbout != hintsAces) BuildHints(ownAircraft);
                if (!ownAircraft) Keys();
                Place();
                acesLine.Update(W * band.localScale.x, Bottom + H * band.localScale.x);
                if (Time.unscaledTime < nextRead) return;
                nextRead = Time.unscaledTime + Every;
                Read();
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Spectator panel error, using the game's own from now on: {e}");
                try { Hide(); Veil(false); CommandBridge.Drawn(false, default); } catch { /* the scene is going away */ }
            }
            finally
            {
                if (unit != null)
                {
                    double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - begin) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    cost.Add(ms);
                    if (ms > SlowFrame && slowTold++ < 20)
                    {
                        mod = CommandBridge.ModMs - mod;
                        string share = mod > 1 ? $", {mod:F1} of them in Theater Command" : "";
                        Plugin.Log.LogInfo($"Spectator panel: {ms:F1} ms in one frame while watching {unit.unitName}{share}");
                    }
                }
            }
        }

        /// <summary>
        /// Everything that is slow only the first time, done while the mission loads: it took 86 ms when the first unit
        /// was watched. The band is drawn once, invisible, so that its text is ready too; the next frame hides it.
        /// </summary>
        private static void Prepare()
        {
            prepared = true;
            long begin = System.Diagnostics.Stopwatch.GetTimestamp();
            foreach (Type t in new[] { typeof(SpectatorPanel), typeof(SpectatorDiagram), typeof(SpectatorRing), typeof(SpectatorGraph), typeof(SpectatorGlyph),
                typeof(SpectatorShapes), typeof(SpectatorRadars), typeof(SpectatorBoat), typeof(SpectatorAces), typeof(AcesLine), typeof(AcesWatch), typeof(SpectatorOrders), typeof(SpectatorText), typeof(RingMarks), typeof(Trace), typeof(TopView),
                typeof(CommandControls), typeof(CommandBridge), typeof(CommandRow), typeof(CommandLayout) })
                Compile(t);
            SpectatorBoat.Look();
            SpectatorAces.Look();
            SpectatorOrders.Look();
            CommandBridge.Look();
            _ = ModCompat.ModpackBalance.HasTags;
            warming = Encyclopedia.i != null ? Encyclopedia.i.missiles.Find(m => m != null && m.unitPrefab != null) : null;
            Build();
            if (CommandBridge.Works) controls.Warm(GunRow, GunRows);
            layer.GetComponent<CanvasGroup>().alpha = 0f;
            layer.gameObject.SetActive(true);
            Plugin.Log.LogInfo($"Spectator panel: ready, prepared in {(System.Diagnostics.Stopwatch.GetTimestamp() - begin) * 1000.0 / System.Diagnostics.Stopwatch.Frequency:F0} ms");
        }

        /// <summary>Has the runtime translate a class's methods now instead of when each is first called.</summary>
        private static void Compile(Type type)
        {
            const BindingFlags Own = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (MethodInfo m in type.GetMethods(Own))
            {
                if (m.IsAbstract || m.ContainsGenericParameters) continue;
                try { System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(m.MethodHandle); }
                catch (Exception e) { Plugin.Log.LogInfo($"Spectator panel: {type.Name}.{m.Name} is left for its first use: {e.Message}"); }
            }
        }

        /// <summary>The game's boxes belong to the mission's scene, so every mission has new ones.</summary>
        private static void Find()
        {
            if (game != null || Time.unscaledTime < nextFind) return;
            nextFind = Time.unscaledTime + 1f;
            veils.Clear();
            veiled = false;
            SpectatorKills.Clear();
            GameplayUI ui = SceneSingleton<GameplayUI>.i;
            if (ui != null) game = ui.GetComponentInChildren<UnitDebug>(true);
            if (game == null) game = UnityEngine.Object.FindFirstObjectByType<UnitDebug>(FindObjectsInactive.Include);
        }

        /// <summary>Makes the game's boxes invisible. Switching them off wouldn't last: the game turns them on again.</summary>
        private static void Veil(bool on)
        {
            if (game == null) return;
            if (veils.Count == 0)
                foreach (GameObject g in new[] { GameMain(game), GameWeapons(game), GameLookAt(game) })
                {
                    if (g == null) continue;
                    CanvasGroup c = g.GetComponent<CanvasGroup>();
                    veils.Add(c != null ? c : g.AddComponent<CanvasGroup>());
                }
            foreach (CanvasGroup c in veils)
                if (c != null) { c.alpha = on ? 0f : 1f; c.blocksRaycasts = !on; }
            veiled = on;
        }

        /// <summary>You have an aircraft and look at it, not at somebody else's.</summary>
        internal static bool Flying => OwnAircraft() && Watched() == null;

        private static bool OwnAircraft() => GameManager.GetLocalAircraft(out Aircraft own) && !own.disabled;

        /// <summary>The unit to show, or null: your own aircraft has the flight HUD, and menus and the map come first.</summary>
        private static Unit Watched()
        {
            if (PlayerSettings.cinematicMode || GameplayUI.GameIsPaused || DynamicMap.mapMaximized || SpawnScreen.Visible || HangarScreen.Visible
                || ModCompat.GroundControl.CommanderActive || ModCompat.AcesHigh.IntroCinematic) return null;
            CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
            if (cam == null || cam.followingUnit == null || cam.currentState == null
                || cam.currentState == cam.selectionState || cam.currentState == cam.encyclopediaState) return null;
            if (GameManager.GetLocalAircraft(out Aircraft own) && own == cam.followingUnit && !own.disabled) return null;
            return cam.followingUnit;
        }

        /// <summary>
        /// The unit that leads what is selected in the command view, or null. Read a few times a second, and at once after
        /// a click; while nothing is selected every frame, which costs next to nothing.
        /// </summary>
        private static Unit Selected()
        {
            if (HudCanvas.Hidden || GameplayUI.GameIsPaused || MenuClicks.MenuOpen) return null;
            if (unit != null && unit == Lead() && Time.unscaledTime < nextOrders && !controls.Changed && !Input.GetMouseButtonUp(0)) return unit;
            nextOrders = Time.unscaledTime + OrdersEvery;
            controls.Changed = false;
            if (!CommandBridge.Read(selected, rows, out room)) { selected.Clear(); return null; }
            several = selected.Count > 1;
            stores = !several && Lead() is Building && !rows.Exists(r => r.Kind == CommandKind.Weapon);
            if (Lead() == unit && several == wasSeveral && stores == wasStores)
            {
                // other types were added, or it was armed differently: the bar needs another size
                if (several ? Count(CommandKind.Card) != laidCards : stores ? HasStore() != laidStore : Count(CommandKind.Weapon) > laidGuns || (HasStore() && !laidLines)) Start(unit);
                else ShowOrders();
            }
            return Lead();
        }

        /// <summary>The building has something of its own to show or do.</summary>
        private static bool HasStore() => rows.Exists(r => r.Place == CommandPlace.Main && !CommandControls.IsHead(r));

        private static int Count(CommandKind what)
        {
            int n = 0;
            foreach (CommandRow r in rows) if (r.Kind == what) n++;
            return n;
        }

        private static Unit Lead() => selected.Count > 0 ? selected[0] : null;

        private static void Hide()
        {
            unit = null;
            radars.Watch(null);
            if (cost.Frames >= 600) Plugin.Log.LogInfo($"Spectator panel: {cost.Summary()}");
            cost.Clear();
            if (layer != null && layer.gameObject.activeSelf) layer.gameObject.SetActive(false);
        }

        /// <summary>Above what NO Aces High draws along the bottom, like the flight HUD's panels.</summary>
        private static void Place()
        {
            float up = 0f, canvasH = HudCanvas.Rect.rect.height;
            if (!AcesHud.Restyling)
                up = Mathf.Max(ForeignHudMath.BottomInset(ModCompat.AcesHigh.HealthTop, ModCompat.AcesHigh.BottomBand, canvasH),
                    ForeignHudMath.BottomInset(ModCompat.AcesHigh.ThreatTop, ModCompat.AcesHigh.BottomBand, canvasH));
            if (layer.offsetMin.y != up) layer.offsetMin = new Vector2(0f, up);
            float fit = Mathf.Min(1f, HudCanvas.Rect.rect.width / (W + 2 * Bottom)); // a 4:3 screen is narrower than the band
            if (band.localScale.x != fit) band.localScale = new Vector3(fit, fit, 1f);
        }

        /// <summary>In the command view: where there is room beside its windows, and telling it what is covered.</summary>
        private static void Stand()
        {
            float unitsPerPixel = HudCanvas.Rect.rect.height / Screen.height;
            CommandLayout.Fit(room.xMin * unitsPerPixel, room.xMax * unitsPerPixel, HudCanvas.Rect.rect.width, shape.W, Bottom, out float aside, out float fit);
            var at = new Vector2(aside, (Screen.height - room.yMax) * unitsPerPixel + Bottom);
            if (layer.offsetMin.y != 0f) layer.offsetMin = Vector2.zero;
            if (band.anchoredPosition != at) band.anchoredPosition = at;
            if (band.localScale.x != fit) band.localScale = new Vector3(fit, fit, 1f);

            float over = controls.MoreHeight > 0f ? controls.MoreHeight + MoreGap : 0f;
            controls.Place(0f, over, shape.W, over + MoreGap + CommandControls.TipHeight);
            CommandBridge.Drawn(true, Covered());
        }

        private static readonly Vector3[] corners = new Vector3[4];

        /// <summary>The bar and the panel over it, in screen pixels, y down.</summary>
        private static Rect Covered()
        {
            panel.GetWorldCorners(corners); // bottom left, top left, top right, bottom right; pixels on an overlay canvas
            float left = corners[0].x, bottom = corners[0].y, right = corners[2].x, high = corners[2].y;
            if (controls.MoreHeight > 0f)
            {
                controls.MoreBox.GetWorldCorners(corners);
                high = Mathf.Max(high, corners[2].y);
            }
            return Rect.MinMaxRect(Mathf.Floor(left), Mathf.Floor(Screen.height - high), Mathf.Ceil(right), Mathf.Ceil(Screen.height - bottom));
        }

        // ---------- building ----------

        private static void Build()
        {
            layer = HudCanvas.Layer("NOWT.Spectator", 0);
            layer.gameObject.AddComponent<CanvasGroup>();
            band = Ui.Rect("Band", layer);
            band.anchorMin = band.anchorMax = band.pivot = new Vector2(0.5f, 0f);
            band.anchoredPosition = new Vector2(0f, Bottom);
            band.sizeDelta = new Vector2(W, H);
            panel = SS.NBox(band, "Panel", 0, 0, W, H, out _, 20f).rectTransform;

            acesLine = new AcesLine(layer);
            diagram = new SpectatorDiagram(panel, 8, 2, 212);
            incoming = S.Label(panel, "Incoming", Fc.TextMedium, 15, Ui.HudAlert, 4, 210, X0 - 12, 22, 0f, TextAlignmentOptions.Center);
            sideBar = MenuKit.Box(panel, "Side", X0, 18, 5, 28, Color.white);
            name = HangarScreen.Cut(panel, "Name", Fc.Wide, 16, S.White, X0 + 18, 14, 430, 36);
            name.characterSpacing = 6f;
            kind = HangarScreen.Cut(panel, "Type", Fc.TextMedium, 17, S.Body, CommandShape.X0, 35, 200, 22);
            killCount = HangarScreen.Cut(panel, "Kills", Fc.Wide, 11, Ui.HudInk, X0, 14, 100, 36);
            killCount.characterSpacing = 8f;
            tags = HangarScreen.Cut(panel, "Tags", Fc.Wide, 11, S.Dim, HeadEnd - TagsW, 14, TagsW, 36, TextAlignmentOptions.MidlineRight);
            tags.characterSpacing = 8f;

            squad = HangarScreen.Cut(panel, "Squadron", Fc.TextMedium, 15, S.Gold, CommandShape.X0 + CommandShape.HeadX, CommandShape.AceY, 200, CommandShape.AceH);

            speed = MakeCell(panel, "SPEED", X0, RowA, 155, new Trace(Samples, 30f));
            altitude = MakeCell(panel, "ALTITUDE", 408, RowA, 155, new Trace(Samples, 100f));
            load = MakeCell(panel, "LOAD", 588, RowA, 122, new Trace(Samples, 5f, fromZero: true));
            small = MakeCell(panel, "FUEL", WideNear, RowA, 108);
            smallB = MakeCell(panel, "FLARES", WideNear, RowB, 108);
            wide = MakeCell(panel, "TARGET", WideX, RowA, HeadEnd - WideX);
            wideB = MakeCell(panel, "DOING", WideX, RowB, HeadEnd - WideX);
            cells = new[] { speed, altitude, load, small, smallB, wide, wideB };

            gunRule = MenuKit.Box(panel, "WeaponsRule", HeadEnd + 14, 18, 1, HintY - 32, SS.RowLine).rectTransform;
            gunNote = SS.W(panel, "WeaponsNote", 10, S.Faint, GunX, 14, GunW, 28, TextAlignmentOptions.MidlineLeft, 0.08f);
            for (int i = 0; i < GunRows; i++)
            {
                float y = 14 + i * GunRow;
                gunRows.Add((HangarScreen.Cut(panel, "Weapon", Fc.TextMedium, 17, S.Body, GunX, y, GunW - 96, GunRow),
                    S.Label(panel, "Count", Fc.TextMedium, 17, S.White, GunX + GunW - 92, y, 92, GunRow, 0f, TextAlignmentOptions.MidlineRight)));
            }
            // the lowest row stays at the bottom when the panel grows
            foot = Ui.Place(Ui.Rect("Foot", panel), Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(W, H - HintY));
            footRule = MenuKit.Box(foot, "Rule", X0, -1, W - X0 - Pad, 1, SS.RowLine);

            controls = new CommandControls(band, panel, foot);
        }

        private static Cell MakeCell(RectTransform panel, string caption, float x, float y, float w, Trace trace = null)
        {
            var c = new Cell { Root = MenuKit.TL(panel, caption, x, y, w, 60), Home = new Vector2(x, y), HomeW = w, Width = w, Trace = trace };
            c.Caption = SS.W(c.Root, "Caption", 9, S.Dim, 0, 0, w, 16);
            c.Caption.text = caption;
            c.Value = HangarScreen.Cut(c.Root, "Value", Fc.TextMedium, 22, S.White, 0, 15, w, 30);
            c.Bar = MenuKit.Box(c.Root, "Bar", 0, 48, w, 4, S.Faint).rectTransform;
            c.BarFill = MenuKit.Box(c.Bar, "Fill", 0, 0, w, 4, Ui.HudInk);
            c.Bar.gameObject.SetActive(false);
            if (trace == null) return c;
            c.Graph = MenuKit.TL(c.Root, "Graph", 0, 52, w, 34).gameObject.AddComponent<SpectatorGraph>();
            c.Graph.raycastTarget = false;
            return c;
        }

        // ---------- a unit comes into view ----------

        private static void Start(Unit watched)
        {
            unit = watched;
            nextRead = nextScan = nextSample = 0f;
            missiles = 0;
            threats.Clear();
            turret = unit is Aircraft ? null : unit.GetComponentInChildren<Turret>();
            shipAI = unit is Ship ? unit.GetComponent<ShipAI>() : null;
            layer.GetComponent<CanvasGroup>().alpha = 1f;
            layer.gameObject.SetActive(true);
            diagram.Watch(unit);
            guides.Clear();
            radars.Watch(unit);

            GameManager.GetLocalFaction(out Faction mine);
            open = mine == null || (unit.NetworkHQ != null && unit.NetworkHQ.faction == mine);
            wasSeveral = several = commanding && several;
            wasStores = stores = commanding && stores;
            bool known = !commanding || open; // the command view tells about an enemy only what a pilot could see

            bool flies = unit is Aircraft || unit is Missile, building = unit is Building;
            dives = boat.Watch(unit);
            bool details = (flies || dives) && open;
            foreach (Cell c in cells) { c.Trace?.Clear(); c.Bar.gameObject.SetActive(false); }
            Use(speed, !building && !several, "SPEED");
            Use(altitude, !several && (known || flies || dives), dives ? "DEPTH" : flies || unit is PilotDismounted ? "ALTITUDE" : "CONDITION");
            climbs = flies || dives || unit is PilotDismounted;
            pulls = flies && !dives;
            Use(load, !several && known && (flies || dives), dives ? "CONDITION" : "LOAD");
            // half a minute of its speed says little while you give it orders, and makes the bar higher
            speed.Graph.gameObject.SetActive(!commanding);
            altitude.Graph.gameObject.SetActive(!commanding && climbs);
            load.Graph.gameObject.SetActive(!commanding && pulls);
            details = details && !several;
            Use(small, details, dives ? "FLOODING" : unit is Missile ? "MOTOR" : "FUEL");
            Use(smallB, details && !dives, unit is Missile ? "IMPACT IN" : "FLARES");
            aims = known && !several && !stores;
            if (commanding)
            {
                Use(wide, aims && (!building || turret != null), "TARGET");
                Use(wideB, false, "");
            }
            else
            {
                Use(wide, aims && (unit is Aircraft || unit is Missile || turret != null), "TARGET");
                Use(wideB, aims && (unit is Aircraft || unit is Missile || shipAI != null), unit is Missile ? "LAUNCHED BY" : "DOING");
            }
            if (hints != null) hints.gameObject.SetActive(!commanding);
            extra = 0f;
            if (commanding)
            {
                LayCommand();
                ShowOrders();
            }
            else
            {
                controls.Hide();
                LayWatch(details);
            }

            ReadWho();
        }

        /// <summary>The band's places while a unit is watched: the same for all.</summary>
        private static void LayWatch(bool details)
        {
            shape = null;
            squad.gameObject.SetActive(false);
            bool twoLines = AceUnits.NameOf(unit) != null; // its type goes under an ace's own name
            kind.gameObject.SetActive(twoLines);
            x0 = X0;
            headEnd = HeadEnd;
            footY = HintY;
            diagram.Place(8, 2, 212);
            MenuKit.Move(incoming.rectTransform, 4, 210, X0 - 12, 22);
            MenuKit.Move(sideBar.rectTransform, X0, twoLines ? 11 : 18, 5, twoLines ? 44 : 28);
            LayHead(twoLines ? 3 : 14, twoLines ? 35 : 14, twoLines ? 22 : 36);
            foreach (Cell c in cells) Put(c, c.Home.x, c.Home.y, c.HomeW);
            float x = details ? WideX : WideNear;
            Put(wide, x, RowA, HeadEnd - x);
            Put(wideB, x, RowB, HeadEnd - x);
            LayGuns(GunX, GunX + GunW, 14f, HintY - 32);
            Resize();
            band.anchoredPosition = new Vector2(0f, Bottom);
        }

        /// <summary>The bar's places for what is selected: as wide and high as it needs, see <see cref="CommandShape"/>.</summary>
        private static void LayCommand()
        {
            int orders = 0;
            float slot = 0f;
            foreach (CommandRow r in rows)
            {
                if (r.Place == CommandPlace.Order && r.Kind == CommandKind.Button) orders++;
                else if (r.Place == CommandPlace.Slot) slot = Mathf.Max(slot, r.Kind == CommandKind.Slider ? CommandShape.SlotW : controls.SlotTextWidth(r.Text));
            }
            float foot = CommandShape.Foot(orders, slot);
            laidGuns = several || stores ? 0 : Count(CommandKind.Weapon);
            laidCards = Count(CommandKind.Card);
            laidLines = HasStore();
            laidStore = stores && laidLines;
            var shown = new List<Cell>();
            var widths = new List<float>();
            int guns = CommandLayout.Shown(laidGuns, GunRows);
            if (several) shape = CommandShape.Several(Mathf.Min(laidCards, CommandControls.Cards), foot);
            else if (laidStore)
            {
                shape = CommandShape.Store(Count(CommandKind.Stock) > 0, foot);
                shown.Add(altitude);
            }
            else
            {
                foreach ((Cell c, float w) in new[] { (speed, 104f), (altitude, 108f), (load, 90f), (small, 84f), (smallB, FlaresWidth()), (wide, 230f) })
                    if (c.Used) { shown.Add(c); widths.Add(w); }
                ReadPrice();
                WriteWho();
                float beside = killCount.text.Length > 0 ? Mathf.Min(BesideMax, S.Width(killCount)) : 0f; // an order's words change: no need to fit them all
                shape = CommandShape.One(widths, guns, GunsWidth(), foot, laidLines,
                    CommandShape.Head(S.Width(name) + 2f, beside, S.Width(kind) + 2f, S.Width(tags) + 2f, squad.text.Length > 0 ? S.Width(squad) + 2f : 0f), squad.text.Length > 0);
            }
            x0 = CommandShape.X0;
            headEnd = shape.HeadEnd;
            footY = shape.FootY;
            diagram.Place(8, 3, CommandShape.Ring);
            MenuKit.Move(incoming.rectTransform, 2, 150, CommandShape.X0 - 8, 22);
            MenuKit.Move(sideBar.rectTransform, x0, 11, 5, several || laidStore ? 28 : squad.text.Length > 0 && !several ? 64 : 44);
            bool oneLine = several || laidStore; // a building has its own name, and its stocks begin where the second line would be
            LayHead(oneLine ? 10 : 6, oneLine ? 10 : 35, oneLine ? 30 : 22);
            for (int i = 0; i < shown.Count; i++) Put(shown[i], shape.CellX(i), shape.ReadY, shape.CellW(i));
            kind.gameObject.SetActive(!oneLine);
            squad.gameObject.SetActive(!oneLine);
            LayGuns(shape.GunX, shape.Right - FireRoom(), CommandShape.GunY, footY - 24);
            controls.Lay(shape);
            Resize();
        }

        /// <summary>Room for all its flares: a large aircraft has hundreds.</summary>
        private static float FlaresWidth()
        {
            if (!(unit is Aircraft a) || !Flares(a, out _, out int full)) return 84f;
            return Mathf.Max(84f, S.Width(smallB.Value, $"{full}/{full}") + 4f);
        }

        /// <summary>Room for the longest weapon's name, its rounds and FIRE.</summary>
        private static float GunsWidth()
        {
            float names = 0f, counts = 0f;
            foreach (CommandRow r in rows)
            {
                if (r.Kind != CommandKind.Weapon) continue;
                names = Mathf.Max(names, S.Width(gunRows[0].name, r.Label));
                counts = Mathf.Max(counts, S.Width(gunRows[0].count, Rounds(r.Max, r.Max)));
            }
            return Mathf.Min(names, 210f) + 20f + counts + 4f + FireRoom();
        }

        /// <summary>Room for the FIRE buttons, where any weapon can be fired by hand.</summary>
        private static float FireRoom() => rows.Exists(r => r.Kind == CommandKind.Weapon && r.Key.Length > 0) ? CommandControls.FireRoom : 0f;

        private static string Rounds(float left, float full) => $"{Mathf.RoundToInt(left)}/{Mathf.RoundToInt(full)}";

        private static void LayHead(float nameY, float tagsY, float tagsH)
        {
            name.rectTransform.anchoredPosition = new Vector2(x0 + 18, -nameY);
            name.rectTransform.sizeDelta = new Vector2(name.rectTransform.sizeDelta.x, commanding ? 30 : 36);
            killCount.rectTransform.anchoredPosition = new Vector2(killCount.rectTransform.anchoredPosition.x, -nameY);
            killCount.rectTransform.sizeDelta = new Vector2(killCount.rectTransform.sizeDelta.x, commanding ? 30 : 36);
            MenuKit.Move(tags.rectTransform, headEnd - TagsW, tagsY, TagsW, tagsH);
        }

        private static void LayGuns(float x, float countEnd, float top, float ruleH)
        {
            gunRule.gameObject.SetActive(shape == null || shape.GunX > 0f);
            MenuKit.Move(gunRule, headEnd + 14, top + 4, 1, ruleH);
            gunNote.rectTransform.anchoredPosition = new Vector2(x, -top);
            float countW = shape == null ? 92f : S.Width(gunRows[0].count, "0000/0000");
            for (int i = 0; i < GunRows; i++)
            {
                float y = top + i * GunRow;
                MenuKit.Move(gunRows[i].count.rectTransform, countEnd - countW, y, countW, GunRow);
                float room = countEnd - x - 96f;
                if (shape != null && i < laidGuns) room = Mathf.Min(210f, countEnd - x - 24f - CountWidth());
                MenuKit.Move(gunRows[i].name.rectTransform, x, y, Mathf.Max(0f, room), GunRow);
            }
        }

        private static float CountWidth()
        {
            float w = 0f;
            foreach (CommandRow r in rows)
                if (r.Kind == CommandKind.Weapon) w = Mathf.Max(w, S.Width(gunRows[0].count, Rounds(r.Max, r.Max)));
            return w;
        }

        private static void Put(Cell c, float x, float y, float w)
        {
            c.Width = w;
            MenuKit.Move(c.Root, x, y, w, 60);
            c.Value.rectTransform.sizeDelta = new Vector2(w, 30);
            c.Bar.sizeDelta = new Vector2(w, 4);
        }

        /// <summary>What the command view adds: orders, FIRE, cards, stocks. The panel grows for what finds no room beside the readings.</summary>
        private static void ShowOrders()
        {
            float x = stores ? CommandShape.StoreX : x0, y = stores ? CommandShape.StockY : several ? CommandShape.CardY : footY + 2f;
            int lines = controls.Show(rows, x, y, shape.Right - x, shape.Right, CommandShape.GunY, GunRow, GunRows);
            // it stays as high as it was while the same unit is selected
            float by = lines > 0 ? Mathf.Max(extra, y + lines * CommandControls.LineH + 6f - footY) : extra;
            if (by == extra) return;
            extra = by;
            Resize();
        }

        private static void Resize()
        {
            float w = shape != null ? shape.W : W, h = shape != null ? shape.H + extra : H;
            band.sizeDelta = panel.sizeDelta = new Vector2(w, h);
            foot.sizeDelta = new Vector2(w, foot.sizeDelta.y);
            MenuKit.Move(footRule.rectTransform, x0, -1, w - x0 - (shape != null ? CommandShape.Pad : Pad), 1);
        }

        private static void Use(Cell c, bool used, string caption)
        {
            c.Used = used;
            if (c.Root.gameObject.activeSelf != used) c.Root.gameObject.SetActive(used);
            Ui.SetText(c.Caption, caption);
        }

        /// <summary>Its name, kills and tags; read again now and then, as an ace's squadron and the kills change.</summary>
        private static void ReadWho()
        {
            WriteWho();
            PlaceWho();
        }

        /// <summary>The words of the lines above the readings. In the command view the bar takes its width from them.</summary>
        private static void WriteWho()
        {
            FactionHQ hq = unit.NetworkHQ;
            bool known = GameManager.GetLocalHQ(out FactionHQ mine) && mine != null && hq != null;
            ace = SpectatorAces.Read(unit as Aircraft, out string squadron, out string pilot);
            Ui.SetText(squad, commanding && !several ? squadron : "");
            if (!ace) pilot = unit is Aircraft ac && ac.Player != null ? ac.Player.GetDisplayName(PlayerNameContext.Other) : "";
            sideBar.color = ace ? S.Gold : hq == null ? S.Faint : !known ? S.White : hq == mine ? Ui.HudInk : Ui.HudHostile;
            string called = several ? $"{selected.Count} units" : AceUnits.NameOf(unit) ?? (commanding ? CommandBridge.NameOf(unit) : null) ?? unit.unitName ?? "";
            Ui.SetText(name, several || string.IsNullOrEmpty(pilot) || called.Contains(pilot) ? called : $"{called}  {pilot}");
            name.color = ace ? S.Gold : S.White;
            int n = SpectatorKills.Of(unit);
            string beside = commanding ? Head("status") : "";
            // of somebody else's unit it says whose it is and how it looks: that takes the side's place in the tags
            string seen = commanding && !open && !several ? beside : "";
            if (seen.Length > 0) beside = "";
            if (several) n = 0;
            Ui.SetText(killCount, beside.Length > 0 ? beside.ToUpperInvariant() : n > 0 ? $"KILLS {n}" : "");
            killCount.color = beside.Length > 0 ? several ? S.Body : S.Gold : ace ? S.Gold : Ui.HudInk;
            Ui.SetText(tags, Tags(hq, known, mine, commanding ? "" : squadron, seen));
            Ui.SetText(kind, kind.gameObject.activeSelf || commanding ? called.Contains(unit.unitName ?? "") ? "" : unit.unitName : "");
        }

        private static void PlaceWho()
        {
            // an ace's tags are long: the name gives way, then is cut
            float kills = killCount.text.Length > 0 ? S.Width(killCount) + 24f : 0f;
            float tagsW = Mathf.Min(TagsW, S.Width(tags)) + 24f;
            if (kind.gameObject.activeSelf)
            {
                // its type goes under a call sign, with the price at the other end of that line
                kind.rectTransform.sizeDelta = new Vector2(Mathf.Max(60f, headEnd - x0 - 18f - tagsW), 22);
                kind.rectTransform.anchoredPosition = new Vector2(x0 + 18, -35);
                tagsW = 0f;
            }
            if (squad.gameObject.activeSelf) squad.rectTransform.sizeDelta = new Vector2(headEnd - x0 - CommandShape.HeadX, CommandShape.AceH);
            // a long order is cut before the name is
            float space = headEnd - tagsW - (commanding ? Mathf.Min(kills, BesideMax + 24f) : kills) - (x0 + 18);
            float width = Mathf.Min(S.Width(name) + 2f, Mathf.Max(120f, space));
            if (Mathf.Abs(name.rectTransform.sizeDelta.x - width) > 0.5f) name.rectTransform.sizeDelta = new Vector2(width, name.rectTransform.sizeDelta.y);
            float at = x0 + 18 + width + 24;
            killCount.rectTransform.anchoredPosition = new Vector2(at, killCount.rectTransform.anchoredPosition.y);
            killCount.rectTransform.sizeDelta = new Vector2(Mathf.Clamp(headEnd - tagsW - at, 0f, kills), killCount.rectTransform.sizeDelta.y);
        }

        /// <summary>One of the RTS mod's words about the selection that go beside its name; empty without.</summary>
        private static string Head(string key)
        {
            foreach (CommandRow r in rows)
                if (r.Key == key && CommandControls.IsHead(r)) return r.Text;
            return "";
        }

        /// <summary>"ACE, BLACK MERIDIAN, TIER 3   ELITE   ENEMY": what sets this one apart, its side last.</summary>
        private static string Tags(FactionHQ hq, bool known, FactionHQ mine, string squadron, string seen)
        {
            var parts = new List<string>();
            if (commanding && Head("note") is string note && note.Length > 0) parts.Add(note.ToUpperInvariant());
            if (several) return string.Join("    ", parts);
            if (ace && squadron.Length > 0) parts.Add(Coloured(squadron.ToUpperInvariant(), S.Gold));
            else if (!ace && unit is Aircraft ac)
            {
                AircraftTags t = ModCompat.ModpackBalance.TagsOf(ac.definition != null ? ac.definition.jsonKey : null);
                if (t.Tier >= 0) parts.Add(AircraftTags.TierLabels[t.Tier]);
            }
            if (price > 0f) parts.Add(UnitConverter.ValueReading(price).ToUpperInvariant());
            if (seen.Length > 0) parts.Add(hq == null || hq.faction == null ? seen.ToUpperInvariant() : Coloured(seen.ToUpperInvariant(), Ui.HudHostile));
            else if (hq == null || hq.faction == null) parts.Add("NEUTRAL");
            else if (commanding && open) { } // only what is yours takes orders
            else if (known) parts.Add(Coloured(hq == mine ? "FRIENDLY" : "ENEMY", hq == mine ? Ui.HudInk : Ui.HudHostile));
            // an ace's line is long: the short name then
            else parts.Add(((ace ? hq.faction.factionTag : hq.faction.factionExtendedName) ?? hq.faction.factionName ?? "").ToUpperInvariant());
            return string.Join("    ", parts);
        }

        private static string Coloured(string s, Color c) => $"<color={Ui.Hex(c)}>{s}</color>";

        private static void BuildHints(bool ownAircraft)
        {
            hintsOwnAircraft = ownAircraft;
            hintsAces = acesAbout;
            if (hints != null) UnityEngine.Object.Destroy(hints.gameObject);
            hints = MenuKit.TL(foot, "Hints", X0, 0, W - X0 - Pad, 56);
            string next = KeyCapture.Name(Plugin.Cfg.SpectateNextKey.Value), previous = KeyCapture.Name(Plugin.Cfg.SpectatePreviousKey.Value),
                letGo = KeyCapture.Name(Bridge.LetGoKey());
            float x = 0f;
            if (!ownAircraft)
            {
                Hint(previous, "PREVIOUS", ref x);
                Hint(next, "NEXT AIRCRAFT", ref x);
                if (acesAbout && next.Length > 0) Hint($"SHIFT + {next}", "NEXT ACE", ref x);
                Hint(GameKey("Change Spectate Faction"), "NEAREST ENEMY", ref x);
                Hint(letGo, "LET GO", ref x);
            }
            Hint(GameKey("Cycle Look At"), "HOLD: SEE ITS TARGET", ref x);
            Hint(GameKey("Map"), ownAircraft ? "MAP" : "MAP AND HANGAR", ref x);
            if (x <= 0f) return;
            x -= 26f;
            float scale = Mathf.Min(0.78f, (W - X0 - Pad) / x);
            hints.localScale = new Vector3(scale, scale, 1f);
            hints.anchoredPosition = new Vector2(X0, -(H - HintY - 56f * scale) / 2f);
        }

        private static void Hint(string key, string what, ref float x)
        {
            if (!string.IsNullOrEmpty(key)) x = MissionsScreen.KeyHint(hints, x, key, what) + 26f;
        }

        /// <summary>The key or mouse button one of the game's actions is on; empty when it has none.</summary>
        private static string GameKey(string action)
        {
            Rewired.Player p = GameManager.playerInput;
            if (p == null) return "";
            ActionElementMap key = p.controllers.maps.GetFirstElementMapWithAction(ControllerType.Keyboard, action, true);
            if (key != null) return KeyCapture.Name(key.keyCode, KeyCapture.Flags(key));
            ActionElementMap button = p.controllers.maps.GetFirstElementMapWithAction(ControllerType.Mouse, action, true);
            return button != null ? KeyCapture.Name(KeyCapture.MouseKey(button.elementIdentifierName)) : "";
        }

        // ---------- keys ----------

        private static void Keys()
        {
            if (Cursor.visible) return; // a menu or the chat box has the keys
            int dir = Pressed(Plugin.Cfg.SpectateNextKey.Value) ? 1 : Pressed(Plugin.Cfg.SpectatePreviousKey.Value) ? -1 : 0;
            if (dir != 0) Step(dir, Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
        }

        private static bool Pressed(KeyCode k) => k != KeyCode.None && Input.GetKeyDown(k);

        /// <summary>
        /// The next or previous aircraft of the watched unit's side, or of the aces of every side. Like the game's own
        /// switch, it only offers what your side is tracking, so it gives away nothing the map doesn't show.
        /// </summary>
        private static void Step(int dir, bool aces)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            FactionHQ mine = map != null ? map.HQ : null;
            var list = new List<Aircraft>();
            foreach (Unit u in UnitRegistry.allUnits)
                if (u is Aircraft a && a != null && !a.disabled && (aces ? AceUnits.IsAce(a) : a.NetworkHQ == unit.NetworkHQ) && CanSee(a, mine)) list.Add(a);
            int i = SpectatorText.Step(list.Count, unit is Aircraft now ? list.IndexOf(now) : -1, dir);
            if (i < 0 || list[i] == unit) return;
            SceneSingleton<CameraStateManager>.i.SetFollowingUnit(list[i]);
            if (map == null) return;
            map.DeselectAllIcons();
            map.SelectIcon(list[i]);
        }

        private static bool CanSee(Aircraft a, FactionHQ mine) => mine == null || a.NetworkHQ == mine || mine.IsTargetBeingTracked(a);

        // ---------- contents ----------

        private static void Read()
        {
            bool gone = unit.disabled;
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + ScanEvery;
                Scan(gone);
                ReadPrice();
                ReadWho();
                ReadWeapons(gone);
            }
            bool sample = Time.unscaledTime >= nextSample;
            if (sample) nextSample = Time.unscaledTime + SampleEvery;

            if (dives) boat.Read();
            float hull = dives ? boat.Hull : float.NaN, condition = float.IsNaN(hull) ? Condition() : hull;
            bool known = !commanding || open;
            radars.Read(guides);
            diagram.Update(gone, known ? hull : 1f, threats, radars.Marks, known);
            ReadFlight(gone, condition, sample);
            if (small.Used) ReadStores();
            if (aims) ReadAims(gone);

            Ui.SetText(incoming, missiles > 0 ? SpectatorText.Incoming(missiles, UnitConverter.DistanceReading(nearest)) : "");
            incoming.color = Ui.HudAlert;
        }

        private static void ReadPrice()
        {
            if (!SpectatorOrders.Read(unit, out order, out work, out price)) { order = work = ""; price = 0f; }
        }

        private static void ReadFlight(bool gone, float condition, bool sample)
        {
            float height = unit.GlobalPosition().y, sound = LevelInfo.GetSpeedOfSound(height);
            Set(speed, unit is GroundVehicle ? UnitConverter.SpeedReadingGround(unit.speed)
                : unit.speed > sound ? $"M {unit.speed / sound:F2}" : UnitConverter.SpeedReading(unit.speed));
            if (sample) Graph(speed, unit.speed);
            if (climbs)
            {
                Set(altitude, UnitConverter.AltitudeReading(dives ? boat.Depth : unit.radarAlt), S.White);
                if (sample) Graph(altitude, height); // over the ground it jumps with every hill
            }
            else if (altitude.Used) ShowCondition(altitude, gone, condition);
            if (!load.Used) return;
            if (dives) { ShowCondition(load, gone, condition); return; }
            if (!pulls) return;
            TMP_Text g = GameG(game); // follows the camera, which may be elsewhere in the command view
            string text = commanding && unit is Aircraft a ? $"{a.gForce:F1}g" : commanding ? "" : g != null ? g.text : "";
            Set(load, text, S.White);
            if (sample && float.TryParse(text.TrimEnd('g', ' '), out float pull)) Graph(load, pull);
        }

        private static void ShowCondition(Cell cell, bool gone, float condition)
        {
            bool bad = gone || condition < 0.35f;
            Set(cell, SpectatorText.Condition(condition, gone), bad ? S.Red : S.White);
            Bar(cell, gone ? 0f : condition, bad ? S.Red : Ui.HudInk);
        }

        /// <summary>An aircraft's fuel and flares; the water in a submarine; a missile's motor and the time to its target.</summary>
        private static void ReadStores()
        {
            if (dives)
            {
                bool wet = boat.Flooded >= 0.005f;
                Set(small, SpectatorText.Flooding(boat.Flooded), wet ? S.Red : S.White);
                Bar(small, boat.Flooded, S.Red);
                return;
            }
            if (unit is Missile m)
            {
                bool burns = m.EngineOn();
                Set(small, burns ? "Burning" : "Coasting", burns ? S.White : S.Dim);
                string impact = "";
                if (UnitRegistry.TryGetUnit(m.targetID, out Unit t) && t != null && !m.disabled)
                {
                    Vector3 way = t.transform.position - m.transform.position;
                    impact = SpectatorText.Impact(way.magnitude, Vector3.Dot(Velocity(m) - Velocity(t), way.normalized));
                }
                Set(smallB, impact.Length > 0 ? impact : "No time", impact.Length > 0 ? S.White : S.Dim);
                return;
            }
            if (!(unit is Aircraft a)) return;
            float fuel = a.GetFuelLevel();
            Set(small, $"{Mathf.RoundToInt(fuel * 100f)}%", fuel < 0.15f ? S.Red : S.White);
            Bar(small, fuel, fuel < 0.15f ? S.Red : Ui.HudInk);
            if (Flares(a, out int left, out int full)) Set(smallB, $"{left}/{full}", left > 0 ? S.White : S.Red);
            else Set(smallB, "None", S.Dim);
        }

        /// <summary>The flares left in all its ejectors, and how many it began with. False without any ejector.</summary>
        private static bool Flares(Aircraft a, out int left, out int full)
        {
            left = full = 0;
            if (a.countermeasureManager == null || !a.countermeasureManager.TryGetFlareEjector(out FlareEjector f)) return false;
            foreach (FlareEjector e in Ejectors(a)) { left += e.GetAmmo(); full += e.GetMaxAmmo(); }
            if (full == 0) { left = f.GetAmmo(); full = f.GetMaxAmmo(); }
            return true;
        }

        private static FlareEjector[] ejectors;
        private static Aircraft ejectorsOf;

        private static FlareEjector[] Ejectors(Aircraft a)
        {
            if (ejectorsOf != a) { ejectorsOf = a; ejectors = a.GetComponentsInChildren<FlareEjector>(); }
            return Array.FindAll(ejectors, e => e != null);
        }

        private static Vector3 Velocity(Unit u) => u.rb != null ? u.rb.linearVelocity : Vector3.zero;

        private static void ReadAims(bool gone)
        {
            // While a key turns the camera to another unit, that one is named in the target's place.
            Unit target = null;
            bool looking = !commanding && SceneSingleton<CameraStateManager>.i.orbitState.TryGetLookAtUnit(out target);
            if (!looking) target = gone ? null : Target();
            Ui.SetText(wide.Caption, looking ? "LOOKING AT" : "TARGET");
            Set(wide, target == null ? "None" : $"{AceUnits.Called(target)}, {UnitConverter.DistanceReading(Vector3.Distance(target.transform.position, unit.transform.position))}",
                target != null ? S.White : S.Dim);

            if (commanding)
            {
                // its order stands beside its name, so this is for what it builds and shoots at
                bool builds = work.Length > 0 && !gone;
                float part = -1f;
                if (builds)
                {
                    string what = SpectatorText.Work(work, out part);
                    Ui.SetText(wide.Caption, "WORKING ON");
                    Set(wide, part >= 0f ? $"{what}, {Mathf.RoundToInt(part * 100f)}%" : what, S.White);
                }
                if (part >= 0f) Bar(wide, part, S.Gold);
                else if (wide.Bar.gameObject.activeSelf) wide.Bar.gameObject.SetActive(false);
                if (builds || turret != null || unit is Aircraft || unit is Missile) return;
                Ui.SetText(wide.Caption, "ORDER");
                Set(wide, order.Length > 0 && !gone ? order : "None", order.Length > 0 && !gone ? S.White : S.Dim);
                return;
            }

            // In an RTS match what it was told to do or build says more than what its pilot is up to.
            bool building = work.Length > 0, ordered = order.Length > 0;
            bool always = unit is Aircraft || unit is Missile || shipAI != null;
            Use(wideB, always || building || ordered, unit is Missile ? "LAUNCHED BY" : building ? "WORKING ON" : ordered ? "ORDER" : "DOING");
            float done = -1f;
            if (unit is Missile m) Set(wideB, m.owner != null ? AceUnits.Called(m.owner) : "Unknown", m.owner != null ? S.White : S.Dim);
            else if (building && !gone)
            {
                string what = SpectatorText.Work(work, out done);
                Set(wideB, done >= 0f ? $"{what}, {Mathf.RoundToInt(done * 100f)}%" : what, S.White);
            }
            else if (ordered && !gone) Set(wideB, order, S.White);
            else
            {
                string doing = gone ? "Destroyed" : dives && boat.Doing.Length > 0 ? boat.Doing : SpectatorText.Doing(State());
                Set(wideB, doing.Length > 0 ? doing : "Unknown", gone ? S.Red : doing.Length > 0 ? S.White : S.Dim);
            }
            if (done >= 0f) Bar(wideB, done, S.Gold);
            else if (wideB.Bar.gameObject.activeSelf) wideB.Bar.gameObject.SetActive(false);
            // a builder on its way has both: the order goes where an unarmed vehicle has no target
            if (building && ordered && turret == null && !(unit is Aircraft) && !looking)
            {
                Use(wide, true, "ORDER");
                Set(wide, order, S.White);
            }
            else if (turret == null && !(unit is Aircraft) && !(unit is Missile)) Use(wide, looking, "LOOKING AT");
        }

        private static void Set(Cell cell, string text, Color? color = null)
        {
            if (!cell.Used) return;
            Ui.SetText(cell.Value, text);
            if (color.HasValue && cell.Value.color != color.Value) cell.Value.color = color.Value;
        }

        private static void Bar(Cell cell, float share, Color c)
        {
            if (!cell.Bar.gameObject.activeSelf) cell.Bar.gameObject.SetActive(true);
            float w = Mathf.Round(cell.Width * Mathf.Clamp01(share));
            if (cell.BarFill.rectTransform.sizeDelta.x != w) cell.BarFill.rectTransform.sizeDelta = new Vector2(w, 4);
            if (cell.BarFill.color != c) cell.BarFill.color = c;
        }

        private static void Graph(Cell cell, float value)
        {
            if (!cell.Graph.gameObject.activeSelf) return;
            cell.Trace.Add(value);
            cell.Graph.color = cell == load ? S.Gold : Ui.HudInk;
            cell.Graph.Set(cell.Trace);
        }

        /// <summary>What is left of the unit's parts, 0 to 1.</summary>
        private static float Condition()
        {
            if (unit.partLookup == null || unit.partLookup.Count == 0) return 1f;
            float left = 0f;
            foreach (UnitPart part in unit.partLookup)
                if (part != null) left += Mathf.Clamp01(part.hitPoints / 100f);
            return left / unit.partLookup.Count;
        }

        private static Unit Target()
        {
            if (unit is Missile m) return UnitRegistry.TryGetUnit(m.targetID, out Unit t) ? t : null;
            if (dives && boat.Target != null) return boat.Target;
            if (unit is Aircraft a)
            {
                List<Unit> list = a.weaponManager != null ? a.weaponManager.GetTargetList() : null;
                return list != null && list.Count > 0 ? list[0] : null;
            }
            return turret != null ? turret.GetTarget() : null;
        }

        private static string State()
        {
            if (shipAI != null) return shipAI.state.ToString();
            return unit is Aircraft a && a.pilots != null && a.pilots.Length > 0 && a.pilots[0] != null ? a.pilots[0].GetCurrentState() : "";
        }

        /// <summary>Where a place is from the unit's nose, in degrees clockwise. By compass heading, so a roll doesn't turn it.</summary>
        internal static float Bearing(Unit from, Vector3 place)
        {
            Vector3 way = place - from.transform.position, nose = from.transform.forward;
            nose.y = 0f;
            if (nose.sqrMagnitude < 0.01f) nose = -from.transform.up; // straight up or down
            return Mathf.DeltaAngle(Mathf.Atan2(nose.x, nose.z) * Mathf.Rad2Deg, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
        }

        /// <summary>The live missiles guiding on the watched unit, the sides they come from and the nearest; and whether there are aces to watch.</summary>
        private static void Scan(bool gone)
        {
            missiles = 0;
            nearest = float.MaxValue;
            threats.Clear();
            guides.Clear();
            bool aces = false;
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            FactionHQ mine = map != null ? map.HQ : null;
            foreach (Unit u in UnitRegistry.allUnits)
            {
                if (u is Aircraft a) aces = aces || (a != null && a != unit && !a.disabled && AceUnits.IsAce(a) && CanSee(a, mine));
                if (gone || !(u is Missile m) || m == null || m.disabled || m == unit || m.targetID != unit.persistentID) continue;
                missiles++;
                Vector3 way = m.transform.position - unit.transform.position;
                threats.Add(new SpectatorDiagram.Threat { Bearing = Bearing(unit, m.transform.position), Urgency = RingMarks.Urgency(way.magnitude) });
                string seeker = m.GetSeekerType();
                if (seeker == "ARH" || seeker == "SARH") guides.Add(m.GetEvasionPoint().ToLocalPosition());
                nearest = Mathf.Min(nearest, way.magnitude);
            }
            acesAbout = aces;
        }

        /// <summary>The weapons as the RTS mod lists them, so that each has its FIRE button beside it.</summary>
        private static void ReadCommandWeapons(bool gone)
        {
            int n = 0, i = 0;
            if (!several && !gone)
                foreach (CommandRow r in rows) if (r.Kind == CommandKind.Weapon) n++;
            Ui.SetText(gunNote, "");
            int shown = CommandLayout.Shown(n, GunRows);
            foreach (CommandRow r in rows)
            {
                if (r.Kind != CommandKind.Weapon || i >= shown) continue;
                Gun(i, r.Label, Rounds(r.Value, r.Max), r.Value > 0f);
                i++;
            }
            if (shown < n) Gun(i++, $"and {n - shown} more", "", false);
            for (; i < GunRows; i++)
            {
                gunRows[i].name.gameObject.SetActive(false);
                gunRows[i].count.gameObject.SetActive(false);
            }
        }

        private static void Gun(int row, string what, string rounds, bool left)
        {
            gunRows[row].name.gameObject.SetActive(true);
            gunRows[row].count.gameObject.SetActive(true);
            Ui.SetText(gunRows[row].name, what);
            Ui.SetText(gunRows[row].count, rounds);
            gunRows[row].count.color = left ? S.White : S.Faint;
        }

        private static readonly List<WeaponInfo> infos = new List<WeaponInfo>();

        /// <summary>The weapons left, one row a kind. Your own side's only, or everyone's when you are on no side.</summary>
        private static void ReadWeapons(bool gone)
        {
            infos.Clear();
            if (commanding)
            {
                ReadCommandWeapons(gone);
                return;
            }
            if (!gone && open)
                foreach (WeaponStation w in unit.weaponStations)
                    if (w != null && w.WeaponInfo != null && !infos.Contains(w.WeaponInfo)) infos.Add(w.WeaponInfo);
            Ui.SetText(gunNote, infos.Count > 0 ? "" : unit is Missile ? "MISSILE" : open || gone ? "NO WEAPONS" : "WEAPONS NOT KNOWN");
            infos.Sort((a, b) => a.costPerRound.CompareTo(b.costPerRound));
            bool more = infos.Count > GunRows;
            for (int i = 0; i < GunRows; i++)
            {
                bool used = i < infos.Count;
                gunRows[i].name.gameObject.SetActive(used);
                gunRows[i].count.gameObject.SetActive(used);
                if (!used) continue;
                if (more && i == GunRows - 1)
                {
                    Ui.SetText(gunRows[i].name, $"and {infos.Count - i} more");
                    Ui.SetText(gunRows[i].count, "");
                    continue;
                }
                int left = 0, full = 0, spare = 0;
                foreach (WeaponStation w in unit.weaponStations)
                {
                    if (w == null || w.WeaponInfo != infos[i]) continue;
                    left += w.Ammo;
                    full += w.FullAmmo;
                    spare += w.GetAmmoTotal() - w.Ammo;
                }
                Ui.SetText(gunRows[i].name, infos[i].weaponName);
                Ui.SetText(gunRows[i].count, spare > 0 ? $"{left}/{full} +{spare}" : $"{left}/{full}");
                gunRows[i].count.color = left > 0 ? S.White : S.Faint;
            }
        }
    }
}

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
        private const float X0 = 228, HeadEnd = 1164, WideX = 874, WideNear = 734, GunX = 1196, GunW = 268, Shift = 60; // the columns; how far the weapons reach left to make room for FIRE
        private const float RowA = 60, RowB = 120, HintY = 180;
        private const float WarnW = 720, WarnH = 38, WarnGap = 12;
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
        private static float nextFind, nextRead, nextScan;

        private static RectTransform layer, band, panel, foot, hints, warn, gunRule;
        private static Image sideBar;
        private static TextMeshProUGUI name, killCount, tags, warnText, gunNote;
        private static Neon warnNeon;
        private static SpectatorDiagram diagram;
        private static Cell speed, altitude, load, small, smallB, wide, wideB;
        private static Cell[] cells;
        private static readonly List<(TextMeshProUGUI name, TextMeshProUGUI count)> gunRows = new List<(TextMeshProUGUI, TextMeshProUGUI)>();

        private static Unit unit;
        private static Turret turret;
        private static readonly SpectatorBoat boat = new SpectatorBoat();
        private static bool dives, aims; // aims: its target and orders are shown
        private static float headEnd = HeadEnd, gunX = GunX;
        private static ShipAI shipAI;
        private static bool hintsOwnAircraft, hintsAces, acesAbout, open, ace;
        private static readonly List<float> threats = new List<float>();
        private static readonly SpectatorRadars radars = new SpectatorRadars();
        private static readonly List<Vector3> guides = new List<Vector3>(); // the radars that steer those missiles
        private static readonly FrameCost cost = new FrameCost();
        private static int missiles;
        private static float nearest, nearestFrom, nextSample;
        private static string order = "", work = "";
        private static float price;

        // the command view
        private static CommandControls controls;
        private static readonly List<Unit> selected = new List<Unit>();
        private static readonly List<CommandRow> rows = new List<CommandRow>();
        private static Rect room;
        private static bool commanding, several, stores; // stores: a building without weapons, which has its stocks in the middle
        private static bool wasSeveral, wasStores;
        private static float extra, nextOrders; // how much higher the panel is than usual

        /// <summary>One figure: its name, its value, and where it helps a bar or a graph under it.</summary>
        private sealed class Cell
        {
            public RectTransform Root, Bar;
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
                    Hide();
                    CommandBridge.Drawn(commanding && !HudCanvas.Hidden, default); // its own bar mustn't flash up when a unit is selected
                    return;
                }
                bool ownAircraft = OwnAircraft();
                if (watched != unit || !layer.gameObject.activeSelf || commanding != before || several != wasSeveral || stores != wasStores) Start(watched);
                if (commanding)
                {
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
                    if (ms > SlowFrame && slowTold++ < 20) Plugin.Log.LogInfo($"Spectator panel: {ms:F1} ms in one frame while watching {unit.unitName}");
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
                typeof(SpectatorShapes), typeof(SpectatorRadars), typeof(SpectatorBoat), typeof(SpectatorAces), typeof(SpectatorOrders), typeof(SpectatorText), typeof(Trace), typeof(TopView),
                typeof(CommandControls), typeof(CommandBridge), typeof(CommandRow), typeof(CommandLayout) })
                Compile(t);
            SpectatorBoat.Look();
            SpectatorAces.Look();
            SpectatorOrders.Look();
            CommandBridge.Look();
            _ = ModCompat.ModpackBalance.HasTags;
            Build();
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
            if (Lead() == unit) ShowOrders();
            return Lead();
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
            CommandLayout.Fit(room.xMin * unitsPerPixel, room.xMax * unitsPerPixel, HudCanvas.Rect.rect.width, W, Bottom, out float aside, out float fit);
            var at = new Vector2(aside, (Screen.height - room.yMax) * unitsPerPixel + Bottom);
            if (layer.offsetMin.y != 0f) layer.offsetMin = Vector2.zero;
            if (band.anchoredPosition != at) band.anchoredPosition = at;
            if (band.localScale.x != fit) band.localScale = new Vector3(fit, fit, 1f);

            float over = controls.MoreHeight > 0f ? controls.MoreHeight + WarnGap : 0f, warned = warn.gameObject.activeSelf ? WarnH + WarnGap : 0f;
            float top = -(WarnH + WarnGap); // the panel's top edge from the band's
            var warnAt = new Vector2((W - WarnW) / 2f, top + over + WarnGap + WarnH);
            if (warn.anchoredPosition != warnAt) warn.anchoredPosition = warnAt;
            controls.Place(X0, top + over, W, top + over + warned + WarnGap + CommandControls.TipHeight);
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
            band.sizeDelta = new Vector2(W, H + WarnGap + WarnH);
            panel = SS.NBox(band, "Panel", 0, WarnH + WarnGap, W, H, out _, 20f).rectTransform;

            diagram = new SpectatorDiagram(panel, 8, 12, 212);
            sideBar = MenuKit.Box(panel, "Side", X0, 18, 5, 28, Color.white);
            name = HangarScreen.Cut(panel, "Name", Fc.Wide, 16, S.White, X0 + 18, 14, 430, 36);
            name.characterSpacing = 6f;
            killCount = SS.W(panel, "Kills", 11, Ui.HudInk, X0, 14, 100, 36, TextAlignmentOptions.MidlineLeft, 0.08f);
            tags = HangarScreen.Cut(panel, "Tags", Fc.Wide, 11, S.Dim, HeadEnd - 560, 14, 560, 36, TextAlignmentOptions.MidlineRight);
            tags.characterSpacing = 8f;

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
            MenuKit.Box(foot, "Rule", X0, -1, W - X0 - Pad, 1, SS.RowLine);

            warn = SS.NBox(band, "Missiles", (W - WarnW) / 2f, 0, WarnW, WarnH, out warnNeon).rectTransform;
            warnText = SS.W(warn, "Text", 14, S.White, 0, 0, WarnW, WarnH, TextAlignmentOptions.Center, 0.1f);
            controls = new CommandControls(band, panel, foot, X0, W - Pad);
        }

        private static Cell MakeCell(RectTransform panel, string caption, float x, float y, float w, Trace trace = null)
        {
            var c = new Cell { Root = MenuKit.TL(panel, caption, x, y, w, 60), Width = w, Trace = trace };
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
            altitude.Graph.gameObject.SetActive(flies || dives || unit is PilotDismounted);
            bool rounds = commanding && known && !flies && !dives && rows.Exists(r => r.Kind == CommandKind.Weapon);
            Use(load, !several && known && (flies || dives || rounds), dives ? "CONDITION" : rounds ? "AMMO" : "LOAD");
            load.Graph.gameObject.SetActive(flies && !dives);
            details = details && !several;
            Use(small, details, dives ? "FLOODING" : unit is Missile ? "MOTOR" : "FUEL");
            Use(smallB, details && !dives, unit is Missile ? "IMPACT IN" : "FLARES");
            aims = known && !several && !stores;
            Use(wide, aims && (unit is Aircraft || unit is Missile || turret != null), "TARGET");
            Use(wideB, aims && (unit is Aircraft || unit is Missile || shipAI != null), unit is Missile ? "LAUNCHED BY" : "DOING");
            MenuKit.Move(altitude.Root, stores ? X0 : 408, RowA, altitude.Width, 60);
            gunX = GunX - (commanding ? Shift : 0f);
            headEnd = several || stores ? W - Pad : HeadEnd - (commanding ? Shift : 0f);
            tags.rectTransform.anchoredPosition = new Vector2(headEnd - 560, -14);
            gunRule.gameObject.SetActive(!several && !stores);
            gunRule.anchoredPosition = new Vector2(headEnd + 14, -18);
            gunNote.rectTransform.anchoredPosition = new Vector2(gunX, -14);
            float countEnd = GunX + GunW - (commanding ? CommandControls.FireRoom : 0f);
            foreach ((TextMeshProUGUI gun, TextMeshProUGUI count) in gunRows)
            {
                gun.rectTransform.anchoredPosition = new Vector2(gunX, gun.rectTransform.anchoredPosition.y);
                gun.rectTransform.sizeDelta = new Vector2(countEnd - gunX - (commanding ? 88f : 96f), GunRow);
                count.rectTransform.anchoredPosition = new Vector2(countEnd - 92, count.rectTransform.anchoredPosition.y);
            }
            foreach (Cell c in new[] { wide, wideB })
            {
                float x = details ? WideX : WideNear;
                if (commanding && details) x -= 20f;
                c.Width = headEnd - x;
                MenuKit.Move(c.Root, x, c == wide ? RowA : RowB, c.Width, 60);
                c.Value.rectTransform.sizeDelta = new Vector2(c.Width, 30);
                c.Bar.sizeDelta = new Vector2(c.Width, 4);
            }
            if (hints != null) hints.gameObject.SetActive(!commanding);
            if (commanding) ShowOrders();
            else
            {
                controls.Hide();
                Grow(0f);
                band.anchoredPosition = new Vector2(0f, Bottom);
                warn.anchoredPosition = new Vector2((W - WarnW) / 2f, 0f);
            }

            ReadWho();
        }

        /// <summary>What the command view adds: orders, FIRE, cards, stocks. The panel grows for what finds no room beside the readings.</summary>
        private static void ShowOrders()
        {
            float x = stores ? 408f : X0, y = stores || several ? RowA : HintY + 2f;
            float height = unit is Aircraft a && !several ? a.GlobalPosition().y : float.NaN;
            int lines = controls.Show(rows, x, y, W - Pad - x, GunX + GunW, 14f, GunRow, GunRows, height);
            Grow(lines > 0 ? Mathf.Max(0f, y + lines * CommandControls.LineH + 6f - HintY) : 0f);
        }

        private static void Grow(float by)
        {
            if (by == extra) return;
            extra = by;
            band.sizeDelta = new Vector2(W, H + WarnGap + WarnH + by);
            panel.sizeDelta = new Vector2(W, H + by);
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
            FactionHQ hq = unit.NetworkHQ;
            bool known = GameManager.GetLocalHQ(out FactionHQ mine) && mine != null && hq != null;
            ace = SpectatorAces.Read(unit as Aircraft, out string squadron, out string pilot);
            if (!ace) pilot = unit is Aircraft ac && ac.Player != null ? ac.Player.GetDisplayName(PlayerNameContext.Other) : "";
            sideBar.color = ace ? S.Gold : hq == null ? S.Faint : !known ? S.White : hq == mine ? Ui.HudInk : Ui.HudHostile;
            string called = several ? $"{selected.Count} units" : (commanding ? CommandBridge.NameOf(unit) : null) ?? unit.unitName ?? "";
            Ui.SetText(name, several || string.IsNullOrEmpty(pilot) || called.Contains(pilot) ? called : $"{called}  {pilot}");
            name.color = ace ? S.Gold : S.White;
            int n = SpectatorKills.Of(unit);
            string beside = commanding ? Head("status") : "";
            if (several) n = 0;
            Ui.SetText(killCount, beside.Length > 0 ? beside.ToUpperInvariant() : n > 0 ? $"KILLS {n}" : "");
            killCount.color = beside.Length > 0 ? several ? S.Body : S.Gold : ace ? S.Gold : Ui.HudInk;
            Ui.SetText(tags, Tags(hq, known, mine, squadron));
            // an ace's tags are long: the name gives way, then is cut
            float kills = killCount.text.Length > 0 ? S.Width(killCount) + 24f : 0f;
            float space = headEnd - Mathf.Min(560f, S.Width(tags)) - 24f - kills - (X0 + 18);
            float width = Mathf.Min(S.Width(name) + 2f, Mathf.Max(120f, space));
            if (Mathf.Abs(name.rectTransform.sizeDelta.x - width) > 0.5f) name.rectTransform.sizeDelta = new Vector2(width, 36);
            killCount.rectTransform.anchoredPosition = new Vector2(X0 + 18 + width + 24, killCount.rectTransform.anchoredPosition.y);
        }

        /// <summary>One of the RTS mod's words about the selection that go beside its name; empty without.</summary>
        private static string Head(string key)
        {
            foreach (CommandRow r in rows)
                if (r.Key == key && CommandControls.IsHead(r)) return r.Text;
            return "";
        }

        /// <summary>"ACE, BLACK MERIDIAN, TIER 3   ELITE   ENEMY": what sets this one apart, its side last.</summary>
        private static string Tags(FactionHQ hq, bool known, FactionHQ mine, string squadron)
        {
            var parts = new List<string>();
            if (commanding && Head("note") is string note && note.Length > 0) parts.Add(note.ToUpperInvariant());
            if (several) return string.Join("    ", parts);
            if (ace) parts.Add(Coloured(squadron, S.Gold));
            else if (unit is Aircraft ac)
            {
                AircraftTags t = ModCompat.ModpackBalance.TagsOf(ac.definition != null ? ac.definition.jsonKey : null);
                if (t.Tier >= 0) parts.Add(AircraftTags.TierLabels[t.Tier]);
            }
            if (price > 0f) parts.Add(UnitConverter.ValueReading(price).ToUpperInvariant());
            if (hq == null || hq.faction == null) parts.Add("NEUTRAL");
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
            string next = KeyCapture.Name(Plugin.Cfg.SpectateNextKey.Value), previous = KeyCapture.Name(Plugin.Cfg.SpectatePreviousKey.Value);
            float x = 0f;
            if (!ownAircraft)
            {
                Hint(previous, "PREVIOUS", ref x);
                Hint(next, "NEXT AIRCRAFT", ref x);
                if (acesAbout && next.Length > 0) Hint($"SHIFT + {next}", "NEXT ACE", ref x);
                Hint(GameKey("Change Spectate Faction"), "NEAREST ENEMY", ref x);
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
                if (!SpectatorOrders.Read(unit, out order, out work, out price)) { order = work = ""; price = 0f; }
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

            bool warned = missiles > 0;
            if (warn.gameObject.activeSelf != warned) warn.gameObject.SetActive(warned);
            if (!warned) return;
            Ui.SetText(warnText, SpectatorText.Incoming(missiles, UnitConverter.DistanceReading(nearest), SpectatorText.From(nearestFrom)));
            warnText.color = Ui.HudAlert;
            warnNeon.SetTube(Ui.HudAlert, Ui.HudAlert);
        }

        private static void ReadFlight(bool gone, float condition, bool sample)
        {
            float height = unit.GlobalPosition().y, sound = LevelInfo.GetSpeedOfSound(height);
            Set(speed, unit is GroundVehicle ? UnitConverter.SpeedReadingGround(unit.speed)
                : unit.speed > sound ? $"M {unit.speed / sound:F2}" : UnitConverter.SpeedReading(unit.speed));
            if (sample) Graph(speed, unit.speed);
            if (altitude.Graph.gameObject.activeSelf)
            {
                Set(altitude, UnitConverter.AltitudeReading(dives ? boat.Depth : unit.radarAlt), S.White);
                if (sample) Graph(altitude, height); // over the ground it jumps with every hill
            }
            else if (altitude.Used) ShowCondition(altitude, gone, condition);
            if (!load.Used) return;
            if (dives) { ShowCondition(load, gone, condition); return; }
            if (!load.Graph.gameObject.activeSelf)
            {
                float left = gone ? 0f : Mathf.Max(0f, CommandRow.Ammunition(rows));
                Set(load, $"{Mathf.RoundToInt(left * 100f)}%", left < 0.15f ? S.Red : S.White);
                Bar(load, left, left < 0.15f ? S.Red : S.Gold);
                return;
            }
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
            if (a.countermeasureManager != null && a.countermeasureManager.TryGetFlareEjector(out FlareEjector f))
            {
                int left = 0, full = 0;
                foreach (FlareEjector e in Ejectors(a)) { left += e.GetAmmo(); full += e.GetMaxAmmo(); }
                if (full == 0) { left = f.GetAmmo(); full = f.GetMaxAmmo(); }
                Set(smallB, $"{left}/{full}", left > 0 ? S.White : S.Red);
            }
            else Set(smallB, "None", S.Dim);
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
            Set(wide, target == null ? "None" : $"{target.unitName}, {UnitConverter.DistanceReading(Vector3.Distance(target.transform.position, unit.transform.position))}",
                target != null ? S.White : S.Dim);

            // In an RTS match what it was told to do or build says more than what its pilot is up to.
            bool building = work.Length > 0, ordered = order.Length > 0;
            bool always = unit is Aircraft || unit is Missile || shipAI != null;
            Use(wideB, always || building || ordered, unit is Missile ? "LAUNCHED BY" : building ? "WORKING ON" : ordered ? "ORDER" : "DOING");
            float done = -1f;
            if (unit is Missile m) Set(wideB, m.owner != null ? m.owner.unitName : "Unknown", m.owner != null ? S.White : S.Dim);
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
                float from = Bearing(unit, m.transform.position);
                threats.Add(from);
                string seeker = m.GetSeekerType();
                if (seeker == "ARH" || seeker == "SARH") guides.Add(m.GetEvasionPoint().ToLocalPosition());
                if (way.magnitude >= nearest) continue;
                nearest = way.magnitude;
                nearestFrom = from;
            }
            acesAbout = aces;
        }

        /// <summary>The weapons as the RTS mod lists them, so that each has its FIRE button beside it.</summary>
        private static void ReadCommandWeapons(bool gone)
        {
            int n = 0, i = 0;
            if (!several && !gone)
                foreach (CommandRow r in rows) if (r.Kind == CommandKind.Weapon) n++;
            Ui.SetText(gunNote, n > 0 || several || stores ? "" : open || gone ? "NO WEAPONS" : "WEAPONS NOT KNOWN");
            int shown = CommandLayout.Shown(n, GunRows);
            foreach (CommandRow r in rows)
            {
                if (r.Kind != CommandKind.Weapon || i >= shown) continue;
                Gun(i, r.Label, $"{Mathf.RoundToInt(r.Value)}/{Mathf.RoundToInt(r.Max)}", r.Value > 0f);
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

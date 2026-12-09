using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The NOWT HUD: a layer on NOWT-Core's HUD canvas (1920x1080 reference, as designed) holding the
    /// throttle, weapons, minimap frame and target camera. (The mouse-aim crosshair is NOWT-MouseFlight's.) Shown in the cockpit (first
    /// person) and chase (third person) views of your own aircraft; the target camera only in third
    /// person, since the cockpit's own screen shows it in first person.
    /// </summary>
    internal static class HudRoot
    {
        public static bool Visible { get; private set; }
        public static RectTransform CanvasRect => HudCanvas.Rect;

        private static GameObject root;
        private static ThrottleBar throttle;
        private static WeaponsPanel weapons;
        private static MinimapFrame minimap;
        private static TargetCamPanel targetCam;
        private static FlightDataPanel flightData;
        private static FundsCounter funds;
        private static StatusDisplayMover damage;
        private static KillFeed killFeed;
        private static RangeBar rangeBar;
        private static ActionLog actionLog;
        private static CapacitorCard capacitor;
        private static GearCard gear;
        private static NozzleCard nozzle;
        private static BrakeCard brake;
        private static ObjectiveMarkers objectives;
        private static MissileRadar missileRadar;
        private static MinimapV2 minimapV2;
        private static HeliHud heli;
        private static LaserSight laserSight;
        private static BombSight bombSight;
        private static RectTransform bottomDock, topDock;
        private static float bottomInset, topInset;

        /// <summary>How far the bottom dock (minimap, weapons, ...) is currently raised to clear another mod's HUD.</summary>
        public static float BottomInset => bottomInset;
        private static bool failed;

        /// <summary>Called every frame after the cameras have moved (Runner.LateUpdate).</summary>
        public static void LateUpdate()
        {
            if (failed) return;
            try
            {
                bool show = ShouldShow(out Aircraft ac, out bool firstPerson);
                ActionLog.SyncGameBox(show);
                if (!show)
                {
                    if (Visible) Hide();
                    return;
                }
                if (root == null) Build();
                if (!root.activeSelf) root.SetActive(true);
                Visible = true;

                UpdateDocks();
                heli.Update(ac);    // first: flight data (and NOWT-MouseFlight's crosshair, later) read HeliHud.Active
                laserSight.Update();
                bombSight.Update(ac);
                rangeBar.Update(); // sets the can't-fire cue NOWT-MouseFlight's crosshair shows
                throttle.Update(ac);
                flightData.Update(ac);
                funds.Update();
                weapons.Update(ac);
                capacitor.Update(ac, weapons.TilesRight, weapons.TilesTop);
                gear.Update(ac);
                nozzle.Update(ac);
                brake.Update(ac);
                objectives.Update(ac);
                if (Plugin.Cfg.HudMinimapV2.Value)
                {
                    minimap.SetVisible(false);
                    minimap.Restore();
                    minimapV2.Update(ac);
                }
                else
                {
                    minimapV2.Hide();
                    minimap.SetVisible(true);
                    minimap.Update(ac);
                }
                missileRadar.Update(ac);
                damage.Lift = Feeds.MessagesTop - bottomInset; // the diagram sits above the game message stack while it shows (its slot is in the bottom dock)
                damage.Update(ac);
                killFeed.Update();
                actionLog.Update();
                targetCam.Update(ac, thirdPerson: !firstPerson);
                GameHudHider.Hide();
            }
            catch (System.Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"HUD error, turning the new HUD off for this session: {e}");
                try { Hide(); } catch { /* ignore */ }
            }
        }

        private static void Hide()
        {
            Visible = false;
            if (root != null) root.SetActive(false);
            objectives?.HideAll();
            ObjectiveMarkers.Live.Clear();
            minimap?.Restore();
            minimapV2?.Hide();
            heli?.HideAll();
            laserSight?.Hide();
            bombSight?.Hide();
            damage?.Restore();
            GameHudHider.Restore();
        }

        private static string lastWhy;

        private static bool ShouldShow(out Aircraft ac, out bool firstPerson)
        {
            string why = WhyNot(out ac, out firstPerson);
            if (why != lastWhy)
            {
                lastWhy = why;
                Plugin.Log.LogInfo(why == null ? $"HUD: showing ({(firstPerson ? "cockpit" : "chase")})" : $"HUD: hidden ({why})");
            }
            return why == null;
        }

        private static string WhyNot(out Aircraft ac, out bool firstPerson)
        {
            ac = null;
            firstPerson = false;
            if (!Plugin.Cfg.NewHud.Value) return "turned off in settings";
            if (UiPlusCompat.OwnsHud) return "UI Plus runs the HUD";
            if (!Plugin.AllowedHere()) return "multiplayer";
            if (GroundControlCompat.CommanderActive) return "Ground Control's Commander view";
            if (DynamicMap.mapMaximized) return "big map open";
            if (GameplayUI.GameIsPaused) return "paused";
            var csm = SceneSingleton<CameraStateManager>.i;
            if (csm == null) return "no camera";
            if (!GameManager.GetLocalAircraft(out ac) || ac == null || ac.disabled) return "no aircraft";
            if (csm.followingUnit != ac) return "camera not on your aircraft";
            if (csm.currentState == csm.cockpitState) firstPerson = true;
            else if (csm.currentState != csm.chaseState) return "not in cockpit or chase view";
            return null;
        }

        private static void Build()
        {
            root = HudCanvas.Layer("NOWT.UI", 0).gameObject; // under NOWT-MouseFlight's crosshair layer

            Transform t = root.transform;
            heli = new HeliHud(t); // bottom of the canvas, under the cards
            laserSight = new LaserSight(t);
            bombSight = new BombSight(t);
            throttle = new ThrottleBar(t);
            flightData = new FlightDataPanel(t);
            funds = new FundsCounter(t);
            capacitor = new CapacitorCard(t);
            brake = new BrakeCard(t);
            objectives = new ObjectiveMarkers(t);
            // Panels along the bottom edge live in a dock that rises when another mod draws along the bottom
            // (NO Aces High's health bars), so they never sit under it.
            bottomDock = Dock(t, "BottomDock");
            weapons = new WeaponsPanel(bottomDock);
            gear = new GearCard(bottomDock);
            nozzle = new NozzleCard(bottomDock);
            minimap = new MinimapFrame(bottomDock);
            minimapV2 = new MinimapV2(bottomDock);
            damage = new StatusDisplayMover(bottomDock);
            actionLog = new ActionLog(bottomDock);
            missileRadar = new MissileRadar(t);
            rangeBar = new RangeBar(t);
            killFeed = new KillFeed(t);
            // The target camera hangs from the top centre; its dock drops when another mod draws there
            // (NO Aces High's threat gauge).
            topDock = Dock(t, "TopDock");
            targetCam = new TargetCamPanel(topDock);
            Plugin.Log.LogInfo($"HUD built (font: {(Ui.Font != null ? Ui.Font.name : "none")}).");
        }

        /// <summary>A full-size container whose bottom or top edge moves in to clear another mod's HUD piece.</summary>
        private static RectTransform Dock(Transform parent, string name)
        {
            RectTransform rt = Ui.Fill(Ui.Rect(name, parent));
            return rt;
        }

        /// <summary>Ease the docks to clear what other mods draw along the bottom and top centre this frame.</summary>
        private static void UpdateDocks()
        {
            float canvasH = HudCanvas.Rect != null ? HudCanvas.Rect.rect.height : HudLayoutMath.RefHeight;
            float wantBottom = ForeignHudMath.BottomInset(AcesHighCompat.HealthTop, AcesHighCompat.BottomBand, canvasH);
            float wantTop = ForeignHudMath.TopInset(AcesHighCompat.ThreatBottom, AcesHighCompat.TopBand, canvasH);
            float ease = 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
            bottomInset = Ease(bottomInset, wantBottom, ease);
            topInset = Ease(topInset, wantTop, ease);
            bottomDock.offsetMin = new Vector2(0f, bottomInset);
            topDock.offsetMax = new Vector2(0f, -topInset);
        }

        private static float Ease(float from, float to, float t)
        {
            float v = Mathf.Lerp(from, to, t);
            return Mathf.Abs(v - to) < 0.5f ? to : v;
        }

        /// <summary>World point → position on the HUD canvas. False if behind the camera.</summary>
        public static bool WorldToCanvas(Camera cam, Vector3 world, out Vector2 local) => HudCanvas.WorldToCanvas(cam, world, out local);
    }
}

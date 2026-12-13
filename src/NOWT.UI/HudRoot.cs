using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The NOWT HUD: a layer on NOWT-Core's HUD canvas (1920x1080 reference, as designed) holding the
    /// throttle, weapons, minimap frame, target camera and missile camera. (The mouse-aim crosshair is NOWT-MouseFlight's.) Shown in the cockpit (first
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
        private static MissileCamPanel missileCam;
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

                heli.Update(ac);    // first: flight data (and NOWT-MouseFlight's crosshair, later) read HeliHud.Active
                laserSight.Update();
                bombSight.Update(ac);
                rangeBar.Update(); // sets the can't-fire cue NOWT-MouseFlight's crosshair shows
                throttle.Update(ac);
                flightData.Update(ac);
                funds.Update();
                weapons.Update(ac);
                capacitor.Update(ac, weapons.TilesRight, weapons.TilesTop);
                // Countermeasure row, then the nozzle card, then the gear card, left to right: each moves right
                // only when the one before it has grown into its spot (CNO-EVIL adds chaff and decoy tiles).
                nozzle.Update(ac, weapons.TilesRight);
                gear.Update(ac, Mathf.Max(weapons.TilesRight + NozzleCard.HudGap,
                    nozzle.Right >= 0f ? nozzle.Right + NozzleCard.GapToGear : 0f));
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
                damage.Lift = Feeds.MessagesTop; // the diagram sits above the game message stack while it shows
                damage.Update(ac);
                killFeed.Update();
                actionLog.Update();
                targetCam.Update(ac, thirdPerson: !firstPerson);
                missileCam.Update(ac);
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
            missileCam?.Hide(); // stops its camera
            targetCam?.Hide();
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
            if (ModCompat.UiPlus.OwnsHud) return "UI Plus runs the HUD";
            if (!Plugin.AllowedHere()) return "multiplayer";
            if (ModCompat.GroundControl.CommanderActive) return "Ground Control's Commander view";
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
            weapons = new WeaponsPanel(t);
            capacitor = new CapacitorCard(t);
            gear = new GearCard(t);
            nozzle = new NozzleCard(t);
            brake = new BrakeCard(t);
            objectives = new ObjectiveMarkers(t);
            minimap = new MinimapFrame(t);
            minimapV2 = new MinimapV2(t);
            missileRadar = new MissileRadar(t);
            damage = new StatusDisplayMover(t);
            rangeBar = new RangeBar(t);
            killFeed = new KillFeed(t);
            actionLog = new ActionLog(t);
            targetCam = new TargetCamPanel(t);
            missileCam = new MissileCamPanel(t); // left of the target camera
            Plugin.Log.LogInfo($"HUD built (font: {(Ui.Font != null ? Ui.Font.name : "none")}).");
        }

        /// <summary>World point → position on the HUD canvas. False if behind the camera.</summary>
        public static bool WorldToCanvas(Camera cam, Vector3 world, out Vector2 local) => HudCanvas.WorldToCanvas(cam, world, out local);
    }
}

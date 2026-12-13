using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The NOWT HUD: a layer on NOWT-Core's HUD canvas (1920x1080 reference, as designed) holding the
    /// flight data, weapons, minimap frame, target camera and missile camera. (The mouse-aim crosshair is NOWT-MouseFlight's.) Shown in the cockpit (first
    /// person) and chase (third person) views of your own aircraft; the target camera only in third
    /// person, since the cockpit's own screen shows it in first person.
    /// </summary>
    internal static class HudRoot
    {
        public static bool Visible { get; private set; }
        public static RectTransform CanvasRect => HudCanvas.Rect;

        /// <summary>Where the weapons panel draws this frame (canvas local space); zero size when hidden.</summary>
        internal static Rect WeaponsArea { get; private set; }

        private static GameObject root;
        private static WeaponsPanel weapons;
        private static MinimapFrame minimap;
        private static TargetCamPanel targetCam;
        private static MissileCamPanel missileCam;
        private static FlightDataPanel flightData;
        private static CentreTapes tapes;
        private static FundsCounter funds;
        private static StatusDisplayMover damage;
        private static KillFeed killFeed;
        private static RangeBar rangeBar;
        private static ActionLog actionLog;
        private static GearCard gear;
        private static NozzleCard nozzle;
        private static BrakeCard brake;
        private static ObjectiveMarkers objectives;
        private static MissileRadar missileRadar;
        private static MissileAlert missileAlert;
        private static AcesHud aces;
        private static MinimapV2 minimapV2;
        private static HeliHud heli;
        private static LaserSight laserSight;
        private static BombSight bombSight;
        private static RectTransform bottomDock, topDock;
        // Groups of panels that can be handed to UI Plus one by one (HudShare); a group may span both docks.
        private static Group gFlight, gWeapons, gMap, gTargetCam, gMissileCam, gFeeds, gRadar, gObjectives, gDamage;
        private static float bottomInset, topInset;

        /// <summary>How far the bottom dock (minimap, weapons, ...) is currently raised to clear another mod's HUD.</summary>
        public static float BottomInset => bottomInset;

        /// <summary>True while the flight data shows as centre tapes (the top-left is then free for radio subtitles).</summary>
        public static bool CentreLayout { get; private set; }
        private static bool failed;
        private static float nextShadows;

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
                // Open HUD: every label gets a soft shadow so it reads over bright cloud (new rows on the next pass).
                if (Time.unscaledTime >= nextShadows) { nextShadows = Time.unscaledTime + 1f; Ui.ShadowAll(root.transform); }
                var c = Plugin.Cfg;
                bool sharing = HudShare.Sharing;
                bool flight = gFlight.Show(HudShare.Runs(c.KeepFlightData));
                if (flight) heli.Update(ac); // first: flight data (and NOWT-MouseFlight's crosshair, later) read HeliHud.Active
                else heli.HideAll();
                bool weaponsShown = gWeapons.Show(HudShare.Runs(c.KeepWeapons));
                if (weaponsShown)
                {
                    laserSight.Update();
                    bombSight.Update(ac);
                    rangeBar.Update(); // sets the can't-fire cue NOWT-MouseFlight's crosshair shows
                    weapons.Update(ac); // before the cards below, which line up with its systems card
                    WeaponsArea = weapons.Content(CanvasRect);
                }
                else { laserSight.Hide(); bombSight.Hide(); WeaponsArea = default; }
                CentreLayout = flight && c.FlightDataLayout.Value == FlightLayout.CentreTapes && !HeliHud.Active;
                flightData.SetVisible(flight && !CentreLayout);
                if (CentreLayout) tapes.Update(ac);
                else tapes.Hide();
                if (flight)
                {
                    if (!CentreLayout) flightData.Update(ac);
                    // Systems row (docs/hud-layout.md, zone BL Systems): the weapons panel's systems card, then the
                    // nozzle, gear and brake panels, left to right, each one gap after the last one showing. With the
                    // weapons panel handed to UI Plus its bounds are stale, so the row starts on the margin corner.
                    float x = weaponsShown ? weapons.SystemsRight + BottomLeftLayout.GroupGap : BottomLeftLayout.Margin;
                    float bottom = weaponsShown ? weapons.SystemsBottom : BottomLeftLayout.Margin;
                    nozzle.Update(ac, x, bottom);
                    if (nozzle.Right >= 0f) x = nozzle.Right + BottomLeftLayout.GroupGap;
                    gear.Update(ac, x, bottom);
                    if (gear.Right >= 0f) x = gear.Right + BottomLeftLayout.GroupGap;
                    brake.Update(ac, x, bottom);
                }
                if (gObjectives.Show(HudShare.Runs(c.KeepObjectives))) objectives.Update(ac);
                else { objectives.HideAll(); ObjectiveMarkers.Live.Clear(); }
                if (!gMap.Show(HudShare.Runs(c.KeepMinimap)))
                {
                    minimap.Restore();
                    minimapV2.Hide();
                }
                else if (c.HudMinimapV2.Value)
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
                if (gRadar.Show(HudShare.Runs(c.KeepMissileRadar)))
                {
                    missileRadar.Update(ac);
                    missileAlert.Update(ac);
                }
                if (gDamage.Show(!sharing)) // UI Plus places the game's damage diagram itself
                {
                    damage.Lift = Feeds.MessagesTop - bottomInset; // the diagram sits above the game message stack while it shows (its slot is in the bottom dock)
                    damage.Update(ac);
                }
                else damage.Restore();
                if (gFeeds.Show(HudShare.Runs(c.KeepFeeds)))
                {
                    funds.Update();
                    killFeed.Update();
                    actionLog.Update();
                }
                aces.Update(); // NO Aces High's gauge and health bars, restyled
                if (gTargetCam.Show(HudShare.Runs(c.KeepTargetCam))) targetCam.Update(ac, thirdPerson: !firstPerson);
                else targetCam.Hide(); // stops its HD camera
                if (gMissileCam.Show(HudShare.Runs(c.KeepMissileCam))) missileCam.Update(ac);
                else missileCam.Hide(); // stops its camera
                // Camera pair (docs/hud-layout.md, zone TC Cameras): side by side when both are open, else centred.
                missileCam.SetCentreX(CameraPair.CentreX(left: true, otherShowing: targetCam.Showing));
                targetCam.SetCentreX(CameraPair.CentreX(left: false, otherShowing: missileCam.Showing));
                if (sharing) GameHudHider.Restore(); // UI Plus styles the game's HUD
                else GameHudHider.Hide();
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
            CentreLayout = false;
            if (root != null) root.SetActive(false);
            objectives?.HideAll();
            ObjectiveMarkers.Live.Clear();
            minimap?.Restore();
            minimapV2?.Hide();
            heli?.HideAll();
            laserSight?.Hide();
            bombSight?.Hide();
            damage?.Restore();
            missileCam?.Hide();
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
            if (!HudShare.AnyHud) return "UI Plus runs the HUD";
            if (!Plugin.AllowedHere()) return "multiplayer";
            if (GroundControlCompat.CommanderActive) return "Ground Control's Commander view";
            if (AcesHighCompat.IntroCinematic) return "NO Aces High intro";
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
            gFlight = new Group(); gWeapons = new Group(); gMap = new Group(); gTargetCam = new Group(); gMissileCam = new Group();
            gFeeds = new Group(); gRadar = new Group(); gObjectives = new Group(); gDamage = new Group();
            heli = new HeliHud(gFlight.In(t)); // bottom of the canvas, under the cards
            laserSight = new LaserSight(gWeapons.In(t));
            bombSight = new BombSight(gWeapons.In(t));
            flightData = new FlightDataPanel(gFlight.In(t));
            funds = new FundsCounter(gFeeds.In(t));
            objectives = new ObjectiveMarkers(gObjectives.In(t));
            // Panels along the bottom edge live in a dock that rises when another mod draws along the bottom
            // (NO Aces High's health bars), so they never sit under it.
            bottomDock = Dock(t, "BottomDock");
            weapons = new WeaponsPanel(gWeapons.In(bottomDock));
            gear = new GearCard(gFlight.In(bottomDock));
            nozzle = new NozzleCard(gFlight.In(bottomDock));
            brake = new BrakeCard(gFlight.In(bottomDock));
            minimap = new MinimapFrame(gMap.In(bottomDock));
            minimapV2 = new MinimapV2(gMap.In(bottomDock));
            damage = new StatusDisplayMover(gDamage.In(bottomDock));
            actionLog = new ActionLog(gFeeds.In(bottomDock));
            var threats = new MissileThreats(); // shared by the radar and the warning
            missileRadar = new MissileRadar(gRadar.In(t), threats);
            missileAlert = new MissileAlert(gRadar.In(t), threats);
            aces = new AcesHud(t);
            rangeBar = new RangeBar(gWeapons.In(t));
            killFeed = new KillFeed(gFeeds.In(t));
            // The target camera hangs from the top centre; its dock drops when another mod draws there
            // (NO Aces High's threat gauge).
            topDock = Dock(t, "TopDock");
            targetCam = new TargetCamPanel(gTargetCam.In(topDock));
            tapes = new CentreTapes(gFlight.In(t), gFlight.In(topDock));
            missileCam = new MissileCamPanel(gMissileCam.In(topDock)); // left of the target camera
            Plugin.Log.LogInfo($"HUD built (font: {(Ui.Font != null ? Ui.Font.name : "none")}).");
        }

        /// <summary>
        /// Panels that are shown or handed to UI Plus together. Each parent (the canvas or a dock) gets its own
        /// full-size holder for the group, made on first use, so the panels keep their place and draw order.
        /// </summary>
        private sealed class Group
        {
            private readonly System.Collections.Generic.List<RectTransform> holders = new System.Collections.Generic.List<RectTransform>();
            private bool shown = true;

            /// <summary>A holder for this group under parent (a new one, so build order stays draw order).</summary>
            public Transform In(Transform parent)
            {
                RectTransform h = Ui.Fill(Ui.Rect("Group", parent));
                holders.Add(h);
                return h;
            }

            /// <summary>Shows or hides every holder of the group; returns show.</summary>
            public bool Show(bool show)
            {
                if (show == shown) return show;
                shown = show;
                foreach (RectTransform h in holders) if (h != null) h.gameObject.SetActive(show);
                return show;
            }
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
            // Each bottom piece passes the band check on its own, so one out of band can't cancel another's clearance.
            float wantBottom = Mathf.Max(
                ForeignHudMath.BottomInset(AcesHighCompat.HealthTop, AcesHighCompat.BottomBand, canvasH),
                ForeignHudMath.BottomInset(AcesHighCompat.ThreatTop, AcesHighCompat.BottomBand, canvasH));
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

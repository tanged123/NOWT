using BepInEx.Configuration;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>NOWT-UI settings (BepInEx/config/nowt.ui.cfg).</summary>
    internal class Settings
    {
        public ConfigEntry<bool> NewHud, HudFunds, HudMarkerSync, HudMissileRadar, HudMissileAlert, HudRestyleAces, HudCnoTsd, HudMinimapV2, SpawnScreen, HangarScreen, ShowObjectiveMarkers;
        public ConfigEntry<bool> HudTargetCam, HudMoveMinimap, HudHideGameWeapons, HudHideGameFlight, HudHideBackdrops, HudMoveDamage, HudDamageAlwaysOn,
            HudHideGameThreats, HudHideGameCursors, HudKillFeed, HideJoinMessages, HudRangeBar, HudKillLog, HudActionLog, HudGameMessages, HudComms, HudHeli, HudLaserSight, HudBombSight,
            HudMissileCam, MissileCamFollowNew, TargetCamHidesOwnAircraft;
        public ConfigEntry<float> MissileRadarRange, MinimapZoom, MissileCamFov, MissileCamRange;
        public ConfigEntry<int> MissileCamResolution, CameraPanelFps;
        public ConfigEntry<MissileCamView> MissileCamView;
        public ConfigEntry<FundsDisplay> FundsInFlight;
        public ConfigEntry<FlightLayout> FlightDataLayout;
        public ConfigEntry<KeyCode> MinimapZoomKey, ObjectiveMarkersKey, HudDumpKey, MissileCamKey;
        public ConfigEntry<bool> MainMenuWorld, ControlsScreen;
        public ConfigEntry<bool> KeepSpawnScreen, KeepHangarScreen, KeepFlightData, KeepWeapons, KeepMinimap, KeepTargetCam, KeepMissileCam, KeepFeeds, KeepMissileRadar, KeepObjectives;

        public Settings(ConfigFile cfg)
        {
            const string m = "2. Main Menu";
            MainMenuWorld = cfg.Bind(m, "3D World Background", true,
                "Experimental. The main menu runs a mission in the background (offline, nobody flies) and shows the menu over it, the camera circling a carrier. Off: the game's own main menu.");
            ControlsScreen = cfg.Bind(m, "Controls Screen", true,
                "Style C Settings screen in place of the game's settings menu (main menu and pause menu): every tab, plus Key Bindings. It sets the game's own options and key bindings and NOWT's. Off: the game's settings menu.");

            const string u = "4. With UI Plus";
            const string un = " Only with UI Plus installed and 'Share HUD With UI Plus' on (nowt.core.cfg).";
            KeepSpawnScreen = cfg.Bind(u, "Keep Spawn Screen", true, "Keep NOWT's spawn screen (airbase list) instead of the game's/UI Plus's." + un);
            KeepHangarScreen = cfg.Bind(u, "Keep Hangar Screen", true, "Keep NOWT's hangar / loadout screen." + un);
            KeepFlightData = cfg.Bind(u, "Keep Flight Data", false, "Keep NOWT's flight panel and the gear, nozzle and brake panels." + un);
            KeepWeapons = cfg.Bind(u, "Keep Weapons Panel", false, "Keep NOWT's weapons card and systems card (countermeasures, capacitor), missile range bar and laser / bomb sights." + un);
            KeepMinimap = cfg.Bind(u, "Keep Minimap", false, "Keep NOWT's minimap (bottom right)." + un);
            KeepTargetCam = cfg.Bind(u, "Keep Target Camera", false, "Keep NOWT's target camera panel (top centre)." + un);
            KeepMissileCam = cfg.Bind(u, "Keep Missile Camera", false, "Keep NOWT's missile camera panel (top centre, left of the target camera)." + un);
            KeepFeeds = cfg.Bind(u, "Keep Kill Feed And Messages", false, "Keep NOWT's kill feed, action log, funds counter and message stack." + un);
            KeepMissileRadar = cfg.Bind(u, "Keep Missile Radar", false, "Keep NOWT's missile radar (top right)." + un);
            KeepObjectives = cfg.Bind(u, "Keep Objective Markers", false, "Keep NOWT's in-world objective markers." + un);

            const string h = "1. HUD";
            ShowObjectiveMarkers = cfg.Bind(h, "Show Objective Markers", true,
                "In-world objective, waypoint and airbase/taxi markers. The toggle key flips this in game; the minimap keeps showing objectives either way.");
            ObjectiveMarkersKey = cfg.Bind(h, "Objective Markers Key", KeyCode.H, "Turns the in-world objective markers on and off. None = no key.");
            HudMinimapV2 = cfg.Bind(h, "New Minimap", true,
                "Style C minimap drawn by the mod: heading-up, map picture darkened, HUD-coloured icons (blue friendly, orange enemy; chevron aircraft, square ground, triangle radar/SAM), airbases, objectives, lock brackets, camera wedge. Off: the game's minimap moved into a frame.");
            MinimapZoom = cfg.Bind(h, "Minimap Zoom", 4f, "Width of the new minimap in km (2, 4, 8 or 16). The zoom key cycles it.");
            HudDumpKey = cfg.Bind(h, "HUD Debug Dump Key", KeyCode.F9, "Writes a HUD debug dump to the log. None = no key.");
            MinimapZoomKey = cfg.Bind(h, "Minimap Zoom Key", KeyCode.N, "Cycles the new minimap's zoom 2 / 4 / 8 / 16 km. None = no key.");
            SpawnScreen = cfg.Bind(h, "Spawn Screen", true,
                "On the spawn map (big map, no aircraft): a Style C list of your side's airbases on the left (click one to slide the map to it and select it if it has a free hangar) and the mod's kill feed in place of the game's.");
            HangarScreen = cfg.Bind(h, "Hangar Screen", true,
                "Style C aircraft selection / loadout screen (hangar). Replaces the game's panels; every button still uses the game's own buy, sell, requisition, loadout and fly logic.");
            HudMissileRadar = cfg.Bind(h, "Missile Radar", true,
                "Small top-down radar beside the minimap, always on with the HUD: incoming missiles (direction, distance, seeker type, time to impact) and radar pings (strobes on the rim toward each radar sweeping you).");
            HudMissileAlert = cfg.Bind(h, "Missile Warning", true,
                "Small card just above the crosshair for the missile that will reach you first: its seeker type (IR, SARH, ARH ...) and name, distance, time to impact, clock position (\"8 O'CLOCK LOW\") and how many more are coming, with a small chevron by the crosshair pointing at it. The seeker chip turns orange and blinks under 5 s to impact or once a radar missile's own seeker locks.");
            HudRestyleAces = cfg.Bind(h, "Restyle NO Aces High", true,
                "With NO Aces High: draw its threat gauge and squadron health bars as NOWT cards, at the spots set in its own layout. Off: they keep NO Aces High's look.");
            HudCnoTsd = cfg.Bind(h, "CNO-EVIL TSD", true,
                "With CNO-EVIL on and its cockpit screens set to PortalMFD: its tactical display (TSD) shows in the missile radar's place, with its own tracks and threat data. It follows the range of a cockpit screen showing the TSD.");
            MissileRadarRange = cfg.Bind(h, "Missile Radar Range", 6f,
                new ConfigDescription("Missile radar scale in km (outer ring). Missiles further out sit on the rim.", new AcceptableValueRange<float>(2f, 30f)));
            HudMarkerSync = cfg.Bind(h, "Fix Marker Wobble", true,
                "Place the game's HUD elements that sit on world points (unit markers, hit markers, gun lead / CCIP / seeker, velocity vector, objective and airbase markers, runway outline, RWR icons) after the camera moves each frame. The game places them before, so they trail the camera by a frame and wobble when you swing the view fast.");
            NewHud = cfg.Bind(h, "New HUD", true,
                "New HUD in chase and cockpit views: flight data with throttle, weapons and countermeasures, minimap frame, target camera (chase only).");
            HudFunds = cfg.Bind(h, "Show Funds", true,
                "Show your money in flight (how: Funds In Flight).");
            FlightDataLayout = cfg.Bind(h, "Flight Data Layout", FlightLayout.CentreTapes,
                "CentreTapes: speed and altitude in open boxes beside the crosshair with scrolling tapes, fuel and throttle bars and a heading tape; radio subtitles take the top-left. " +
                "Corners: speed, altitude, Mach, G, AoA, fuel and throttle in one block at the top-left; radio subtitles at the bottom centre. Helicopters always use Corners (the heli HUD has its own altimeter).");
            FundsInFlight = cfg.Bind(h, "Funds In Flight", FundsDisplay.Receipt,
                "Receipt: the balance stays hidden while you fly; when money changes (rearm, repair ...) the status message shows the cost with your new balance for a few seconds. " +
                "Counter: the whole amount always shows at the top of the screen, and changes count into it.");
            HudTargetCam = cfg.Bind(h, "Target Camera Panel", true,
                "Top-right panel showing the game's target camera picture of your locked target (chase view only; the cockpit already shows it).");
            HudMissileCam = cfg.Bind(h, "Missile Camera Panel", true,
                "Live picture from your missile in flight, top centre left of the target camera (chase and cockpit views): " +
                "brackets on its target, range, time to impact and speed. Opens on launch; holds a moment on the hit, then shows your next missile or closes.");
            MissileCamKey = cfg.Bind(h, "Missile Camera Key", KeyCode.Period,
                "Shows your next missile in flight on the missile camera panel; after the last one it closes the panel. None = no key.");
            MissileCamFollowNew = cfg.Bind(h, "Missile Camera Follows New Launches", true,
                "Open the missile camera on each missile you launch. Off: it opens only with the missile camera key.");
            MissileCamView = cfg.Bind(h, "Missile Camera View", NOWT.UI.MissileCamView.Seeker,
                "Seeker: looks out of the missile's nose. Chase: behind and above the missile.");
            MissileCamFov = cfg.Bind(h, "Missile Camera Field Of View", 40f,
                new ConfigDescription("Field of view of the missile camera in degrees (smaller = more zoom).", new AcceptableValueRange<float>(15f, 90f)));
            MissileCamResolution = cfg.Bind(h, "Missile Camera Resolution", 360,
                new ConfigDescription("Height in pixels of the missile camera picture. Lower costs less.", new AcceptableValueRange<int>(180, 720)));
            MissileCamRange = cfg.Bind(h, "Missile Camera Draw Distance", 20000f,
                new ConfigDescription("How far the missile camera draws, in metres. Lower costs less.", new AcceptableValueRange<float>(2000f, 80000f)));
            CameraPanelFps = cfg.Bind(h, "Camera Panel Frame Rate", 30,
                new ConfigDescription("Most pictures a second the missile camera renders (the picture holds in between). Lower costs less.", new AcceptableValueRange<int>(10, 60)));
            TargetCamHidesOwnAircraft = cfg.Bind(h, "Target Camera Hides Your Aircraft", true,
                "Leave your own aircraft out of the target camera's picture (the HUD panel and the cockpit screen), so your wings or fuselage can't block the view of the target and turn it dark grey.");
            HudMoveMinimap = cfg.Bind(h, "Move Minimap Into Frame", true, "Move and resize the game's minimap to fill the new bottom-right frame.");
            HudHideGameWeapons = cfg.Bind(h, "Hide Game Weapon Readout", true,
                "Hide the game's own weapon and countermeasure readouts while the new HUD shows them.");
            HudHideBackdrops = cfg.Bind(h, "Hide Corner Backdrops", true,
                "Hide the dark translucent panel backgrounds the game draws in the top-right and bottom-left corners.");
            HudHideGameCursors = cfg.Bind(h, "Hide Game Cursors", true,
                "Hide the game's centre reticle (target designator), velocity vector and waterline; NOWT-MouseFlight's crosshair replaces them. Gun/missile aiming symbols stay.");
            HudKillFeed = cfg.Bind(h, "Hit And Kill Notifications", true,
                "Show hits, critical hits, kills and cash rewards under the crosshair (replaces the game's kill text).");
            HudActionLog = cfg.Bind(h, "Status Messages", true,
                "Move the game's top-centre status messages (Stability Assist, cleared to taxi, rearmed, failures ...) to style C cards at the bottom centre.");
            HudGameMessages = cfg.Bind(h, "Game Messages", true,
                "Move the game's top-left message box (airbase captures, nuclear launch warnings, donations, mission messages) to style C cards stacked above the minimap. Chat stays in the game's box.");
            HudComms = cfg.Bind(h, "Radio Subtitles", true,
                "Show NO Aces High's radio chatter (AWACS and the aces) as subtitles at the bottom centre, instead of in the game's top-left message box where it ran into the flight data.");
            HudKillLog = cfg.Bind(h, "Kill Feed", true,
                "Replace the game's top-left kill feed with the style C one below-right of the crosshair (still uses the game's kill feed filter settings).");
            HudRangeBar = cfg.Bind(h, "Missile Range Bar", true,
                "Replace the game's green missile range ladder and its big X with the style C range bar next to the crosshair, and show an orange X on the crosshair while the missile can't be fired.");
            HudHeli = cfg.Bind(h, "Heli HUD", true,
                "In a helicopter: a W at the nose that rolls with the heli (level bars either side), a square gun sight where the gun points (replaces the game's turret crosshairs; planes with a turret weapon get this sight too), and an altimeter with climb rate left of the crosshair. Flight data shows speed, AoA and fuel only.");
            HudLaserSight = cfg.Bind(h, "Laser Guided Sight", true,
                "Laser-guided missiles (AGR ...): replace the game's big launch ring, range ring, centre cross and the big X it shows while you can't fire with a square of corner brackets over the launch arc; it turns amber when you can fire. The game's hint and MAX range text stay.");
            HudBombSight = cfg.Bind(h, "Bomb Sight", true,
                "Bombs: replace the game's round impact pipper with a flat white ring and cross lying on the ground where the bomb will hit (seen in perspective, tilted to the slope), time of fall beside it. The locked release indicator (line and closing brackets) stays as it is, only white.");
            HideJoinMessages = cfg.Bind(h, "Hide Join Messages", true,
                "Don't show \"<player> joined the game\", \"joined <faction>\" and \"Disconnected\" messages top-left. Other game messages still show.");
            HudMoveDamage = cfg.Bind(h, "Move Damage Diagram", true, "Move the game's aircraft damage diagram to sit above the minimap.");
            HudHideGameThreats = cfg.Bind(h, "Hide Game Missile Warnings", true,
                "Hide the game's incoming-missile text list (\"Missile [IR] 3.8km\") while the new HUD and its missile radar or missile warning show. The missile tracks on the big map stay.");
            HudDamageAlwaysOn = cfg.Bind(h, "Damage Diagram Always Visible", true,
                "Keep the game's aircraft damage diagram on screen while the new HUD shows. The game fades it out about 10 s after the last hit.");
            HudHideGameFlight = cfg.Bind(h, "Hide Game Flight HUD", true,
                "Hide the game's centre flight readouts (speed, altitude, AoA, Mach, G, fuel/throttle arcs, heading tape, pitch ladder); the new HUD shows them in its top-left flight panel. Warnings, target markers and cockpit screens stay.");
        }
    }

    /// <summary>Where the flight data sits (docs/hud-layout.md).</summary>
    internal enum FlightLayout
    {
        /// <summary>One block at the top-left.</summary>
        Corners,
        /// <summary>Open boxes and tapes beside the crosshair, heading tape under the cameras.</summary>
        CentreTapes,
    }

    /// <summary>How the funds show while you fly.</summary>
    internal enum FundsDisplay
    {
        /// <summary>Hidden; a money change shows its cost and the new balance in the status message.</summary>
        Receipt,
        /// <summary>Always on screen, counting to each new total.</summary>
        Counter,
    }
}

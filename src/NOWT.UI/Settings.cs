using BepInEx.Configuration;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>NOWT-UI settings (BepInEx/config/nowt.ui.cfg).</summary>
    internal class Settings
    {
        public ConfigEntry<bool> NewHud, HudFunds, HudMarkerSync, HudMissileRadar, HudRestyleAces, HudRestyleOverwatch, RadioSpeakPrompts, RadioSaysCallsign, HudCnoTsd, HudHideKaceyRwr, HudMinimapV2, MinimapMissiles, SpawnScreen, HangarScreen, ShowObjectiveMarkers, RestyleObjectiveMarkers;
        public ConfigEntry<bool> HudMoveMinimap, HudHideGameWeapons, HudHideGameFlight, HudHideBackdrops, HudMoveDamage, HudDamageAlwaysOn,
            HudHideGameThreats, HudHideGameCursors, HudKillFeed, HideJoinMessages, HudRangeBar, HudKillLog, HudKillLogSides, HudSpectator, HudActionLog, HudGameMessages, HudHeli, HudLaserSight, HudBombSight, HudRestyleGunSight, HudGunPip, HudNotchCue, HudNextTarget, HudMissileArcs, HudCountermeasureAdvice, HudImpactCam, HudKillCam, HudStutterLog;
        public ConfigEntry<float> MissileRadarRange, MinimapZoom, ImpactCamLead, RadioChatterVolume, RadioVolume;
        public ConfigEntry<RadioCallLevel> RadioCalls;
        public ConfigEntry<int> ImpactCamPanels;
        public ConfigEntry<JamFlicker> JammingMarkerFlicker;
        public ConfigEntry<bool> ImpactCamUnguided;
        public ConfigEntry<KeyCode> MinimapZoomKey, HideHudKey, ObjectiveMarkersKey, HudDumpKey, SpectateNextKey, SpectatePreviousKey;
        public ConfigEntry<string> AircraftGroups, AircraftFamilies;
        public ConfigEntry<bool> MainMenuWorld, MenuBattle, ControlsScreen;

        /// <summary>
        /// The two spectator keys were first called "Spectate Next / Previous Key", on the arrow keys, which are
        /// Overwatch's radio keys. The new names give everyone the new defaults; a key picked by hand moves along.
        /// </summary>
        public void CarrySpectatorKeys(ConfigUpdater before)
        {
            Carry(SpectateNextKey, "Spectate Next Key", KeyCode.RightArrow);
            Carry(SpectatePreviousKey, "Spectate Previous Key", KeyCode.LeftArrow);

            void Carry(ConfigEntry<KeyCode> entry, string oldName, KeyCode oldDefault)
            {
                string section = entry.Definition.Section, picked = before.OldValue(section, oldName);
                if (picked == null || before.OldValue(section, entry.Definition.Key) != null) return; // never had it, or already moved
                if (System.Enum.TryParse(picked, out KeyCode k) && k != oldDefault) entry.Value = k;
            }
        }

        public Settings(ConfigFile cfg)
        {
            const string m = "2. Main Menu";
            MainMenuWorld = cfg.Bind(m, "3D World Background", true,
                "Experimental. The main menu runs a mission in the background (offline, nobody flies) and shows the menu over it: a sea battle with the installed ships and fighters, a new one each time. Off: the game's own main menu.");
            MenuBattle = cfg.Bind(m, "Staged Sea Battle", true,
                "The background is a sea battle with your installed ships and jets taking off from a carrier. Off: one of the game's own missions, the camera circling its carrier.");
            ControlsScreen = cfg.Bind(m, "Controls Screen", true,
                "Style C Settings screen in place of the game's settings menu (main menu and pause menu): every tab, plus Key Bindings. It sets the game's own options and key bindings and NOWT's. Off: the game's settings menu.");

            const string h = "1. HUD";
            ShowObjectiveMarkers = cfg.Bind(h, "Show Objective Markers", true,
                "In-world objective, waypoint and airbase/taxi markers. The toggle key flips this in game; the minimap keeps showing objectives either way.");
            // Off by default: the game's own markers (a small circle and "Capture airbase 19km"), as in vanilla.
            RestyleObjectiveMarkers = cfg.Bind(h, "Restyle Objective Markers", false,
                "On: draw objective, waypoint and airbase/taxi markers in the HUD's style (a diamond with \"Capture Airbase\" over the distance). Off: the game's own markers, as in vanilla.");
            ObjectiveMarkersKey = cfg.Bind(h, "Objective Markers Key", KeyCode.H, "Turns the in-world objective markers on and off. None = no key.");
            HideHudKey = cfg.Bind(h, "Hide HUD Key", KeyCode.I,
                "Hides everything drawn over the view while you fly (NOWT's HUD, the game's and other mods'); the same key brings it back. " +
                "It comes back by itself in your next aircraft or mission, and shows while a menu, the big map or the chat is open. None = no key.");
            HudMinimapV2 = cfg.Bind(h, "New Minimap", true,
                "Style C minimap drawn by the mod: heading-up, map picture darkened, HUD-coloured icons (blue friendly, orange enemy; chevron aircraft, square ground, triangle radar/SAM), airbases, objectives, lock brackets, camera wedge. Off: the game's minimap moved into a frame.");
            MinimapMissiles = cfg.Bind(h, "Minimap Missile Tracks", false,
                "New minimap: incoming missiles the game has warned you about, each as a dart pointing the way it flies with a line to you and its seeker and seconds to impact " +
                "(\"ARH 7\"). Missiles beyond the map's range ride its rim. A missile guiding on you by itself (active radar seeker up, semi-active being painted) or under 5 s " +
                "to impact gets a solid line and an inverse tag. Off by default: the missile radar (top right) already lists incoming missiles.");
            MinimapZoom = cfg.Bind(h, "Minimap Zoom", 4f, "Width of the new minimap in km (2, 4, 8 or 16). The zoom key cycles it.");
            HudDumpKey = cfg.Bind(h, "HUD Debug Dump Key", KeyCode.F9, "Writes a HUD debug dump to the log. None = no key.");
            MinimapZoomKey = cfg.Bind(h, "Minimap Zoom Key", KeyCode.Alpha5, "Cycles the new minimap's zoom 2 / 4 / 8 / 16 km. None = no key.");
            SpawnScreen = cfg.Bind(h, "Spawn Screen", true,
                "On the spawn map (big map, no aircraft): a Style C list of your side's airbases on the left (click one to slide the map to it and select it if it has a free hangar) and the mod's kill feed in place of the game's.");
            HangarScreen = cfg.Bind(h, "Hangar Screen", true,
                "Style C aircraft selection / loadout screen (hangar). Replaces the game's panels; every button still uses the game's own buy, sell, requisition, loadout and fly logic.");
            AircraftGroups = cfg.Bind(h, "Aircraft Groups", "",
                "Moves aircraft to another role, for the hangar's filters and the encyclopedia's groups, by designation, e.g. \"KR-44 = Attack, F-16M = Fighters\". " +
                "Groups: Fighters, Attack, Bombers, Drones, Superheavies, Helicopters, Support, Subs, Superplanes. Empty: NOWT sorts them, modded ones too.");
            AircraftFamilies = cfg.Bind(h, "Aircraft Families", "",
                "Hangar screen: variants of one aircraft share a tile. Those with the same letters and number (F-16M, F-16XL) do so by themselves. Add relatives with another " +
                "designation, or give one a tile of its own, e.g. \"Su-35 = Su-33, F-16XL = none\".");
            HudMissileRadar = cfg.Bind(h, "Missile Radar", true,
                "Small top-down radar warning scope at the top right, always on with the HUD: incoming missiles (direction, distance, seeker type, time to impact) and each radar sweeping you " +
                "(a strobe on the rim toward it and its label, AIR type code / SAM / RDR / EW / SHP, on a ring by threat: outer = sweeping you, middle = has you targeted or locked, inner = guiding a missile at you). " +
                "Beam lines through you for the radar guiding a missile, and SEEN / TGT / MSL / HI-LO lights under the scope. A missile is green while far, yellow closing and red about to hit; its letters say what it is (IR = heat seeker).");
            HudRestyleAces = cfg.Bind(h, "Restyle NO Aces High", true,
                "With NO Aces High: its threat gauge and squadron health bars become one line of NOWT's HUD, under the countermeasures at the bottom right (under the map while the big map is open), which shows the aces of both sides while any are up, also while you watch other units; its squadron destroyed card follows the HUD's style, and its radio lines show in the top left corner (with \"Game Messages\" on). Off: they keep NO Aces High's look and the spots set in its config.");
            HudRestyleOverwatch = cfg.Bind(h, "Restyle Overwatch", true,
                "With Overwatch (the radio mod): its captions show under it (with \"Game Messages\" on), and its radio panel becomes a block of NOWT's HUD in the top left corner, in chase view and beside the big map too. Its \"Radio services\" box stays hidden: a real problem (no voice recordings, or no microphone once you use push-to-talk) shows in that block instead. Friendly callsigns join the game's own aircraft label, and its task and assist points use the game's marker style. Off: they keep Overwatch's look and the spots set in its config.");
            RadioCalls = cfg.Bind(h, "Radio Calls", RadioCallLevel.Low,
                "With Overwatch: how much it says without being asked. Low: at least a minute of quiet between routine calls, each hostile reported once, picture calls only for new hostile aircraft within 40 km, and less chatter and fewer calls for help. Normal: as Overwatch has it. Off: no routine calls. Missile warnings, attacks on bases, pilots hit, low fuel, the tower and answers to what you ask always play.");
            RadioVolume = cfg.Bind(h, "Radio Volume", 0.7f, new ConfigDescription(
                "How loud all voices on the radio are together: Overwatch, NO Aces High's aces, Radio Director and the WSO. NOWT makes them equally loud; each mod's own volume still counts on top. Also under Settings, Audio, as \"Radio chatter\".",
                new AcceptableValueRange<float>(0f, 1f)));
            RadioChatterVolume = cfg.Bind(h, "Radio Background Volume", 0.8f, new ConfigDescription(
                "With Overwatch: how loud friendly pilots, ground units and ships talking among themselves are, as a share of Overwatch's volume. The controller and the tower aren't affected. 1 = as loud as them. (Until 0.41 this was \"Radio Chatter Volume\", 0.45.)",
                new AcceptableValueRange<float>(0f, 1f)));
            RadioSpeakPrompts = cfg.Bind(h, "Radio Speaking Prompts", false,
                "With Overwatch: show what it wants you to say into your microphone (\"RADIO INSTRUCTION\" and \"READ BACK\") with the radio captions. For pilots who talk to it.");
            RadioSaysCallsign = cfg.Bind(h, "Radio Says Your Callsign", false,
                "With Overwatch: let it call you by the callsign it gives you (Falcon 1-1). Off: the callsign is cut from its recordings as they play, and from their captions, so it doesn't clash with what your WSO calls you.");
            HudCnoTsd = cfg.Bind(h, "CNO-EVIL TSD", true,
                "With CNO-EVIL on and its cockpit screens set to PortalMFD: its tactical display (TSD) shows in the missile radar's place, with its own tracks and threat data. It follows the range of a cockpit screen showing the TSD.");
            HudHideKaceyRwr = cfg.Bind(h, "Hide KaceyTronic RWR Display", true,
                "With KaceyTronic RWR installed: hide its scope and billboard while NOWT's HUD is up, since the missile radar shows the same threats in NOWT's style " +
                "(emitter labels on threat rings, beam lines, SEEN / TGT / MSL / HI-LO lights). Its warning sounds keep playing. Off: both show.");
            MissileRadarRange = cfg.Bind(h, "Missile Radar Range", 6f,
                new ConfigDescription("Missile radar scale in km (outer ring). Missiles further out sit on the rim.", new AcceptableValueRange<float>(2f, 30f)));
            HudMarkerSync = cfg.Bind(h, "Fix Marker Wobble", true,
                "Place the game's HUD elements that sit on world points (unit markers, hit markers, gun lead / CCIP / seeker, velocity vector, objective and airbase markers, runway outline, RWR icons) after the camera moves each frame. The game places them before, so they trail the camera by a frame and wobble when you swing the view fast.");
            NewHud = cfg.Bind(h, "New HUD", true,
                "New HUD in chase and cockpit views: throttle bar, weapons and countermeasures, minimap frame, missile impact camera.");
            HudFunds = cfg.Bind(h, "Show Funds", true,
                "Your money at the top of the screen, right of the impact camera. Changes show under it (green in, orange out), then slide up into it and it counts to the new total.");
            HudImpactCam = cfg.Bind(h, "Missile Impact Camera", true,
                "When one of your weapons is about to hit (missiles and bombs on aircraft, ground vehicles, buildings and ships), a panel at the top centre shows it from just behind the weapon, then HIT, KILL or MISS. A salvo opens one panel per weapon (see Impact Camera Panels).");
            HudKillCam = cfg.Bind(h, "Gun Kill Camera", true,
                "When your guns hit an aircraft or ground unit, the impact camera shows it from just short of it on your line of fire while the hits keep coming, and follows it down if it goes down.");
            JammingMarkerFlicker = cfg.Bind(h, "Jamming Marker Flicker", JamFlicker.Dim,
                "What being jammed does to the HUD's unit markers. Dim: they shake and flicker but stay at least half visible. " +
                "Vanish: the game's own effect, where strong jammers make most markers disappear for a frame on every jamming pulse (5 times a second). " +
                "Off: markers stay steady; only the jamming static tells you.");
            HudStutterLog = cfg.Bind(h, "UI Stutter Log", true,
                "Writes a line to the log for each frame that takes much longer than usual (NOWT's HUD time in it, garbage collections, the impact camera's render) and sums up the frames after the impact camera opens.");
            ImpactCamLead = cfg.Bind(h, "Impact Camera Lead Time", 6f,
                new ConfigDescription("How many seconds before a weapon is expected to hit its target (or the ground) its impact camera opens. Raise it to ride along longer; 60 shows most weapons from launch.", new AcceptableValueRange<float>(1f, 60f)));
            ImpactCamPanels = cfg.Bind(h, "Impact Camera Panels", 4,
                new ConfigDescription("Most impact cameras open at once (one per weapon in flight). Each one renders the scene again, so lower it if salvos make the game stutter. With two or more open, each one draws every second frame.", new AcceptableValueRange<int>(1, 4)));
            ImpactCamUnguided = cfg.Bind(h, "Impact Camera For Unguided Weapons", true,
                "Also open an impact camera for bombs and rockets with no target, shortly before they hit the ground (IMPACT, or KILL if they destroy something). Only the first weapon of a rocket salvo or bomb ripple gets one.");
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
                "Move the game's top-left message box (airbase captures, nuclear launch warnings, donations, mission messages) to NOWT's own lines near the top centre, and show what is said on the radio in the top left corner (Overwatch, NO Aces High, WSO Yappinator). Player chat stays in the game's box.");
            HudKillLog = cfg.Bind(h, "Kill Feed", true,
                "Replace the game's top-left kill feed with one that keeps aircraft, ships, aces and your own kills on top for longer, and folds missiles shot down into a running count per side (still uses the game's kill feed filter settings).");
            HudKillLogSides = cfg.Bind(h, "Kill Feed Side Colours", true,
                "In NOWT's kill feed, show enemy units in the colour the game's HUD marks them with. Off: everything in white.");
            HudSpectator = cfg.Bind(h, "Spectator Panel", true,
                "While the camera follows another unit, show NOWT's telemetry about it (damage diagram, speed, height, target, what it is doing, missiles on their way to it, weapons) in place of the game's row of boxes along the bottom.");
            SpectateNextKey = cfg.Bind(h, "Watch Next Aircraft Key", KeyCode.End, "Watch the next aircraft of the same side, or with Shift the next ace, while you have no aircraft yourself. Only works with the Spectator Panel on. None = no key.");
            SpectatePreviousKey = cfg.Bind(h, "Watch Previous Aircraft Key", KeyCode.Home, "Watch the previous aircraft of the same side, or with Shift the previous ace, while you have no aircraft yourself. Only works with the Spectator Panel on. None = no key.");
            HudRangeBar = cfg.Bind(h, "Missile Range Bar", true,
                "Replace the game's green missile range ladder and its big X with the style C range bar next to the crosshair, and show an orange X on the crosshair while the missile can't be fired.");
            HudHeli = cfg.Bind(h, "Heli HUD", true,
                "In a helicopter: a W at the nose that rolls with the heli (level bars either side), a square gun sight if \"Restyle Gun Sight\" is on, and an altimeter with climb rate left of the crosshair. Flight data shows speed, AoA and fuel only.");
            HudRestyleGunSight = cfg.Bind(h, "Restyle Gun Sight", false,
                "On: a square gun sight where each gun points (helicopter turrets and fixed guns, gun pods), replacing the game's turret crosshairs and SHOOT hint. Off (default): the game's own gun sights, as in vanilla.");
            // Was "Laser Guided Sight" (on by default); renamed so the vanilla look becomes the default for everyone.
            HudLaserSight = cfg.Bind(h, "Restyle Laser Sight", false,
                "Off (default): the game's own laser-guided sight, as in vanilla. On, for laser-guided missiles (AGR ...): replace the game's big launch ring, range ring, centre cross and the big X it shows while you can't fire with a square of corner brackets over the launch arc; it turns amber when you can fire. The game's hint and MAX range text stay.");
            HudNotchCue = cfg.Bind(h, "Notch Cue", true,
                "Radar missiles aimed at you, in the chase view: a tall box where to put your flight path marker to beam the missile's radar, like the game's cockpit threat cue " +
                "(the game shows that one only on the cockpit's 3D HUD). The missile whose radar is on you is bright with its seeker and distance; up to two more show dim. " +
                "Beaming makes chaff and jamming far more effective but doesn't break a lock by itself.");
            HudNextTarget = cfg.Bind(h, "Next Target Name", true,
                "The name of the enemy unit your lock button would take, under its marker, before you press it.");
            HudMissileArcs = cfg.Bind(h, "Missile Arcs", true,
                "In the outside view, a thin arc around your aircraft toward each missile aimed at you: the top is ahead, the bottom behind. " +
                "Faint and green while the missile is far, longer and brighter as it comes: yellow closing, red about to hit. IR beside it is a heat seeker, RDR a radar missile.");
            HudCountermeasureAdvice = cfg.Bind(h, "Countermeasure Advice", true,
                "With a missile coming at you, the countermeasure that answers it turns amber under the minimap: FLR for a heat seeker, ECM for a radar missile. " +
                "It pulses until you have it selected, then stays steady. Both light up when both sorts are close.");
            HudGunPip = cfg.Bind(h, "Gun Lead Pip", true,
                "Guns in the chase view: a ring where to point the gun so its rounds meet the selected target, like the game's cockpit gun pip " +
                "(the game shows that one only on the cockpit's 3D HUD). Put the nose marker on it and fire; its dot fills in when the shot is good. " +
                "While it shows, the nose marker sits on the gun's line at the target's range so the two line up exactly from behind the aircraft.");
            // Was "Bomb Sight" (on by default); renamed so the vanilla look becomes the default for everyone.
            HudBombSight = cfg.Bind(h, "Restyle Bomb Sight", false,
                "Off (default): the game's own bomb sight, as in vanilla (green impact pipper, its line and time of fall; the locked release cue). On: replace the game's round impact pipper with a flat white ring and cross lying on the ground where the bomb will hit (seen in perspective, tilted to the slope), time of fall beside it. The locked release indicator (line and closing brackets) stays as it is, only white.");
            HideJoinMessages = cfg.Bind(h, "Hide Join Messages", true,
                "Don't show \"<player> joined the game\", \"joined <faction>\" and \"Disconnected\" messages top-left. Other game messages still show.");
            HudMoveDamage = cfg.Bind(h, "Move Damage Diagram", true, "Move the game's aircraft damage diagram to sit above the minimap.");
            HudHideGameThreats = cfg.Bind(h, "Hide Game Missile Warnings", true,
                "Hide the game's incoming-missile text list (\"Missile [IR] 3.8km\") while the new HUD and the missile radar show. The missile tracks on the big map stay.");
            HudDamageAlwaysOn = cfg.Bind(h, "Damage Diagram Always Visible", true,
                "Keep the game's aircraft damage diagram on screen while the new HUD shows. The game fades it out about 10 s after the last hit.");
            HudHideGameFlight = cfg.Bind(h, "Hide Game Flight HUD", true,
                "Hide the game's centre flight readouts (speed, altitude, AoA, Mach, G, fuel/throttle arcs, heading tape, pitch ladder); the new HUD shows them top-left. Warnings, target markers and cockpit screens stay.");
        }
    }
}

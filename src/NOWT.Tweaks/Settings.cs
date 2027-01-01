using BepInEx.Configuration;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>NOWT-Tweaks settings (BepInEx/config/nowt.tweaks.cfg).</summary>
    internal class Settings
    {
        public ConfigEntry<bool> EscClosesMenus, MapMouseFallback;
        public ConfigEntry<float> MapDragSpeed;
        public ConfigEntry<bool> CameraMouseFallback;
        public ConfigEntry<float> CameraMouseSpeed;
        public ConfigEntry<bool> KeepWatchedUnit;
        public ConfigEntry<KeyCode> LetGoKey;
        public ConfigEntry<bool> SoftEngineReturn;
        public ConfigEntry<bool> RadarLockWarning, LockRules, OneLock, SkipEmptyWeapons, BlockFireAfterResume, HoldToUnlock;
        public ConfigEntry<KeyCode> MultiLockKey, DefensiveTargetKey;
        public ConfigEntry<float> HoldToUnlockTime, DoubleTapTime;
        public ConfigEntry<bool> DoubleTapLock, CounterWeapon;
        public ConfigEntry<bool> GEffectsInEveryView, GradualGEffects;
        public ConfigEntry<PilotSkill> PilotSkill;
        public ConfigEntry<bool> CockpitInertia, InertiaWithTrackIR, ChaseInertia;
        public ConfigEntry<float> CockpitRollLag, CockpitPitchLag, CockpitYawLag, CockpitLagTime, CockpitMaxLagAngle;
        public ConfigEntry<float> ChaseRollSway, ChaseMaxSwayAngle, ChaseDriftPerG, ChaseMaxDrift, ChaseInertiaTime;
        public ConfigEntry<float> CountermeasureSoundVolume, JammerVolume;
        public ConfigEntry<KeyCode> BothCountermeasuresKey, BothCountermeasuresToggleKey;
        public ConfigEntry<float> BattleMultiplier;
        public ConfigEntry<int> BattleMostPerSide, BattleMinFps;
        public ConfigEntry<string> BattleSkipMissions;

        public Settings(ConfigFile cfg)
        {
            const string g = "1. General";
            EscClosesMenus = cfg.Bind(g, "Esc Closes Menus", true,
                "Esc goes back one step in menus (clicks the Back/Close/Cancel button on top, closes popups and the settings menu). In a mission the game's own Esc (pause/resume) is unchanged.");
            MapMouseFallback = cfg.Bind(g, "Map Mouse Fallback", true,
                "Big map: zoom with the mouse wheel and drag with the left button even if the game's binds for that ('Zoom View', 'Pan View', 'Tilt View') are missing. Only acts when the game's own binds give nothing.");
            MapDragSpeed = cfg.Bind(g, "Map Drag Speed", 12f,
                new ConfigDescription("How far the big map moves per mouse movement when dragging with the fallback.", new AcceptableValueRange<float>(1f, 100f)));
            CameraMouseFallback = cfg.Bind(g, "Camera Mouse Fallback", true,
                "Free, controlled, orbit and flyby cameras: turn with the mouse even if the game's 'Pan View' / 'Tilt View' binds have no mouse axis. Only acts while those binds have nothing on the mouse.");
            CameraMouseSpeed = cfg.Bind(g, "Camera Mouse Speed", 1f,
                new ConfigDescription("How fast those cameras turn with the fallback.", new AcceptableValueRange<float>(0.1f, 5f)));
            KeepWatchedUnit = cfg.Bind(g, "Keep Watched Unit", true,
                "While you watch another unit and have no aircraft yourself, the movement keys take the camera around it: left and right circle, up and down raise and lower, forward and back go closer and farther off. Off: they drop to the free camera, as in the game.");
            LetGoKey = cfg.Bind(g, "Let Go Key", KeyCode.Space,
                "With Keep Watched Unit on: lets go of the unit and leaves you in the free camera. Does nothing while you have an aircraft. None = no key.");
            SoftEngineReturn = cfg.Bind(g, "Soft Engine Return", true,
                "Above Mach 1 the game silences your engine while you look from ahead of the aircraft. On: it fades back in when the view returns behind it. Off: it comes back in one step, which sounds like a boom.");

            const string w = "2. Weapons";
            LockRules = cfg.Bind(w, "Lock Rules", true,
                "AGMs and bombs: air targets can't be locked (switching to one drops air locks). Selecting several targets works as in the game (lock button, T, the minimap) unless One Lock At A Time is on.");
            OneLock = cfg.Bind(w, "One Lock At A Time", false,
                "Keep only the newest lock, whatever the weapon; hold the Multi Lock Key while locking to add one instead. Off = the game's own multi-target selection.");
            MultiLockKey = cfg.Bind(w, "Multi Lock Key", KeyCode.LeftControl,
                "With One Lock At A Time on: hold this while pressing the lock button to add a lock instead of replacing the current one. None = off.");
            SkipEmptyWeapons = cfg.Bind(w, "Skip Empty Weapons", true,
                "Next/previous weapon skips weapons with no ammo left. If nothing else has ammo, the current weapon stays selected.");
            BlockFireAfterResume = cfg.Bind(w, "Block Fire After Resume", true,
                "The fire button does nothing while a menu or the big map is open (also when the game's own Menu Weapon Safety option is off), and after you click RESUME or close the map it waits until it has been released, so those clicks can't fire your guns.");
            HoldToUnlock = cfg.Bind(w, "Hold Select To Drop Locks", false,
                "Hold the lock button (the game's 'Select' bind) to drop all locks. Turns off the game's hold-to-paint multi-lock, which uses the same hold. Off = the game's own hold-to-paint.");
            HoldToUnlockTime = cfg.Bind(w, "Unlock Hold Time", 0.4f,
                "Seconds to hold the lock button before locks drop. Always at least the game's click delay + 0.05 s.");
            DefensiveTargetKey = cfg.Bind(w, "Defensive Target Key", KeyCode.CapsLock,
                "Drop every target and select the nearest missile coming at you, to shoot it down. Press again after firing to take the next nearest missile that none of your missiles is on yet. Only missiles the game's missile warning knows about (seen, or tracked by your side). None = off.");
            CounterWeapon = cfg.Bind(w, "Switch To Counter Weapon", true,
                "The Defensive Target Key also selects the best weapon you carry for shooting the missile down: a short range heat seeker first, then another short range missile the game rates against missiles. Judged by the game's own ratings, range and seeker, so modded weapons count too; empty stations are skipped. Keeps your weapon if nothing suits. It only selects: you still fire.");
            DoubleTapLock = cfg.Bind(w, "Double Tap Lock For Defensive Target", false,
                "For controllers: a double tap of the lock button (the game's 'Select' bind) does the same as the Defensive Target Key while a missile is coming at you. With no missile coming, the taps lock as normal.");
            DoubleTapTime = cfg.Bind(w, "Double Tap Time", 0.3f,
                new ConfigDescription("Most seconds between the two taps of a double tap.", new AcceptableValueRange<float>(0.15f, 0.6f)));
            RadarLockWarning = cfg.Bind(w, "Radar Lock Warning", true,
                "Show enemy radar missile locks on you on the missile radar (NOWT-UI): a pulsing orange strobe toward each plane that has you locked. Off while CNO-EVIL is active (it handles radar).");

            const string p = "3. Pilot";
            GEffectsInEveryView = cfg.Bind(p, "G Effects In Every View", true,
                "Show the G effects (edges closing in, colour draining, dimming to black, muffled sound) in the chase and other views too. " +
                "The game shows them only in the cockpit, so outside it a blackout comes as a sudden cut to black.");
            GradualGEffects = cfg.Bind(p, "Gradual G Effects", true,
                "The G effects start earlier and build up smoothly: first the edges close in, then the colour drains, then the picture dims. " +
                "Off: the game's own curve in the cockpit. When you black out is Pilot Skill's business, not this setting's.");

            PilotSkill = cfg.Bind(p, "Pilot Skill", PilotSkills.Default,
                "How much G your pilot takes before blacking out. Experienced is the game's own pilot, who can hold 7 G for ever; Rookie holds 5.5, Veteran 8.5, Ace 10.5. " +
                "ByRank: starts at Rookie and grows to Ace as you rank up in a mission. Also on the Customize Mission page. In a multiplayer game someone else hosts, the game's own pilot flies.");

            const string i = "4. Camera Inertia";
            CockpitInertia = cfg.Bind(i, "Cockpit Inertia", true,
                "Cockpit view: your head has weight. When the aircraft rolls, pitches or yaws, the view lags a little behind and then catches up. " +
                "Works with mouse aim in the cockpit. (G pushing your head around the cockpit is the game's own cockpit camera inertia setting.)");
            CockpitRollLag = cfg.Bind(i, "Cockpit Roll Lag", 0.7f,
                new ConfigDescription("How much the view lags behind a roll: 0 = none, 1 = the head's full lag.", new AcceptableValueRange<float>(0f, 1f)));
            CockpitPitchLag = cfg.Bind(i, "Cockpit Pitch Lag", 0.35f,
                new ConfigDescription("How much the view lags behind a pitch (pulling up or pushing over): 0 = none, 1 = full.", new AcceptableValueRange<float>(0f, 1f)));
            CockpitYawLag = cfg.Bind(i, "Cockpit Yaw Lag", 0.35f,
                new ConfigDescription("How much the view lags behind a yaw (rudder, flat turns): 0 = none, 1 = full.", new AcceptableValueRange<float>(0f, 1f)));
            CockpitLagTime = cfg.Bind(i, "Cockpit Lag Time", 0.18f,
                new ConfigDescription("Seconds the head takes to catch up with the aircraft. Longer = a heavier, floatier head; in a steady roll the view trails by roll rate x this.",
                    new AcceptableValueRange<float>(0.05f, 1f)));
            CockpitMaxLagAngle = cfg.Bind(i, "Cockpit Max Lag Angle", 15f,
                new ConfigDescription("The view never lags more than this many degrees on any axis.", new AcceptableValueRange<float>(0f, 45f)));
            InertiaWithTrackIR = cfg.Bind(i, "Inertia With TrackIR", false,
                "Also apply cockpit inertia while head tracking (TrackIR) is on. Off: your real head is in charge.");

            ChaseInertia = cfg.Bind(i, "Chase Inertia", true,
                "Chase view: the camera drifts with G, so the aircraft moves in the frame when you pull, brake or slip, then settles, " +
                "and NOWT's mouse aim chase camera sways into rolls. Works with NOWT's mouse aim chase camera and the game's own.");
            ChaseRollSway = cfg.Bind(i, "Chase Roll Sway", 0.3f,
                new ConfigDescription("NOWT's mouse aim chase camera (level horizon): how far it tilts with a roll before levelling again. 0 = none, 1 = full. The game's own chase camera already rolls with the aircraft.", new AcceptableValueRange<float>(0f, 1f)));
            ChaseMaxSwayAngle = cfg.Bind(i, "Chase Max Sway Angle", 8f,
                new ConfigDescription("The camera never tilts more than this many degrees from the roll sway.", new AcceptableValueRange<float>(0f, 30f)));
            ChaseDriftPerG = cfg.Bind(i, "Chase Drift Per G", 1f,
                new ConfigDescription("How far the camera drifts per G, in percent of its distance from the aircraft. 0 = off.", new AcceptableValueRange<float>(0f, 5f)));
            ChaseMaxDrift = cfg.Bind(i, "Chase Max Drift", 12f,
                new ConfigDescription("The camera never drifts more than this percent of its distance on any axis.", new AcceptableValueRange<float>(0f, 40f)));
            ChaseInertiaTime = cfg.Bind(i, "Chase Inertia Time", 0.25f,
                new ConfigDescription("Seconds the chase camera's sway and drift take to follow and to settle.", new AcceptableValueRange<float>(0.05f, 1.5f)));

            const string b = "5. Battle Size";
            BattleMultiplier = cfg.Bind(b, "AI Aircraft Multiplier", 3f,
                new ConfigDescription("Bigger air battles: each side may have this many times the AI aircraft the mission allows in the air (Escalation allows 4 a side). " +
                    "1 = the mission's own number. More aircraft cost frame rate. In multiplayer only the host's setting counts.", new AcceptableValueRange<float>(1f, 10f)));
            BattleMostPerSide = cfg.Bind(b, "Most AI Aircraft Per Side", 16,
                new ConfigDescription("The multiplier never goes past this many AI aircraft a side. A mission that allows more by itself keeps its own number, and so does a number you pick in Customize Mission.", new AcceptableValueRange<int>(1, 64)));
            BattleMinFps = cfg.Bind(b, "Minimum Frame Rate", 50,
                new ConfigDescription("While the game runs slower than this many frames per second (frame generation not counted), no extra aircraft launch until it recovers. Those already flying stay. 0 = launch them anyway.",
                    new AcceptableValueRange<int>(0, 144)));
            BattleSkipMissions = cfg.Bind(b, "Leave These Missions Alone", "15. Breaking the Atoll, 16. Palace Arrest, Breakout",
                "Names of missions (comma-separated) that keep their own number of AI aircraft. The ones listed give only one side aircraft to launch, so a multiplier would tip the balance.");

            const string c = "6. Countermeasures";
            CountermeasureSoundVolume = cfg.Bind(c, "Switch Sound Volume", 0.5f,
                new ConfigDescription("Sound when you switch countermeasure: two soft pops for flares, a rising electronic sweep for ECM. 0 = no sound.", new AcceptableValueRange<float>(0f, 1f)));
            JammerVolume = cfg.Bind(c, "Jammer Volume", 1f,
                new ConfigDescription("How loud your own ECM is while it jams, the same from every view. 1 = as loud as the game plays it in the cockpit. " +
                    "It drops a little, and in pitch, as the capacitor empties. 0 = the game's own sound, which is hard to hear outside the cockpit.", new AcceptableValueRange<float>(0f, 1f)));
            BothCountermeasuresKey = cfg.Bind(c, "Flares And ECM Key", KeyCode.Y,
                "Hold to release flares and jam with ECM at the same time, whichever is selected. Flares run out and ECM drains the capacitor as usual. " +
                "In multiplayer only when you host. None = off.");
            BothCountermeasuresToggleKey = cfg.Bind(c, "Flares And ECM Toggle Key", KeyCode.U,
                "Press to make the game's own Countermeasures key release flares and ECM together; press again for the selected one only. " +
                "Off again in each new aircraft. In multiplayer only when you host. None = off.");
        }
    }
}

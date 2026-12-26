using BepInEx.Configuration;
using UnityEngine;

namespace NOWT.MouseFlight
{
    internal enum FlightControllerMode { Instructor, Classic }
    internal enum FlatAimRollMode { Bank, Level }
    internal enum OverrideMode { AllAxes, PerAxis }

    /// <summary>Controller gains for one aircraft class. Errors are in degrees, rates in deg/s.</summary>
    internal class Gains
    {
        public ConfigEntry<float> PitchP, PitchD, RollP, RollD, YawP, YawD, YawMax;
        public ConfigEntry<float> LevelAngle, AggressiveAngle, PushAngle, MaxNegativePitch, MaxAoA, YawZone;
        public ConfigEntry<float> FineZone, FineBoost, FineI, FineIMax;

        /// <summary>Settle onto the aim point: gain boost and a small leaky integral near the centre.</summary>
        public void BindFineAim(ConfigFile cfg, string section, float zone, float boost, float i, float iMax)
        {
            FineZone = cfg.Bind(section, "Fine Aim Zone", zone,
                "Within this many degrees of the aim point the settle boost and integral are fully on (fading out by twice this).");
            FineBoost = cfg.Bind(section, "Fine Aim Boost", boost,
                "Pitch and yaw gain multiplier inside the fine aim zone, so the nose snaps onto the aim instead of creeping. Lower if it wobbles around the centre.");
            FineI = cfg.Bind(section, "Fine Aim I", i,
                "Integral gain (input per degree-second) inside the fine aim zone; removes the slow leftover offset. 0 = off.");
            FineIMax = cfg.Bind(section, "Fine Aim I Max", iMax,
                "Largest input the integral may add on pitch or yaw.");
        }

        public Gains(ConfigFile cfg, string section,
            float pitchP, float pitchD, float rollP, float rollD, float yawP, float yawD, float yawMax,
            float levelAngle, float aggressiveAngle, float pushAngle, float maxNeg, float maxAoA, float yawZone = 0f)
        {
            PitchP = cfg.Bind(section, "Pitch P", pitchP, "Pitch command per degree of pitch error.");
            PitchD = cfg.Bind(section, "Pitch D", pitchD, "Pitch damping per deg/s of pitch rate.");
            RollP = cfg.Bind(section, "Roll P", rollP, "Roll command per degree of bank error.");
            RollD = cfg.Bind(section, "Roll D", rollD, "Roll damping per deg/s of roll rate.");
            YawP = cfg.Bind(section, "Yaw P", yawP, "Rudder command per degree of yaw error.");
            YawD = cfg.Bind(section, "Yaw D", yawD, "Rudder damping per deg/s of yaw rate.");
            YawMax = cfg.Bind(section, "Yaw Max", yawMax, "Largest rudder command the controller uses (0-1).");
            LevelAngle = cfg.Bind(section, "Wings Level Angle", levelAngle,
                "Below this angle between nose and aim point the controller keeps the wings level and uses rudder for fine aim.");
            AggressiveAngle = cfg.Bind(section, "Aggressive Turn Angle", aggressiveAngle,
                "Above this angle the controller banks fully toward the aim point and pulls.");
            YawZone = cfg.Bind(section, "Anti Roll Yaw Zone", yawZone,
                "Anti roll: while the aim point is less than this many degrees left/right of the nose, the plane keeps its wings level and turns with the rudder (and pitch) instead of rolling. Beyond it, banking blends in over the same distance again. 0 = off (bank for any turn).");
            PushAngle = cfg.Bind(section, "Push Angle", pushAngle,
                "If the aim point is less than this many degrees below the nose, bank toward it (or push, if it is straight below) instead of rolling inverted and pulling.");
            MaxNegativePitch = cfg.Bind(section, "Max Negative Pitch", maxNeg,
                "Limit on nose-down (negative G) command, 0-1.");
            MaxAoA = cfg.Bind(section, "Max AoA", maxAoA,
                "Angle of attack (degrees) where the controller stops pulling harder. Stall protection on top of the game's own limiter.");
        }
    }

    /// <summary>NOWT-MouseFlight settings (BepInEx/config/nowt.mouseflight.cfg).</summary>
    internal class Settings
    {
        public ConfigEntry<float> AimRingSize, CrosshairScale, HitMarkerOpacity;
        public ConfigEntry<bool> Enabled, ShowHudInChase, ShowAimReticle, ShowNoseMarker, ShowFlightPathMarker, ShowLeadDashes, ShowHitMarkers, KeyboardOverride;
        public ConfigEntry<KeyboardShortcut> ToggleKey;
        public ConfigEntry<float> MouseSensitivity, MaxAimPitch, KeyboardDeadzone;
        public ConfigEntry<bool> InvertMouseY, InvertPitchOutput, InvertRollOutput, InvertYawOutput;
        public ConfigEntry<float> CamDistance, CamHeight, CamStiffness, FovSpeedBoost, FovSpeedRef, MaxZoom;
        public ConfigEntry<bool> CockpitMouseAim, StartInChase;
        public ConfigEntry<float> CockpitStiffness;
        public ConfigEntry<KeyCode> FreeLookKey, AfterburnerKey, ZoomKey;
        public ConfigEntry<bool> FreeLookReleaseAims;
        public ConfigEntry<bool> ZoomEnabled;
        public ConfigEntry<float> ZoomFactor, ZoomSpeed;
        public ConfigEntry<bool> ShowThrottleReadout, ThrottleOn;
        public ConfigEntry<string> ThrottleUpKey, ThrottleDownKey;
        public ConfigEntry<float> ThrottleStep;
        public ConfigEntry<float> PitchSpeedRef, PitchSpeedMaxGain;
        public ConfigEntry<float> HoverAngle, TiltrotorMaxPitch, HoverRollP, HoverRollD;
        public ConfigEntry<float> HoverYawRate, HoverYawGain, AimFeedForward, FineBankPerDegree, FineBankMax;
        public ConfigEntry<float> HeliBankStartSpeed, HeliBankFullSpeed, HeliMaxBank, HeliBankPerDegree, HeliRollAmount;
        public ConfigEntry<bool> HeliKeysOn, HeliKeysStop;
        public ConfigEntry<float> HeliKeysPitch, HeliKeysBank, HeliKeysPitchFast, HeliKeysBankFast, HeliKeysResponse;
        public ConfigEntry<bool> OscillationGuard;
        public ConfigEntry<StallRecoveryMode> StallRecovery;
        public ConfigEntry<float> StallRecoveryMargin;
        public ConfigEntry<bool> KeyStallProtection;
        public ConfigEntry<KeyCode> TelemetryKey, DebugOverlayKey;
        public Gains Jet, Heli;

        // 4. Flight Feel - the instructor (overhaul.md)
        public ConfigEntry<FlightControllerMode> Controller;
        public ConfigEntry<FlatAimRollMode> FlatAimRoll;
        public ConfigEntry<OverrideMode> OverrideModeSetting;
        public ConfigEntry<float> Response, RollAmount, FlatAimAngle, WingsLevelAngle, RollPullAngle, FlatAimBankPerDegree, FlatAimBankMax;
        public ConfigEntry<float> NominalRollRate, SmallTurnRollRate, PushAngle, MaxPush, RudderMax, SoftAoALimit, SoftGLimit, HandBackTime;
        public ConfigEntry<float> PitchAngleGain, RollAngleGain, YawAngleGain, PitchResponseTime, RollResponseTime, YawResponseTime;
        public ConfigEntry<float> RateI, RollFlipHysteresis, FbwPitchLag, SideslipGain, StallMargin, AoAHoldGain, RollBeforePull, LevelTurnMargin, TurnBankMin;
        public ConfigEntry<bool> LevelSideTurns;
        public ConfigEntry<bool> LearnFlight, ResetLearned, AllowOverTheTop;
        public ConfigEntry<float> CamRelevelSpeed;

        public Settings(ConfigFile cfg)
        {
            const string g = "1. General";
            Enabled = cfg.Bind(g, "Enabled", true, "Fly with mouse aim in the chase (third-person) camera.");
            ToggleKey = cfg.Bind(g, "Toggle Key", new KeyboardShortcut(KeyCode.F8), "Turn mouse aim on or off in game.");
            ShowHudInChase = cfg.Bind(g, "Show HUD In Chase", true, "Keep the flight HUD and minimap on in the chase camera.");

            const string m = "2. Mouse";
            MouseSensitivity = cfg.Bind(m, "Sensitivity", 1.5f,
                new ConfigDescription("Aim point speed. 1.0 is roughly 0.1 degrees per pixel.", new AcceptableValueRange<float>(0.1f, 10f)));
            InvertMouseY = cfg.Bind(m, "Invert Y", false, "Moving the mouse up moves the aim point down.");
            MaxAimPitch = cfg.Bind(m, "Max Aim Pitch", 85f, "Highest/lowest the aim point can go, in degrees from the horizon. Only used with '3. Camera > Allow Over The Top' off.");
            KeyboardOverride = cfg.Bind(m, "Keyboard Override", true,
                "While any pitch/roll/yaw key (or stick) is held, you fly the plane yourself and mouse aim stops steering on every axis; it starts following the cursor again when you let go.");
            KeyboardDeadzone = cfg.Bind(m, "Keyboard Override Deadzone", 0.15f, "Axis input below this is ignored for the override.");
            OverrideModeSetting = cfg.Bind(m, "Keyboard Override Mode", OverrideMode.AllAxes,
                "AllAxes: holding any pitch/roll/yaw key hands you the whole plane. PerAxis: only that axis is yours; mouse aim keeps flying the others.");
            HandBackTime = cfg.Bind(m, "Keyboard Override Hand Back", 0.2f, "Seconds over which control blends back to mouse aim after you let go of the keys.");
            FreeLookKey = cfg.Bind(m, "Free Look Key", KeyCode.C, "Hold to look around without moving the aim point.");
            FreeLookReleaseAims = cfg.Bind(m, "Free Look Release Aims", true,
                "When you let go of Free Look, the aim point stays where you were looking and the plane turns to it. Off: the view swings back to the old aim point.");
            ZoomEnabled = cfg.Bind(m, "Hold To Zoom", true, "Hold the zoom key to magnify the view (chase and cockpit).");
            ZoomKey = cfg.Bind(m, "Zoom Key", KeyCode.Mouse1, "Hold to zoom. Default: right mouse button.");
            ZoomFactor = cfg.Bind(m, "Zoom Factor", 3.5f, "How much bigger things look while zooming (3.5 = 3.5x).");
            ZoomSpeed = cfg.Bind(m, "Zoom Speed", 12f, "How quickly the zoom eases in and out (higher = snappier).");

            const string t = "7. Throttle";
            ThrottleOn = cfg.Bind(t, "NOWT Throttle", true,
                "On: NOWT steps the throttle (0-100% dry, afterburner on its key). Off: the game's own throttle, which runs on into afterburner.");
            // The throttle binds: WheelUp, WheelDown, a key or mouse button name (KeyCode: PageUp, Mouse3...), or None.
            ThrottleUpKey = cfg.Bind(t, "Throttle Up", InputBind.WheelUpText,
                "Steps the throttle up (0-100%, 100% = full power without afterburner; on helicopters the collective; in auto-hover the climb rate). " +
                "WheelUp, WheelDown, a key or mouse button name (PageUp, Mouse3...), or None. A held key keeps stepping. With both throttle binds None, the game's own throttle is used.");
            ThrottleDownKey = cfg.Bind(t, "Throttle Down", InputBind.WheelDownText,
                "Steps the throttle down. Same choices as Throttle Up. A wheel bind replaces the game's wheel zoom while flying.");
            ThrottleStep = cfg.Bind(t, "Step", 3f, "Throttle change per step (wheel notch or key press), in percent.");
            AfterburnerKey = cfg.Bind(t, "Afterburner Key", KeyCode.LeftShift, "Hold for afterburner (aircraft that have one).");
            ShowThrottleReadout = cfg.Bind(t, "Show Throttle Readout", true, "Show 'THR xx%' / 'THR AB' on screen.");

            const string x = "8. Crosshair";
            ShowAimReticle = cfg.Bind(x, "Show Aim Reticle", true, "Draw a circle where the mouse aim point is.");
            ShowNoseMarker = cfg.Bind(x, "Show Nose Marker", true, "Draw a small ring with a dot where the nose is pointing.");
            ShowFlightPathMarker = cfg.Bind(x, "Show Flight Path Marker", true,
                "Draw a green circle with wings where the aircraft is actually going (its velocity vector), in the cockpit and chase views. Handy for notching a missile while you look elsewhere.");
            AimRingSize = cfg.Bind(x, "Aim Ring Diameter", 50f,
                new ConfigDescription("Diameter of the mouse-aim ring, in pixels at 1080p (scales with resolution).", new AcceptableValueRange<float>(20f, 300f)));
            CrosshairScale = cfg.Bind(x, "Crosshair Scale", 0.55f,
                new ConfigDescription("Size of the whole crosshair (ring, nose marker, lead dashes, can't-fire X). 1 = as designed.", new AcceptableValueRange<float>(0.1f, 3f)));
            ShowLeadDashes = cfg.Bind(x, "Show Lead Dashes", true, "Draw three curved dashes leading from the aim ring towards the nose marker when they are apart.");
            ShowHitMarkers = cfg.Bind(x, "Show Hit Markers", true,
                "When your guns hit, spikes light up around the aim ring: one more in each corner per hit, looping after five.");
            HitMarkerOpacity = cfg.Bind(x, "Hit Marker Opacity", 0.4f,
                new ConfigDescription("How solid the hit marker spikes are.", new AcceptableValueRange<float>(0.1f, 1f)));

            const string c = "3. Camera";
            StartInChase = cfg.Bind(c, "Start In Chase View", true,
                "Start each flight in the chase (third-person) view. Off = the game's cockpit view. The view key still switches as usual.");
            CamDistance = cfg.Bind(c, "Distance", 1.0f, "Camera distance as a multiple of the default chase distance. The scroll wheel zooms from half this out to Max Zoom Out.");
            CamHeight = cfg.Bind(c, "Height", 0.22f, "Camera height above the aircraft, as a fraction of the distance.");
            CamStiffness = cfg.Bind(c, "Stiffness", 18f, "How quickly the camera swings to follow the aim point. Higher is tighter.");
            FovSpeedBoost = cfg.Bind(c, "FOV Speed Boost", 8f, "Extra degrees of field of view at the reference speed.");
            FovSpeedRef = cfg.Bind(c, "FOV Reference Speed", 340f, "Speed (m/s) at which the full FOV boost applies.");
            MaxZoom = cfg.Bind(c, "Max Zoom Out", 4f, "How far the scroll wheel can pull the camera back (multiple of the distance).");
            AllowOverTheTop = cfg.Bind(c, "Allow Over The Top", true,
                "Chase view: the aim can go past straight up or down (loops); the camera rolls with it and levels itself again afterwards. Off = aim stops at Max Aim Pitch, camera always level.");
            CamRelevelSpeed = cfg.Bind(c, "Relevel Speed", 2.5f, "Chase view: how quickly the camera rolls back to a level horizon (after a loop).");
            CockpitMouseAim = cfg.Bind(c, "Cockpit Mouse Aim", true,
                "Use mouse aim in the cockpit view too: your head follows the aim point and the plane flies to it.");
            CockpitStiffness = cfg.Bind(c, "Cockpit Stiffness", 30f, "How tightly the cockpit view follows the aim point and the plane's roll.");

            Jet = new Gains(cfg, "4. Jet Tuning",
                pitchP: 0.08f, pitchD: 0.012f, rollP: 0.035f, rollD: 0.004f,
                yawP: 0.12f, yawD: 0.02f, yawMax: 1f,
                levelAngle: 2f, aggressiveAngle: 10f, pushAngle: 12f, maxNeg: 0.35f, maxAoA: 22f, yawZone: 0f);
            Jet.BindFineAim(cfg, "4. Jet Tuning", zone: 3f, boost: 1.6f, i: 0.03f, iMax: 0.15f);
            FineBankPerDegree = cfg.Bind("4. Jet Tuning", "Fine Bank Per Degree", 6f,
                "Finishing a turn: degrees of bank per degree the aim is to the side of the nose, so the plane rolls the last few degrees in instead of flattening out and creeping with the rudder. 0 = off (wings level + rudder). Lower if it rocks its wings near the aim.");
            FineBankMax = cfg.Bind("4. Jet Tuning", "Fine Bank Max", 60f, "Steepest bank (degrees) the finishing roll uses.");
            PitchSpeedRef = cfg.Bind("4. Jet Tuning", "Pitch Speed Reference", 150f,
                "Above this forward speed (m/s) the pitch gains (and the push limit) grow in proportion to speed, because the game's G limiter makes the same input turn the nose slower when fast. Lower = more pitch authority at speed.");
            PitchSpeedMaxGain = cfg.Bind("4. Jet Tuning", "Pitch Speed Max Gain", 3f,
                "Largest multiplier the high-speed pitch scaling may apply. 1 = off. Lower if the nose bobs up and down at high speed.");
            HoverAngle = cfg.Bind("4. Jet Tuning", "VTOL Hover Angle", 45f,
                "Nozzle angle (degrees down) from which a VTOL is flown as hovering: wings held level, turns made with the yaw. Blends in over the 10 degrees before it.");
            TiltrotorMaxPitch = cfg.Bind("4. Jet Tuning", "Tiltrotor Max Pitch", 35f,
                new ConfigDescription("Tiltrotors with their rotors up: steepest nose angle (degrees) the mouse asks for in the hover. It opens up with speed and as the rotors swing forward. Keep the mouse near the horizon to stop and hold position.", new AcceptableValueRange<float>(10f, 85f)));
            HoverRollP = cfg.Bind("4. Jet Tuning", "VTOL Hover Roll P", 0.03f,
                "Hovering: roll input per degree away from wings level.");
            HoverRollD = cfg.Bind("4. Jet Tuning", "VTOL Hover Roll D", 0.015f,
                "Hovering: roll damping per deg/s of roll rate. Higher holds the wings steadier; lower if the roll feels sluggish.");
            HoverYawRate = cfg.Bind("4. Jet Tuning", "VTOL Hover Yaw Rate", 35f,
                "Fastest turn (deg/s) a hovering VTOL makes toward the aim.");
            HoverYawGain = cfg.Bind("4. Jet Tuning", "VTOL Hover Yaw Gain", 0.02f,
                "Yaw input per deg/s of turn-rate error while hovering. Lower if it swings side to side; higher if it turns sluggishly.");
            Heli = new Gains(cfg, "5. Helicopter Tuning",
                pitchP: 0.03f, pitchD: 0.02f, rollP: 0.02f, rollD: 0.01f,
                yawP: 0.05f, yawD: 0.03f, yawMax: 1f,
                levelAngle: 0f, aggressiveAngle: 0f, pushAngle: 90f, maxNeg: 0.5f, maxAoA: 90f);
            HeliRollAmount = cfg.Bind("5. Helicopter Tuning", "Roll Amount", 0.4f,
                new ConfigDescription("Helicopters, and tiltrotors with their rotors up: how much mouse aim banks to turn. Lower = it spins on its rotor mast with the pedals up to a higher speed, and banks less. " +
                    "1 = banks into turns from low speed. Scales the two bank speeds below (0.4 = about twice as fast).", new AcceptableValueRange<float>(0f, 1f)));
            HeliBankStartSpeed = cfg.Bind("5. Helicopter Tuning", "Bank Start Speed", 8f,
                "Forward speed (m/s) below which the helicopter turns with the tail rotor (hover yaw), at Roll Amount 1.");
            HeliBankFullSpeed = cfg.Bind("5. Helicopter Tuning", "Bank Full Speed", 30f,
                "Forward speed (m/s) at and above which turns are flown by banking, with the tail rotor only coordinating and fine-aiming, at Roll Amount 1.");
            HeliMaxBank = cfg.Bind("5. Helicopter Tuning", "Max Bank", 50f, "Steepest bank (degrees) used for turns in forward flight.");
            HeliBankPerDegree = cfg.Bind("5. Helicopter Tuning", "Bank Per Degree", 1.5f,
                "Degrees of bank per degree of heading error in forward flight. Higher banks harder for small turns.");
            Heli.BindFineAim(cfg, "5. Helicopter Tuning", zone: 6f, boost: 2.2f, i: 0.04f, iMax: 0.25f);

            const string hk = "9. Helicopter Keys";
            HeliKeysOn = cfg.Bind(hk, "Easy Helicopter Keys", true,
                "Helicopters, and tiltrotors while their rotors point up: hold a pitch or roll key to lean to an angle, let go to level out. " +
                "Works with mouse aim off, and while your keys override mouse aim. Off = the game's own controls, where the lean stays until you undo it.");
            HeliKeysStop = cfg.Bind(hk, "Stop When Released", true,
                "Flying slowly with the pitch and roll keys released, lean against the drift until the aircraft stands still. Off = only level out.");
            HeliKeysPitch = cfg.Bind(hk, "Hover Pitch Angle", 20f,
                new ConfigDescription("How far (degrees) a held pitch key tips the nose while slow.", new AcceptableValueRange<float>(5f, 45f)));
            HeliKeysBank = cfg.Bind(hk, "Hover Bank Angle", 25f,
                new ConfigDescription("How far (degrees) a held roll key banks while slow.", new AcceptableValueRange<float>(5f, 45f)));
            HeliKeysPitchFast = cfg.Bind(hk, "Cruise Pitch Angle", 45f,
                new ConfigDescription("Furthest (degrees) the pitch keys move the nose up or down in forward flight. There the nose stays where you let go.", new AcceptableValueRange<float>(10f, 80f)));
            HeliKeysBankFast = cfg.Bind(hk, "Cruise Bank Angle", 55f,
                new ConfigDescription("How far (degrees) a held roll key banks in forward flight. Letting go levels out.", new AcceptableValueRange<float>(10f, 80f)));
            HeliKeysResponse = cfg.Bind(hk, "Response", 2.5f,
                new ConfigDescription("How quickly the aircraft goes to the angle. Lower = gentler; lower it if an aircraft rocks.", new AcceptableValueRange<float>(0.5f, 6f)));

            const string ff = "4. Flight Feel";
            Controller = cfg.Bind(ff, "Flight Controller", FlightControllerMode.Instructor,
                "Instructor: the rate controller (rate control, flat aim near the nose, roll and pull for big turns, learns each aircraft). " +
                "Classic: the simpler PD controller (the '4. Jet Tuning' settings). Helicopters, VTOL hover and the ground always use the classic code.");
            Response = cfg.Bind(ff, "Response", 1f,
                new ConfigDescription("How quickly the nose closes on the mark. Higher = snappier, lower = lazier.", new AcceptableValueRange<float>(0.3f, 2.5f)));
            RollAmount = cfg.Bind(ff, "Roll Amount", 0.4f,
                new ConfigDescription("Planes: how much mouse aim rolls to turn. Lower = small moves to the side are flown with the rudder first and the wings follow gently; bigger turns still roll and pull. " +
                    "1 = rolls for every correction.", new AcceptableValueRange<float>(0f, 1f)));
            FlatAimAngle = cfg.Bind(ff, "Flat Aim Angle", 7.2f,
                "Within this many degrees of the nose the mark is chased directly with pitch and rudder. At Roll Amount 1; a lower amount widens it, up to twice at 0.");
            RollPullAngle = cfg.Bind(ff, "Roll And Pull Angle", 20.5f,
                "Beyond this many degrees the plane rolls the mark over the canopy and pulls. Between this and Flat Aim Angle the two blend. Widened by a lower Roll Amount like Flat Aim Angle.");
            FlatAimRoll = cfg.Bind(ff, "Flat Aim Roll", FlatAimRollMode.Bank,
                "What the wings do in the flat-aim zone. Bank: bank a little toward the side the mark is on (rolls the last degrees in; NO's rudder is weak). " +
                "Level: wings level near the mark and the bank held otherwise, sideways error flown with the rudder.");
            WingsLevelAngle = cfg.Bind(ff, "Wings Level Angle", 2.1f, "Level mode: within this many degrees of the mark the wings are levelled.");
            FlatAimBankPerDegree = cfg.Bind(ff, "Flat Aim Bank Per Degree", 4f, "Bank mode: degrees of bank per degree the mark is to the side of the nose.");
            FlatAimBankMax = cfg.Bind(ff, "Flat Aim Bank Max", 45f, "Bank mode: steepest bank (degrees) in the flat-aim zone.");
            NominalRollRate = cfg.Bind(ff, "Nominal Roll Rate", 120f,
                "Roll rate (deg/s) for a medium correction (about 15 deg). Big turns may roll up to 1.5x this, never faster than the aircraft can.");
            SmallTurnRollRate = cfg.Bind(ff, "Small Turn Roll Rate", 0.3f,
                "Fraction of the nominal roll rate allowed for small corrections (10 deg and less), rising to 1.5x at 24 deg. Lower = calmer small corrections.");
            PushAngle = cfg.Bind(ff, "Push Angle", 12f,
                "If the mark is less than this many degrees below the nose, bank toward it (or push, if it is straight below) instead of rolling inverted and pulling.");
            MaxPush = cfg.Bind(ff, "Max Push", 0.35f, "Largest nose-down stick the instructor uses (0-1); limits negative G.");
            RudderMax = cfg.Bind(ff, "Rudder Max", 1f, "Largest rudder the instructor uses (0-1).");
            SoftAoALimit = cfg.Bind(ff, "Soft AoA Limit", 0f,
                "Angle of attack (deg) the instructor holds at most in a hard turn. 0 = automatic: Stall Margin under the main wing's stall angle (read from the game's lift curve; 18 if unreadable).");
            StallMargin = cfg.Bind(ff, "Stall Margin", 3f, "Automatic Soft AoA Limit: this many degrees under the wing's stall angle.");
            StallRecovery = cfg.Bind(ff, "Stall Recovery", StallRecoveryMode.Auto,
                "What mouse aim does once the plane is deep in a stall (AoA past the limit plus Stall Recovery Margin). " +
                "Auto: stop chasing the mark, push the nose toward the flight path and stop any spin, then hand back once the wing flies again. " +
                "Release: let go of the stick until it flies again (you can fly it out with the keys). Off: keep chasing the mark (can hold the plane in the stall).");
            StallRecoveryMargin = cfg.Bind(ff, "Stall Recovery Margin", 12f,
                "Degrees of AoA past the controller's AoA limit (Soft AoA Limit, or '4. Jet Tuning > Max AoA' for the classic controller) before Stall Recovery takes over.");
            KeyStallProtection = cfg.Bind(ff, "Key Stall Protection", true,
                "While you pull with a key or stick, keep the angle of attack under the same limit mouse aim holds, on jets whose own limiter is too weak to do it (the F-16M). " +
                "Other aircraft fly as before. Off, or with the aircraft's Stability Assist off: the full pull, which can flip such a jet when slow.");
            SoftGLimit = cfg.Bind(ff, "Soft G Limit", 0f,
                "Fraction of the aircraft's G limit the instructor won't pull past. 0 = off; the game's fly-by-wire still limits G.");
            AimFeedForward = cfg.Bind("2. Mouse", "Aim Feed Forward", 1f,
                new ConfigDescription("How much the nose leads with the mouse while you sweep the aim point (e.g. tracking a ground target). 1 = keeps pace with the mark, 0 = trails behind.", new AcceptableValueRange<float>(0f, 1f)));
            LearnFlight = cfg.Bind(ff, "Learn Aircraft Response", true,
                "Measure how each aircraft type answers its controls at each speed, and fly it accordingly. Saved in BepInEx/config/NOWT_learned.txt. Off = built-in defaults.");
            ResetLearned = cfg.Bind(ff, "Reset Learned Flight Data", false, "Set to true to forget everything learned (it switches itself back off).");

            const string a = "6. Advanced";
            PitchAngleGain = cfg.Bind(a, "Pitch Angle Gain", 3.7f, "Instructor: pitch rate (deg/s) per degree of error close to the mark.");
            RollAngleGain = cfg.Bind(a, "Roll Angle Gain", 4f, "Instructor: roll rate (deg/s) per degree of bank error close to the target bank.");
            YawAngleGain = cfg.Bind(a, "Yaw Angle Gain", 3f, "Instructor: yaw rate (deg/s) per degree of error close to the mark.");
            PitchResponseTime = cfg.Bind(a, "Pitch Response Time", 0.25f, "Instructor: how fast (s) the pitch rate is driven to the wanted rate. Lower = tighter, too low = twitchy.");
            RollResponseTime = cfg.Bind(a, "Roll Response Time", 0.15f, "Instructor: same for roll. Raise if the wings rock.");
            YawResponseTime = cfg.Bind(a, "Yaw Response Time", 0.5f, "Instructor: same for yaw. Raise if the nose wags side to side.");
            RateI = cfg.Bind(a, "Rate I", 1f, "Instructor: strength of the integral that removes leftover rate error (trim). 0 = off.");
            RollFlipHysteresis = cfg.Bind(a, "Roll Flip Hysteresis", 15f,
                "Instructor: with the mark nearly straight under the belly, keep rolling the same way unless it moves this many degrees to the other side.");
            RollBeforePull = cfg.Bind(a, "Roll Before Pull", 1f,
                "Instructor: in roll-and-pull turns, how much the pull waits for the roll. 1 = the nose arrives no sooner than the wings are rolled onto the mark " +
                "(stops the nose swinging up when the roll lags). Higher = wait longer, 0 = off (pull as soon as the bank is roughly right).");
            LevelSideTurns = cfg.Bind(ff, "Level Side Turns", true,
                "Moving the mouse sideways (level, or barely up) turns the plane by rolling or yawing, never by lifting the nose above the mark's height. " +
                "Stops the nose tilting up mid-turn while the wings are still rolling. Off = the plane may pull before the bank is in.");
            LevelTurnMargin = cfg.Bind(a, "Level Turn Margin", 3f,
                "Instructor, Level Side Turns: how fast (deg/s) the nose may still rise above the mark's height in a sideways turn. Higher = looser, lets turns bite sooner.");
            TurnBankMin = cfg.Bind(a, "Mid Turn Bank", 30f,
                "Instructor: banked steeper than this (fully from twice this), small corrections near the nose roll the lift vector onto the mark " +
                "instead of easing back to the flat-aim bank, so nudging the mouse down mid-turn rolls further and pulls down. Higher = only in steeper turns.");
            FbwPitchLag = cfg.Bind(a, "FBW Pitch Lag", 0.15f, "Instructor: how long (s) the game's fly-by-wire takes to reach a new pitch rate (measured 0.1-0.18).");
            AoAHoldGain = cfg.Bind(a, "AoA Hold Gain", 2f, "Instructor: at the AoA limit, pitch rate (deg/s) per degree of AoA away from the limit. Lower if the nose bobs at the limit.");
            SideslipGain = cfg.Bind(a, "Sideslip Gain", 1f, "Instructor: in roll-and-pull turns, yaw rate (deg/s) per degree of sideslip, to keep the turn coordinated.");
            OscillationGuard = cfg.Bind(a, "Oscillation Guard", true,
                "If an aircraft starts rocking or bobbing (fast pitch, roll or yaw reversals), automatically turn down that axis for that aircraft type, then recover slowly. Logged to the console when it happens.");
            TelemetryKey = cfg.Bind(a, "Telemetry Key", KeyCode.F10,
                "Start/stop recording flight telemetry (one CSV row per physics tick) to BepInEx/telemetry. Changes nothing about how the plane flies. None = off.");
            DebugOverlayKey = cfg.Bind(a, "Debug Overlay Key", KeyCode.F11,
                "Show/hide the flight debug overlay: speed, AoA, G, aim errors, rates, mod and game control outputs, the fly-by-wire's pitch rate. None = off.");
            InvertPitchOutput = cfg.Bind(a, "Invert Pitch Output", false, "Use only if the plane pitches away from the aim point.");
            InvertRollOutput = cfg.Bind(a, "Invert Roll Output", false, "Use only if the plane banks away from the aim point.");
            InvertYawOutput = cfg.Bind(a, "Invert Yaw Output", false, "Use only if the rudder pushes the nose away from the aim point.");
        }
    }
}

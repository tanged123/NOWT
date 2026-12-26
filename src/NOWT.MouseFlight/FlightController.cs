using System.Linq;
using Rewired;
using UnityEngine;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Turns the angle between the nose and the aim direction into pitch/roll/yaw.
    ///
    /// Game input conventions (from AutopilotPlane / Autopilot):
    ///   pitch +  = nose DOWN,  roll + = bank RIGHT,  yaw + = nose RIGHT.
    /// The game's ControlsFilter (fly-by-wire, G limiter) runs after these inputs.
    /// </summary>
    internal static class FlightController
    {
        /// <summary>True while a pitch/roll/yaw key is held and mouse aim is not steering.</summary>
        public static bool ManualControl { get; private set; }

        private static Player player;
        private static float hoverPitchTrim, hoverBankTrim;
        private static float finePitchI, fineYawI;
        private static Aircraft lastAc;
        private static Vector3 prevAim;
        private static readonly float[] manualW = new float[3], manualVal = new float[3];

        /// <summary>Per-axis keyboard override with a smooth hand-back to the controller.</summary>
        private static float Blend(int i, bool held, float val, float ctrl, float dt, float handBack)
        {
            if (held) { manualW[i] = 1f; manualVal[i] = val; }
            else manualW[i] = Mathf.Max(0f, manualW[i] - dt / handBack);
            return Mathf.Lerp(ctrl, manualVal[i], manualW[i]);
        }
        private static float markNoseUp, markYawRight; // smoothed aim-point angular rate, body frame, deg/s

        private class VtolInfo { public INozzleGauge Nozzle; public IWingAngleGauge Wing; public bool Any; }
        private static readonly System.Collections.Generic.Dictionary<Aircraft, VtolInfo> vtolCache =
            new System.Collections.Generic.Dictionary<Aircraft, VtolInfo>();

        /// <summary>Swivel nozzles, tilt wings, ducted lift fans or a repulsorlift, and where to read the thrust angle.</summary>
        private static VtolInfo Vtol(Aircraft ac)
        {
            if (vtolCache.TryGetValue(ac, out VtolInfo v)) return v;
            if (vtolCache.Count > 64) vtolCache.Clear();
            v = new VtolInfo();
            foreach (Component c in ac.GetComponentsInChildren<Component>(true))
            {
                if (v.Nozzle == null && c is INozzleGauge n) v.Nozzle = n;
            }
            v.Wing = HeliKeys.TiltWing(ac); // not a swing wing: sweeping back doesn't point the thrust down
            v.Any = v.Nozzle != null || v.Wing != null || ac.GetComponentInChildren<Repulsorlift>(true) != null;
            vtolCache[ac] = v;
            if (v.Any) Plugin.Log.LogInfo($"Flight: {ac.definition.name} is VTOL ({(v.Nozzle != null ? "nozzles" : v.Wing != null ? "tilt wing" : "repulsorlift")}); hover control while the thrust points down.");
            return v;
        }

        /// <summary>
        /// How far the thrust points down, 0..1: full hover from VTOL Hover Angle (45 deg) of nozzle / wing,
        /// blending in over the 10 deg before it; -1 if unknown. It used to blend over 30-75 deg, so at 45 deg
        /// two thirds of the jet logic (bank up to 90 deg toward the aim) was still flying a hovering aircraft.
        /// Nozzles read 0 = straight back, but tilt wings read 0 = rotors up, so theirs is turned round,
        /// and they blend over 20-45 deg down.
        /// </summary>
        /// <param name="wingDown">Tilt wings only: how far down (deg) the thrust points, 90 = rotors up; otherwise -1.</param>
        private static float ThrustDown(VtolInfo v, out float wingDown)
        {
            wingDown = -1f;
            float full = Mathf.Clamp(Plugin.Cfg.HoverAngle.Value, 15f, 90f);
            try
            {
                if (v.Nozzle != null) return Mathf.InverseLerp(full - 10f, full, v.Nozzle.GetNozzleAngle());
                if (v.Wing != null)
                {
                    // A tiltrotor hangs on its rotors for longer than a jet on its nozzles: same hand-over as the easy keys.
                    float down = HeliKeysMath.TiltThrustDown(v.Wing.GetWingAngle(), v.Wing.GetUpperAngleLimit());
                    wingDown = Mathf.Max(down, 0f);
                    return HeliKeysMath.RotorShare(down);
                }
            }
            catch { }
            return -1f;
        }

        private static readonly System.Collections.Generic.Dictionary<Aircraft, LandingGear[]> gearCache =
            new System.Collections.Generic.Dictionary<Aircraft, LandingGear[]>();

        internal static bool WeightOnWheels(Aircraft ac)
        {
            if (!gearCache.TryGetValue(ac, out LandingGear[] gears))
            {
                if (gearCache.Count > 64) gearCache.Clear();
                gears = ac.GetComponentsInChildren<LandingGear>(true);
                gearCache[ac] = gears;
            }
            foreach (LandingGear lg in gears)
                if (lg != null && lg.WeightOnWheel(0.05f)) return true;
            return false;
        }

        /// <summary>
        /// Oscillation guard, per aircraft type: one detector per axis (see OscillationDetector). Rocking on an
        /// axis turns that axis down for this type, then it recovers slowly. Pitch is guarded too: agile
        /// aircraft bobbed their nose with nothing to calm it.
        /// </summary>
        private class Osc
        {
            public readonly OscillationDetector Pitch = new OscillationDetector(10f), Roll = new OscillationDetector(12f), Yaw = new OscillationDetector(5f);
            public float LogT;
            public float PitchK => Pitch.Gain;
            public float RollK => Roll.Gain;
            public float YawK => Yaw.Gain;
        }
        private static readonly System.Collections.Generic.Dictionary<string, Osc> oscByType =
            new System.Collections.Generic.Dictionary<string, Osc>();

        private static Osc UpdateOsc(Aircraft ac, float noseUpRate, float rollRate, float yawRate, bool active)
        {
            string key = ac.definition != null ? ac.definition.name : ac.name;
            if (!oscByType.TryGetValue(key, out Osc o)) { o = new Osc(); oscByType[key] = o; }
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            bool on = Plugin.Cfg.OscillationGuard.Value;
            o.Pitch.Update(dt, noseUpRate, active, on);
            o.Roll.Update(dt, rollRate, active, on);
            o.Yaw.Update(dt, yawRate, active, on);

            o.LogT -= dt;
            if ((o.Pitch.Rocking || o.Roll.Rocking || o.Yaw.Rocking) && o.LogT <= 0f)
            {
                o.LogT = 2f;
                string axes = string.Join("+", new[] { o.Pitch.Rocking ? "pitch" : null, o.Roll.Rocking ? "roll" : null, o.Yaw.Rocking ? "yaw" : null }
                    .Where(x => x != null));
                Plugin.Log.LogInfo($"Flight: {key} rocking ({axes}); gains pitch x{o.PitchK:0.00}, roll x{o.RollK:0.00}, yaw x{o.YawK:0.00}.");
            }
            return o;
        }

        private static readonly StallGuard stallGuard = new StallGuard();
        private static float lastStallLog = -100f;

        private static readonly FlipRecorder flips = new FlipRecorder();
        private static Aircraft flipAc;

        /// <summary>Logs the seconds before a jet flips far past its stall, so a sudden departure can be explained afterwards.</summary>
        private static void WatchForFlip(Aircraft ac, bool jetFlight, float aoa, float noseUpRate, float rollRate, float stick, string pilot)
        {
            // Below 30 m/s the angle of attack says little (tail slides, a jump jet settling).
            if (ac != flipAc || !jetFlight || ac.speed < 30f) { flips.Reset(); flipAc = ac; }
            if (!jetFlight || ac.speed < 30f) return;
            string story = flips.Add(new FlipRecorder.Moment
            {
                Time = Time.fixedTime, Speed = ac.speed, AoA = aoa, NoseUpRate = noseUpRate, RollRate = rollRate, Stick = stick, Pilot = pilot,
            });
            if (story == null) return;
            int lost = ac.partLookup.Count(p => p != null && p.IsDetached());
            Plugin.Log.LogInfo($"Flight: {Learner.KeyOf(ac)} flipped, {ac.GetMass() / 1000f:0.0} t, stability assist {(ac.flightAssist ? "on" : "off")}, " +
                               $"throttle {ac.GetInputs().throttle:0.0}, {lost} part(s) lost: {story}");
        }

        /// <summary>True while mouse aim is recovering from (or handing back after) a stall.</summary>
        public static bool StallRecovery => stallGuard.Weight > 0f;

        public static void Apply(Aircraft ac, ControlInputs inputs)
        {
            var cfg = Plugin.Cfg;
            AircraftSurvey.Live(ac);
            bool heli = Helicopters.Is(ac);
            Gains g = heli ? cfg.Heli : cfg.Jet;

            Transform t = ac.cockpit.transform;
            Vector3 fwd = t.forward, up = t.up, right = t.right;
            Vector3 aim = MouseAim.AimDir;
            Vector3 localAim = t.InverseTransformDirection(aim);

            float angleOff = Vector3.Angle(fwd, aim);
            float pitchErr = -TargetCalc.GetAngleOnAxis(fwd, aim, right);   // + = aim above the nose
            float yawErr = TargetCalc.GetAngleOnAxis(fwd, aim, up);         // + = aim right of the nose
            float bankToLevel = TargetCalc.GetAngleOnAxis(up, Vector3.up, -fwd); // + = roll right to level the wings

            // Rates in deg/s, signed to match the errors above.
            Vector3 w = t.InverseTransformDirection(ac.rb.angularVelocity) * Mathf.Rad2Deg;
            float noseUpRate = -w.x;
            float rollRightRate = -w.z;
            float yawRightRate = w.y;
            Osc osc = UpdateOsc(ac, noseUpRate, rollRightRate, yawRightRate, !ManualControl && !StallRecovery);

            // VTOL with the thrust pointing down: the wings aren't flying it, so pointing the nose at
            // the aim just tips the lift-thrust over. Blend to hover control by how far down the
            // nozzles / wings point (or, with no gauge, by low airspeed): hold position with small
            // tilts, wings held level, turn with the yaw (below).
            float hover = 0f;
            // Tilt wings: how far down the rotors' thrust points (deg), -1 for everything else. While they hover
            // they are flown like helicopters: the nose follows the mouse (below, and TiltrotorMath).
            float wingDown = -1f, wingSpeed = 20f;
            if (!heli)
            {
                VtolInfo vi = Vtol(ac);
                if (vi.Any)
                {
                    AircraftParameters ap = ac.GetAircraftParameters();
                    float ts = ap != null && ap.takeoffSpeed > 1f ? ap.takeoffSpeed : 60f;
                    float vFwd = Vector3.Dot(ac.rb.velocity, fwd);
                    hover = ThrustDown(vi, out wingDown);
                    if (hover < 0f)
                        hover = 1f - Mathf.InverseLerp(0.5f * ts, 0.9f * ts, vFwd);
                    else
                        // Nozzles angled down but flying fast: the wings carry it, so fly it like a jet.
                        hover *= 1f - Mathf.InverseLerp(0.8f * ts, 1.2f * ts, vFwd);
                    if (wingDown >= 0f) wingSpeed = 0.8f * ts;
                }
            }
            // The game's auto-hover holds the attitude itself: it adds its own pitch / roll corrections to
            // ours (ControlsFilter.AutoHover) and sets the nozzles. Two controllers on the roll fought each
            // other, and with the nozzles read under the hover angle ours flew it as a jet and banked toward
            // the aim: barrel rolls. While it is on, it's a hover, and pitch / roll are left to the game (below).
            // A jet that drives itself in the hover (Project Wingman's Mk.1 with its skids out) levels itself too, and
            // reads the stick as a speed: a nose-up command would send it backwards. So it gets the same.
            bool gameHover = !heli && (ac.IsAutoHoverEnabled() || HoverJets.Drives(ac.definition.jsonKey, ac.gearDeployed));
            bool tiltrotor = wingDown >= 0f && !gameHover;
            float tiltFollow = 0f; // how much of the mark's own movement a tiltrotor's nose follows
            if (gameHover) hover = 1f;

            // On the ground: low, or any wheel carrying weight (the game's own nosewheel test). The
            // height test alone misses tall-geared aircraft, which then got air control on the runway.
            // A hovering VTOL is on the ground only once a wheel carries weight: the height test switched
            // the hover assist off a metre above the ground, just as it was landing.
            bool wheels = WeightOnWheels(ac);
            bool onGround = hover > 0f ? wheels : ac.radarAlt < ac.definition.spawnOffset.y + 1f || wheels;
            float bankErr;
            float pitchScale = 1f;
            float yawFade = 1f;
            float pedals = 1f; // helicopters: factor on the yaw gain
            float flatHeli = TurnShare.Flat(cfg.HeliRollAmount.Value);

            if (heli)
            {
                // Hover / slow: point the nose with the tail rotor, keep the disc nearly level.
                // Forward flight: tilt the disc into the turn (bank by heading error) and
                // use the tail rotor to keep the nose on the flight path (coordinated), plus fine aim.
                Vector3 fh = Vector3.ProjectOnPlane(fwd, Vector3.up), ah = Vector3.ProjectOnPlane(aim, Vector3.up);
                float headingErr = (fh.sqrMagnitude > 1e-4f && ah.sqrMagnitude > 1e-4f) ? Vector3.SignedAngle(fh, ah, Vector3.up) : yawErr;
                float fwdSpeed = fh.sqrMagnitude > 1e-4f ? Vector3.Dot(ac.rb.velocity, fh.normalized) : 0f;
                float bankAuth = TurnShare.HeliBankShare(fwdSpeed, cfg.HeliBankStartSpeed.Value, cfg.HeliBankFullSpeed.Value, cfg.HeliRollAmount.Value);

                float sideSpeed = fh.sqrMagnitude > 1e-4f ? Vector3.Dot(ac.rb.velocity, Vector3.Cross(Vector3.up, fh.normalized)) : 0f;
                float hoverBank = TurnShare.HeliSlowBank(yawErr, sideSpeed, flatHeli);
                float maxBank = cfg.HeliMaxBank.Value;
                float cruiseBank = Mathf.Clamp(headingErr * cfg.HeliBankPerDegree.Value, -maxBank, maxBank);
                float targetBank = Mathf.Lerp(hoverBank, cruiseBank, bankAuth);
                bankErr = onGround ? bankToLevel : bankToLevel + targetBank;
                pedals = TurnShare.HeliPedals(bankAuth, flatHeli);

                // Turning on the mast, the nose only has to reach the mark's height. Measured in the aircraft's own axes a
                // mark behind it reads as straight overhead, and the nose reared up instead of swinging round.
                if (!onGround)
                {
                    float nosePitch = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
                    float aimElev = Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg;
                    float lead = Mathf.Clamp(headingErr, -TiltrotorMath.MaxTurnLead, TiltrotorMath.MaxTurnLead) * bankAuth;
                    pitchErr = Mathf.Lerp(pitchErr, TiltrotorMath.PitchError(nosePitch, -bankToLevel, aimElev, lead), flatHeli);
                }

                if (!onGround && bankAuth > 0f)
                {
                    // Big turns: rudder chases zero sideslip instead of the aim. Small errors: rudder aims.
                    Vector3 lvel = t.InverseTransformDirection(ac.rb.velocity);
                    float slipErr = lvel.z > 1f ? Mathf.Atan2(lvel.x, lvel.z) * Mathf.Rad2Deg : 0f; // + = moving right of the nose
                    float bigTurn = Mathf.InverseLerp(8f, 20f, Mathf.Abs(headingErr));
                    yawErr = Mathf.Lerp(yawErr, slipErr, bankAuth * bigTurn);
                }
            }
            else if (onGround)
            {
                bankErr = bankToLevel;
            }
            else
            {
                // Bank needed (degrees, + = right) to bring the aim point where we want it.
                float bankAggressive;
                bool shallowBelow = localAim.y < 0f && pitchErr > -g.PushAngle.Value;
                if (shallowBelow)
                {
                    // Slightly below the nose: always bank TOWARD the side the aim is on, never away.
                    // Straight below -> wings level and push; out to the side -> up to 90° of bank, then pull.
                    float fromStraightDown = Mathf.Atan2(Mathf.Abs(localAim.x), -localAim.y) * Mathf.Rad2Deg; // 0..90
                    bankAggressive = Mathf.Sign(localAim.x) * fromStraightDown;
                }
                else
                {
                    // Above, beside, or far below: put the aim point "over the canopy" and pull.
                    bankAggressive = Mathf.Atan2(localAim.x, localAim.y) * Mathf.Rad2Deg;
                }

                float blend = Mathf.InverseLerp(g.LevelAngle.Value, Mathf.Max(g.AggressiveAngle.Value, g.LevelAngle.Value + 0.01f), angleOff);

                // Anti roll: small sideways corrections are flown flat with the rudder; only bank once the
                // aim point is well off to the side. Aim far below the nose (needs rolling over) is exempt.
                float zone = g.YawZone.Value;
                if (zone > 0f && !(localAim.y < 0f && pitchErr < -g.PushAngle.Value))
                    blend *= Mathf.InverseLerp(zone, zone * 2f, Mathf.Abs(yawErr));
                bankErr = Mathf.Lerp(bankToLevel, bankAggressive, blend);

                // Don't pull (or push) hard until the lift vector points roughly at the aim point.
                pitchScale = Mathf.Lerp(1f, 0.1f, Mathf.Clamp01(Mathf.Abs(bankAggressive) * blend / 90f));
                // Rudder is for fine aiming (and the whole anti-roll zone).
                float aggr = Mathf.Max(g.AggressiveAngle.Value, g.YawZone.Value);
                yawFade = 1f - Mathf.InverseLerp(aggr, aggr * 2f, angleOff);

                // Finishing the turn: keep rolling into it instead of flattening out and creeping the
                // last few degrees with the (slow) rudder. Bank in proportion to how far the mark is to
                // the side of the nose, measured against the horizon so the bank itself doesn't hide it;
                // the bank shrinks smoothly to wings-level as the nose arrives. Rudder still helps.
                float perDeg = cfg.FineBankPerDegree.Value;
                if (perDeg > 0f)
                {
                    Vector3 lvlRight = Vector3.Cross(Vector3.up, fwd);
                    if (lvlRight.sqrMagnitude > 1e-3f)
                    {
                        float latErr = Mathf.Asin(Mathf.Clamp(Vector3.Dot(aim, lvlRight.normalized), -1f, 1f)) * Mathf.Rad2Deg;
                        float fineBank = Mathf.Clamp(latErr * perDeg * osc.RollK, -cfg.FineBankMax.Value, cfg.FineBankMax.Value);
                        if (zone > 0f) fineBank *= Mathf.InverseLerp(zone, zone * 2f, Mathf.Abs(yawErr));
                        float useFine = 1f - Mathf.InverseLerp(g.AggressiveAngle.Value, g.AggressiveAngle.Value * 1.5f, angleOff);
                        bankErr = Mathf.Lerp(bankErr, bankToLevel + fineBank, useFine);
                        pitchScale = Mathf.Lerp(pitchScale, 1f, useFine);
                    }
                }
            }

            if (hover <= 0f || onGround) { hoverPitchTrim = 0f; hoverBankTrim = 0f; }
            else
            {
                float nosePitch = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
                float aimElev = Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg;
                Vector3 fh = Vector3.ProjectOnPlane(fwd, Vector3.up), ah = Vector3.ProjectOnPlane(aim, Vector3.up);
                float hoverYawErr = (fh.sqrMagnitude > 1e-4f && ah.sqrMagnitude > 1e-4f) ? Vector3.SignedAngle(fh, ah, Vector3.up) : 0f;

                // Position hold, like the game's auto-hover: tilt against drift so the lift-thrust
                // cancels it. Aim below the horizon asks for forward speed, above for backward
                // (3 deg dead zone, 0.5 m/s per deg, max 12 m/s). A slow trim learns the attitude
                // the aircraft needs to sit still (nozzles that point slightly aft, CoM offset...).
                Vector3 hv = ac.rb.velocity; hv.y = 0f;
                Vector3 fhn = fh.sqrMagnitude > 1e-4f ? fh.normalized : Vector3.forward;
                Vector3 rhn = Vector3.Cross(Vector3.up, fhn);
                float vf = Vector3.Dot(hv, fhn), vs = Vector3.Dot(hv, rhn);
                float wantVf = Mathf.Clamp(-Mathf.Sign(aimElev) * Mathf.Max(0f, Mathf.Abs(aimElev) - 3f) * 0.5f, -12f, 12f);
                const float gain = 0.7f, maxNose = 6f, maxBank = 5f;
                float dt = Mathf.Min(Time.deltaTime, 0.1f);
                hoverPitchTrim = Mathf.Clamp(hoverPitchTrim + (vf - wantVf) * 0.3f * dt * hover, -6f, 6f);
                hoverBankTrim = Mathf.Clamp(hoverBankTrim - vs * 0.3f * dt * hover, -4f, 4f);
                float targetNose = Mathf.Clamp((vf - wantVf) * gain + hoverPitchTrim, -maxNose, maxNose); // + = nose up
                float targetBank = Mathf.Clamp(-vs * gain + hoverBankTrim, -maxBank, maxBank);             // + = bank right
                float hoverPitchErr = targetNose - nosePitch;

                if (tiltrotor)
                {
                    // The nose goes where the mouse points, up to a steepest angle; only a mouse near the horizon
                    // at low speed holds position. With speed it banks into turns, with the helicopters' settings.
                    float hold = TiltrotorMath.HoldShare(aimElev, vf, wingDown);
                    hoverPitchTrim *= Mathf.Lerp(Mathf.Exp(-dt), 1f, hold); // learned standing still, so forget it in motion
                    float holdNose = Mathf.Clamp(vf * gain + hoverPitchTrim, -maxNose, maxNose);
                    float maxPitch = TiltrotorMath.MaxPitch(cfg.TiltrotorMaxPitch.Value, vf, HeliKeysMath.RotorShare(wingDown));
                    float turn = TurnShare.HeliBankShare(vf, cfg.HeliBankStartSpeed.Value, cfg.HeliBankFullSpeed.Value, cfg.HeliRollAmount.Value);
                    float lead = Mathf.Clamp(hoverYawErr, -TiltrotorMath.MaxTurnLead, TiltrotorMath.MaxTurnLead) * turn;
                    hoverPitchErr = TiltrotorMath.PitchError(nosePitch, -bankToLevel,
                        TiltrotorMath.NoseTarget(aimElev, maxPitch, holdNose, hold), lead);
                    if (Mathf.Abs(aimElev) < maxPitch) tiltFollow = 1f - hold;

                    float cruiseBank = Mathf.Clamp(hoverYawErr * cfg.HeliBankPerDegree.Value, -cfg.HeliMaxBank.Value, cfg.HeliMaxBank.Value);
                    targetBank = Mathf.Lerp(targetBank, cruiseBank, turn);
                    // Big turns: the bank does the turning, and the yaw only keeps the nose on the flight path.
                    Vector3 bodyVel = t.InverseTransformDirection(ac.rb.velocity);
                    float slip = bodyVel.z > 1f ? Mathf.Atan2(bodyVel.x, bodyVel.z) * Mathf.Rad2Deg : 0f;
                    hoverYawErr = Mathf.Lerp(hoverYawErr, slip, turn * Mathf.InverseLerp(8f, 20f, Mathf.Abs(hoverYawErr)));
                }

                pitchErr = Mathf.Lerp(pitchErr, hoverPitchErr, hover);
                bankErr = Mathf.Lerp(bankErr, bankToLevel + targetBank, hover);
                yawErr = Mathf.Lerp(yawErr, hoverYawErr, hover);
                pitchScale = Mathf.Lerp(pitchScale, 1f, hover);
                yawFade = Mathf.Lerp(yawFade, 1f, hover);
            }

            // Aim-point feed-forward: how fast the mark itself is moving (you sweeping the mouse to
            // follow a ground target). The D term damps the nose rate RELATIVE to the mark instead of
            // to the world, so the nose keeps pace with a moving mark instead of trailing behind it.
            {
                float dtm = Time.deltaTime;
                float ffNose = 0f, ffYaw = 0f;
                if (dtm > 1e-4f && prevAim.sqrMagnitude > 0.5f && Time.frameCount - MouseAim.JumpFrame > 1)
                {
                    Vector3 axis = Vector3.Cross(prevAim, aim);
                    float ang = Mathf.Asin(Mathf.Clamp(axis.magnitude, 0f, 1f)) * Mathf.Rad2Deg;
                    if (ang / dtm < 400f && axis.sqrMagnitude > 1e-12f)  // ignore jumps (view resets)
                    {
                        Vector3 lw = t.InverseTransformDirection(axis.normalized) * (ang / dtm);
                        ffNose = -lw.x; ffYaw = lw.y;
                    }
                }
                float k = 1f - Mathf.Exp(-Mathf.Max(dtm, 0f) / 0.06f);
                markNoseUp = Mathf.Lerp(markNoseUp, ffNose, k);
                markYawRight = Mathf.Lerp(markYawRight, ffYaw, k);
                prevAim = aim;
            }
            float ff = Mathf.Clamp01(cfg.AimFeedForward.Value) * (1f - hover) * (onGround ? 0f : 1f);
            float ffTilt = Mathf.Clamp01(cfg.AimFeedForward.Value) * tiltFollow; // pitch only, 0 unless a tiltrotor hovers

            // High-speed pitch authority: the game's G limiter caps the pull, so the pitch rate a given
            // input buys falls off as 1/speed (rate = g*G / v). Fixed gains then ask for only part of
            // the stick the keys would give. Scale P and D with speed above the reference so the loop
            // feels the same fast as slow (scaling both keeps the damping ratio).
            float pitchK = 1f;
            if (!heli && !onGround)
            {
                float vRef = Mathf.Max(cfg.PitchSpeedRef.Value, 1f);
                float vFwdP = Mathf.Max(0f, Vector3.Dot(ac.rb.velocity, fwd));
                pitchK = Mathf.Lerp(1f, Mathf.Clamp(vFwdP / vRef, 1f, Mathf.Max(cfg.PitchSpeedMaxGain.Value, 1f)), 1f - hover);
            }
            float pitchP = g.PitchP.Value * pitchK * osc.PitchK;
            float pitchUp = (pitchP * pitchErr - g.PitchD.Value * pitchK * (noseUpRate - Mathf.Max(ff, ffTilt) * markNoseUp)) * pitchScale;
            float rollRight = g.RollP.Value * osc.RollK * bankErr - g.RollD.Value * rollRightRate;
            float yawRight = (g.YawP.Value * pedals * osc.YawK * yawErr - g.YawD.Value * (yawRightRate - ff * osc.YawK * markYawRight)) * yawFade;

            // Keyboard / stick: which axes the player holds this tick.
            float kp = 0f, kr = 0f, ky = 0f, mp = 0f, mr = 0f, my = 0f;
            bool hp = false, hr = false, hy = false;
            if (cfg.KeyboardOverride.Value && GameManager.flightControlsEnabled)
            {
                if (player == null) player = ReInput.players.GetPlayer(0);
                float dz = cfg.KeyboardDeadzone.Value;
                kp = player.GetAxis("Pitch"); kr = player.GetAxis("Roll"); ky = player.GetAxis("Yaw");
                hp = Mathf.Abs(kp) > dz; hr = Mathf.Abs(kr) > dz; hy = Mathf.Abs(ky) > dz;
                mp = hp ? kp : 0f; mr = hr ? kr : 0f; my = hy ? ky : 0f;
            }
            ManualControl = hp || hr || hy;
            if (ManualControl && cfg.OverrideModeSetting.Value == OverrideMode.AllAxes) hp = hr = hy = true;

            if (ac != lastAc) { lastAc = ac; finePitchI = 0f; fineYawI = 0f; manualW[0] = manualW[1] = manualW[2] = 0f; stallGuard.Reset(); }
            if (!onGround && hover < 1f && !ManualControl)
            {
                // Final approach to the aim point (helicopters and planes, not VTOL hover): the plain P term
                // goes weak near the centre, so the nose crept in. Boost the gain inside the fine-aim zone, and add
                // a small integral there that learns the steady input needed against trim / weathervaning.
                float zone = Mathf.Max(g.FineZone.Value, 0.5f);
                float near = (1f - Mathf.InverseLerp(zone, zone * 2f, angleOff)) * (1f - hover);
                float boost = 1f + (Mathf.Max(g.FineBoost.Value, 1f) - 1f) * near;
                pitchUp += pitchP * pitchErr * (boost - 1f) * pitchScale;
                yawRight += g.YawP.Value * osc.YawK * yawErr * Mathf.Max(boost - pedals, 0f) * yawFade; // boost and pedals: the larger, not both

                float dt = Mathf.Min(Time.deltaTime, 0.1f);
                float ki = g.FineI.Value, cap = g.FineIMax.Value;
                if (near > 0f && ki > 0f)
                {
                    finePitchI = Mathf.Clamp(finePitchI + pitchErr * ki * dt * near, -cap, cap);
                    fineYawI = Mathf.Clamp(fineYawI + yawErr * ki * osc.YawK * dt * near, -cap, cap);
                }
                else
                {
                    float decay = Mathf.Exp(-dt * 2f); // leak away outside the zone instead of winding up
                    finePitchI *= decay; fineYawI *= decay;
                }
                pitchUp += finePitchI;
                yawRight += fineYawI;
            }
            else { finePitchI = 0f; fineYawI = 0f; }

            // Full-range AoA (valid at any attitude). The AoA protection used to run only with more than
            // 20 m/s of forward speed, and in a deep stall (AoA past ~70 deg at stall speed) the forward part
            // of the velocity drops below that: the protection switched itself off exactly when it mattered.
            Vector3 lv = t.InverseTransformDirection(ac.rb.velocity);
            float aoa = StallGuard.AngleOfAttack(lv.z, lv.y);
            bool jetFlight = !heli && !onGround && hover <= 0f && !gameHover;
            bool instrMode = cfg.Controller.Value == FlightControllerMode.Instructor;
            float aoaLimit = jetFlight && instrMode ? Instructor.AoaLimitFor(ac) : g.MaxAoA.Value;

            // Classic stall protection: stop pulling harder near the AoA limit, push past it. A hovering or
            // sinking VTOL reads as ~90 deg AoA, so with any hover blend it still needs real forward speed
            // (it used to shove the nose down, then up again: the VTOL rocking bug). A tiltrotor hangs on its
            // rotors until its wings carry it, so there it waits for that speed.
            if (!heli && !onGround && (hover <= 0f ? ac.speed > 15f : hover < 0.5f && lv.z > wingSpeed))
            {
                float headroom = g.MaxAoA.Value - aoa;
                if (headroom < 5f) pitchUp = Mathf.Min(pitchUp, headroom * 0.2f);
            }

            // Stall recovery: deep past the AoA limit, stop chasing the mark (which only held the nose up in
            // the stall) and fly the recovery, or let go of the stick, until the wing is flying again.
            StallRecoveryMode recMode = cfg.StallRecovery.Value;
            // Leaving jet flight (auto-hover, nozzles down, ground): drop the recovery at once. Fading it out
            // would push the nose down while the hover code or the game's auto-hover levels the aircraft.
            if (!jetFlight) stallGuard.Reset();
            bool wasStalled = stallGuard.Stalled;
            stallGuard.Update(Time.fixedDeltaTime, aoa, ac.speed, aoaLimit, cfg.StallRecoveryMargin.Value,
                jetFlight && !ManualControl && recMode != StallRecoveryMode.Off);
            if (stallGuard.Stalled != wasStalled && Time.time - lastStallLog > 1f)
            {
                lastStallLog = Time.time;
                Plugin.Log.LogInfo(stallGuard.Stalled
                    ? $"Flight: {Learner.KeyOf(ac)} stalled (AoA {aoa:0} deg, limit {aoaLimit:0}, {ac.speed * 3.6f:0} km/h); stall recovery ({recMode})."
                    : $"Flight: {Learner.KeyOf(ac)} recovered from the stall (AoA {aoa:0} deg, {ac.speed * 3.6f:0} km/h); mouse aim back.");
            }

            // The push limit grows with the same factor (the game's own G limiter still guards negative G).
            // A tiltrotor on its rotors gets the whole stick both ways: pushing is how it speeds up.
            float maxPush = Mathf.Min(1f, g.MaxNegativePitch.Value * pitchK);
            if (tiltrotor && hover > 0f) maxPush = Mathf.Lerp(maxPush, 1f, hover);
            pitchUp = Mathf.Clamp(pitchUp, -maxPush, 1f);
            rollRight = Mathf.Clamp(rollRight, -1f, 1f);
            yawRight = Mathf.Clamp(yawRight, -g.YawMax.Value, g.YawMax.Value);
            if (hover > 0f)
            {
                // Hovering: turn with the yaw (nozzle vectoring / reaction control), no banking into
                // the turn. Rate command, not angle: the error asks for a turn rate (capped), and the
                // yaw input steers the actual rate toward it. Vectoring answers with a lag, and the
                // old angle-based gain overshot further each swing. Full rudder is allowed: in a hover
                // the yaw does all the turning.
                float wantRate = Mathf.Clamp(yawErr * 1.2f, -cfg.HoverYawRate.Value, cfg.HoverYawRate.Value);
                if (Mathf.Abs(yawErr) < 0.5f) wantRate = 0f;
                float yawHover = Mathf.Clamp((wantRate - yawRightRate) * cfg.HoverYawGain.Value * osc.YawK, -1f, 1f);
                yawRight = Mathf.Lerp(yawRight, yawHover, hover);

                // Roll: hold the wings level (plus the small position-hold tilt) with much more damping
                // than the jet gains have. Reaction control answers with a lag, and the jet's light
                // damping let the roll build up until the aircraft tipped over. On the ground (a wheel
                // carrying weight) only damp: the gear holds the attitude, and levelling against a slope
                // or a bounce could tip it.
                float bankCmd = onGround ? 0f : bankErr;
                float rollHover = Mathf.Clamp(cfg.HoverRollP.Value * osc.RollK * bankCmd - cfg.HoverRollD.Value * rollRightRate, -1f, 1f);
                rollRight = Mathf.Lerp(rollRight, rollHover, hover);
                if (onGround) pitchUp = Mathf.Lerp(pitchUp, Mathf.Clamp(-g.PitchD.Value * noseUpRate, -0.3f, 0.3f), hover);
            }

            // Jets in forward flight: the instructor replaces everything above.
            bool useInstr = cfg.Controller.Value == FlightControllerMode.Instructor && !heli && !onGround && hover <= 0f;
            if (useInstr)
            {
                Instructor.Compute(ac, t, aim, markNoseUp, markYawRight, hp, hr, hy, osc.PitchK, osc.RollK, osc.YawK,
                    out pitchUp, out rollRight, out yawRight);
                finePitchI = 0f; fineYawI = 0f;
            }

            // Auto-hover: the game levels and holds position; mouse aim only turns (yaw).
            // The same for a modded helicopter's own hover hold, which only gets half the stick to correct with.
            bool ownHover = heli && Helicopters.HasOwnPhysics(ac) && ac.IsAutoHoverEnabled();
            if (gameHover || ownHover) { pitchUp = 0f; rollRight = 0f; }

            // Stall recovery takes the stick (blended in fast, handed back over ~0.6 s). Auto: push toward
            // the flight path until the AoA is down to half the limit, stop the roll and any spin. Release:
            // neutral stick. Keys and stick still override below, as always.
            float stallW = stallGuard.Weight;
            if (stallW > 0f)
            {
                float rp = 0f, rr = 0f, ry = 0f;
                if (recMode == StallRecoveryMode.Auto)
                {
                    rp = StallGuard.RecoveryPitch(aoa, noseUpRate, 0.5f * aoaLimit);
                    rr = StallGuard.RecoveryRoll(rollRightRate);
                    ry = StallGuard.RecoveryYaw(yawRightRate);
                }
                pitchUp = Mathf.Lerp(pitchUp, rp, stallW);
                rollRight = Mathf.Lerp(rollRight, rr, stallW);
                yawRight = Mathf.Lerp(yawRight, ry, stallW);
                // Don't let the controllers' integrals wind up against the recovery.
                if (stallW >= 0.999f) { Instructor.Reset(); finePitchI = 0f; fineYawI = 0f; }
            }

            float pitch = -pitchUp * (cfg.InvertPitchOutput.Value ? -1f : 1f);
            float roll = rollRight * (cfg.InvertRollOutput.Value ? -1f : 1f);
            float yaw = yawRight * (cfg.InvertYawOutput.Value ? -1f : 1f);

            // Keyboard / stick override: held axes are the player's (all of them in AllAxes mode). On
            // release each axis blends back from the player's last input to mouse aim over Hand Back.
            if (ManualControl)
            {
                HeliKeys.Apply(ac, onGround, ref mp, ref mr);
                KeyStall.Apply(ac, jetFlight, ref mp);
            }
            float dtF = Time.fixedDeltaTime, hb = Mathf.Max(cfg.HandBackTime.Value, 0.01f);
            pitch = Blend(0, hp, mp, pitch, dtF, hb);
            roll = Blend(1, hr, mr, roll, dtF, hb);
            yaw = Blend(2, hy, my, yaw, dtF, hb);

            inputs.pitch = Mathf.Clamp(pitch, -1f, 1f);
            inputs.roll = Mathf.Clamp(roll, -1f, 1f);
            inputs.yaw = Mathf.Clamp(yaw, -1f, 1f);

            WatchForFlip(ac, jetFlight, aoa, noseUpRate, rollRightRate, -inputs.pitch,
                ManualControl ? "keys" : stallW > 0f ? "stall recovery" : "mouse aim");

            // Learn how this aircraft answers its controls (any controller, keyboard included).
            Learner.Observe(Learner.KeyOf(ac), new Vector3(noseUpRate, rollRightRate, yawRightRate),
                new Vector3(-inputs.pitch, inputs.roll, inputs.yaw), ac.speed,
                // Not in or near a stall: the response there is nothing like normal flight, and learning it
                // skewed the slow-speed model the controller leans on to fly out.
                ok: !heli && !onGround && hover <= 0f && ac.speed > 40f && stallW <= 0f && Mathf.Abs(aoa) < aoaLimit + 5f);

            // For telemetry and the debug overlay (read only; changes nothing).
            FlightDebug.Tick = Time.fixedTime;
            FlightDebug.Instr = useInstr;
            FlightDebug.Heli = heli; FlightDebug.OnGround = onGround; FlightDebug.Manual = ManualControl; FlightDebug.Hover = hover;
            FlightDebug.AngleOff = angleOff; FlightDebug.PitchErr = pitchErr; FlightDebug.YawErr = yawErr; FlightDebug.BankErr = bankErr;
            FlightDebug.NoseUpRate = noseUpRate; FlightDebug.RollRightRate = rollRightRate; FlightDebug.YawRightRate = yawRightRate;
            FlightDebug.MarkNoseUp = markNoseUp; FlightDebug.MarkYawRight = markYawRight;
            FlightDebug.PitchScale = pitchScale; FlightDebug.YawFade = yawFade; FlightDebug.PitchK = pitchK;
            FlightDebug.OscPitchK = osc.PitchK; FlightDebug.OscRollK = osc.RollK; FlightDebug.OscYawK = osc.YawK;
            FlightDebug.StallWeight = stallW;
            FlightDebug.FinePitchI = finePitchI; FlightDebug.FineYawI = fineYawI;
            FlightDebug.KeyPitch = kp; FlightDebug.KeyRoll = kr; FlightDebug.KeyYaw = ky;
            FlightDebug.OutPitch = inputs.pitch; FlightDebug.OutRoll = inputs.roll; FlightDebug.OutYaw = inputs.yaw;
        }
    }
}

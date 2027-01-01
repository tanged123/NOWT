using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Mouse-aim instructor for aircraft in forward flight (overhaul.md "Design").
    ///
    /// Outer loop: where the mark is relative to the nose -> wanted pitch / roll / yaw rates.
    ///   Near the nose (Flat Aim Angle) the nose is pointed directly with pitch and yaw; far off
    ///   (Roll And Pull Angle) the lift vector is rolled onto the mark and the plane pulls; blended between.
    ///   Rates are shaped so the nose brakes in time (sqrt profile), and limited by the aircraft's
    ///   achievable rate, a roll-rate curve that keeps small corrections gentle, and soft AoA / G limits.
    /// Inner loop: wanted rate -> stick, from a model of how the aircraft answers its controls
    ///   (d rate/dt = A * stick - B * rate): the game's own fly-by-wire formula for pitch, the Learner for
    ///   the rest. Plus a small integral on the rate error.
    ///
    /// Outputs are in "intent" signs: + = nose up / roll right / nose right. FlightController converts.
    /// </summary>
    internal static class Instructor
    {
        // Debug / telemetry (last tick).
        public static float WDirect, DesPitch, DesRoll, DesYaw, AP, BP, AR, BR, AY, BY, AoaLimit;
        public static bool PitchFromFbw, RollLearned, YawLearned, YawFromFbw;
        public static float PathRate; // nose-up rate of the flight path (= pitch rate - AoA rate), deg/s
        public static float TauP, TauR; // response times the rate loops actually ask for (s), after the lag floor
        public static float ClimbCap = float.PositiveInfinity; // level-turn guard: most nose-up rate allowed this tick (deg/s)

        private const float MaxPitchLag = 0.6f, MaxRollLag = 1.2f;
        private const float MaxKTau = 0.69f; // angle gain x rate-loop lag for a damping ratio of 0.6

        private static float prevBankFlat;
        private static bool havePrevBankFlat, liftBelly;

        private static float prevAoa, aoaRate;
        private static bool havePrevAoa;
        private static float prevMarkEl, markElRate;
        private static bool havePrevMarkEl;

        private static Aircraft lastAc;
        private static float lastTick = -1f;
        private static float iPitch, iRoll, iYaw;
        private static int rollDir = 1;
        private static float bankFollow, yawHeld; // flat turning (TurnShare): the bank catching up, the rudder held
        private static float yawTight = 1f, yawTightRead = float.NegativeInfinity;

        // Per aircraft type: how much of our pitch rate feedback to keep on fly-by-wire (1 = all). Some
        // fly-by-wires ring: the Q-4D (UCAV1) flew 90 deg/s for a 34 deg/s command and swung back as far.
        // Our rate loop fed that back at full gain, slammed the stick both ways, and the pull side (push is
        // capped) ratcheted the AoA up into a stall. Where the rate runs well past the command, back off.
        private static readonly Dictionary<string, float> fbwRing = new Dictionary<string, float>();
        private static readonly HashSet<string> fbwRingLogged = new HashSet<string>();
        private static float fbwCmdLag, pitchOutF;
        public static float FbwRingK = 1f;

        public static void Reset() { iPitch = iRoll = iYaw = 0f; havePrevAoa = false; aoaRate = 0f; havePrevMarkEl = false; markElRate = 0f; havePrevBankFlat = false; liftBelly = false; bankFollow = yawHeld = 0f; }

        private static readonly Dictionary<string, float> stallCache = new Dictionary<string, float>();

        /// <summary>
        /// Stall AoA (deg) of the aircraft's main wing: the peak of the lift curve of the airfoil that
        /// carries the most wing area (AeroPart.airfoil indexes AircraftParameters.airfoils; the curve is
        /// sampled in radians). 0 if it can't be read.
        /// </summary>
        public static float StallAoA(Aircraft ac)
        {
            string key = Learner.KeyOf(ac);
            if (stallCache.TryGetValue(key, out float st)) return st;
            st = 0f;
            try
            {
                AircraftParameters ap = ac.GetAircraftParameters();
                if (ap != null && ap.airfoils != null && ap.airfoils.Length > 0)
                {
                    var area = new float[ap.airfoils.Length];
                    foreach (AeroPart part in ac.GetComponentsInChildren<AeroPart>(true))
                    {
                        int i = Traverse.Create(part).Field("airfoil").GetValue<int>();
                        if (i >= 0 && i < area.Length) area[i] += part.GetWingArea();
                    }
                    int best = 0;
                    for (int i = 1; i < area.Length; i++) if (area[i] > area[best]) best = i;
                    AnimationCurve lift = ap.airfoils[best].liftCoef;
                    if (lift != null && area[best] > 0f)
                    {
                        // First real peak: lift has dropped 3% below its best so far. A curve that never
                        // drops (FS-12 read as 44.5 deg) has no usable stall.
                        float bestCl = float.MinValue, peak = 0f;
                        for (float deg = 2f; deg <= 45f; deg += 0.25f)
                        {
                            float cl = lift.Evaluate(deg * Mathf.Deg2Rad);
                            if (cl > bestCl) { bestCl = cl; peak = deg; }
                            else if (bestCl > 0f && cl < bestCl * 0.97f) { st = peak; break; }
                        }
                        if (st > 35f) st = 0f;
                        Plugin.Log.LogInfo(st > 0f
                            ? $"Flight model: {key} main wing '{ap.airfoils[best].name}' ({area[best]:0.#} m2) stalls at {st:0.#} deg AoA."
                            : $"Flight model: {key} main wing '{ap.airfoils[best].name}' ({area[best]:0.#} m2) has no clear stall peak.");
                    }
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning($"Flight model: couldn't read {key}'s stall AoA: {e.Message}"); st = 0f; }
            if (stallCache.Count > 64) stallCache.Clear();
            stallCache[key] = st;
            return st;
        }

        /// <summary>
        /// The AoA (deg) the instructor holds at most: Soft AoA Limit if set, else Stall Margin under the main
        /// wing's stall angle (18 if unreadable), and never deep into the game's fly-by-wire alpha limiter.
        /// </summary>
        public static float ComputeAoaLimit(Aircraft ac, Telemetry.FbwInfo fi)
        {
            var cfg = Plugin.Cfg;
            if (cfg.SoftAoALimit.Value > 0f) return cfg.SoftAoALimit.Value;
            float stall = StallAoA(ac);
            float limit = stall > 0f ? stall - cfg.StallMargin.Value : 18f;
            // Below corner speed the game's fly-by-wire cuts the pitch command by alphaLimiterStrength per
            // degree past its alphaLimiter (the FS-12 from 27 deg, to nothing by 37). Pulling into that cut
            // bobs the nose, so hold the AoA where the cut is still a quarter.
            if (fi != null && fi.Enabled && fi.AlphaLimiter > 0f && fi.AlphaLimiterStrength > 0f)
                limit = Mathf.Min(limit, fi.AlphaLimiter + 0.25f / fi.AlphaLimiterStrength);
            return limit;
        }

        /// <summary>ComputeAoaLimit for an aircraft, reading its fly-by-wire (cached per type).</summary>
        public static float AoaLimitFor(Aircraft ac)
        {
            ControlsFilter cf = ac.GetControlsFilter();
            return ComputeAoaLimit(ac, Telemetry.Fbw(ac, cf, cf != null ? cf.GetFlyByWire() : null));
        }

        public static void Compute(Aircraft ac, Transform t, Vector3 aim, float markNoseUp, float markYawRight,
            bool ovPitch, bool ovRoll, bool ovYaw, float oscPitchK, float oscRollK, float oscYawK, out float pitchUp, out float rollRight, out float yawRight)
        {
            var cfg = Plugin.Cfg;
            float dt = Time.fixedDeltaTime;
            if (ac != lastAc || Time.fixedTime - lastTick > dt * 1.5f) { Reset(); lastAc = ac; yawTightRead = float.NegativeInfinity; }
            lastTick = Time.fixedTime;

            // --- Where things are ---
            Vector3 fwd = t.forward, up = t.up, right = t.right;
            Vector3 a = t.InverseTransformDirection(aim);
            float theta = Vector3.Angle(fwd, aim);
            float pitchErr = -TargetCalc.GetAngleOnAxis(fwd, aim, right);       // + = mark above the nose
            float yawErr = TargetCalc.GetAngleOnAxis(fwd, aim, up);             // + = mark right of the nose
            float bankToLevel = TargetCalc.GetAngleOnAxis(up, Vector3.up, -fwd); // + = roll right to level

            Vector3 w = t.InverseTransformDirection(ac.rb.angularVelocity) * Mathf.Rad2Deg;
            float wP = -w.x, wR = -w.z, wY = w.y;
            Vector3 lv = t.InverseTransformDirection(ac.rb.velocity);
            float speed = ac.speed;
            // Full-range AoA: it used to read 0 below 1 m/s of forward speed, i.e. in exactly the deep stall
            // (AoA past ~70 deg at stall speed) where the limit below matters most.
            float aoa = StallGuard.AngleOfAttack(lv.z, lv.y);
            float aos = lv.z > 1f ? Mathf.Atan2(lv.x, lv.z) * Mathf.Rad2Deg : 0f; // + = moving right of the nose

            // --- How the aircraft answers (A, B per axis) ---
            string key = Learner.KeyOf(ac);
            ControlsFilter cf = ac.GetControlsFilter();
            Telemetry.FbwInfo fi = Telemetry.Fbw(ac, cf, cf != null ? cf.GetFlyByWire() : null);
            bool fbw = fi != null && fi.Enabled && speed >= fi.MinSpeed && ac.radarAlt >= fi.MinAlt;
            Learner.Lookup(key, Learner.Pitch, speed, out float laP, out float lbP, out bool pitchLearned);
            float fbwK = 1f;
            if (fbw)
            {
                // Pitch stick is a rate command: the fly-by-wire flies stick * K deg/s with a lag. The lag grows
                // at low dynamic pressure (its elevator integrator gets less bite per unit of elevator): measured
                // ~0.1 s fast, 0.2-0.4 s below ~150 m/s, up to 0.8 s near the stall. Estimate it from the
                // q-ratio, and take the learned lag where that is longer.
                float rho = ac.GetAirDensity();
                float k = Mathf.Max(Telemetry.FbwPitchK(fi, speed, rho, ac.flightAssist), 1f);
                float qRatio = speed * speed * rho / Mathf.Max(fi.CornerSpeed * fi.CornerSpeed * 1.225f, 1f);
                float lag = Mathf.Max(cfg.FbwPitchLag.Value, 0.03f) / Mathf.Clamp(qRatio, 0.33f, 1f);
                if (pitchLearned && lbP > 0f) lag = Mathf.Max(lag, 1f / lbP);
                BP = 1f / Mathf.Min(lag, MaxPitchLag);
                AP = k * BP;
                fbwK = k;
            }
            else { AP = laP; BP = lbP; }
            PitchFromFbw = fbw;
            Learner.Lookup(key, Learner.Roll, speed, out AR, out BR, out RollLearned);
            Learner.Lookup(key, Learner.Yaw, speed, out AY, out BY, out YawLearned);
            // An aircraft with a rate controller of its own says how fast it turns at full stick: start from that
            // instead of the stock defaults, which are far too weak for it.
            if (fi != null && !RollLearned && fi.StickRollRate > 0f) LearnerFit.RateCommand(fi.StickRollRate, out AR, out BR);
            if (fi != null && !YawLearned && fi.StickYawRate > 0f) LearnerFit.RateCommand(fi.StickYawRate, out AY, out BY);

            // Never ask an axis to answer faster than it can (a slow aircraft overdriven to a fast response
            // overshoots and swings back: the slow-speed wobble), and slow the angle loop around it by the same
            // factor so it keeps the damping it has at speed. Pitch: the full lag; roll: half (its fitted lag
            // is noisy and the default would otherwise slow every unlearned aircraft).
            float tauP0 = Mathf.Max(cfg.PitchResponseTime.Value, 0.02f), tauR0 = Mathf.Max(cfg.RollResponseTime.Value, 0.02f);
            TauP = Mathf.Max(tauP0, Mathf.Min(1f / Mathf.Max(BP, 0.01f), MaxPitchLag));
            TauR = Mathf.Max(tauR0, 0.5f * Mathf.Min(1f / Mathf.Max(BR, 0.01f), MaxRollLag));
            float slowP = tauP0 / TauP, slowR = tauR0 / TauR;

            float yawMax = Mathf.Clamp01(cfg.RudderMax.Value);
            float maxPush = Mathf.Clamp01(cfg.MaxPush.Value);
            float capP = AP / BP;                          // steady nose-up rate at full stick
            float capY = AY / BY * yawMax;
            float capRollHard = AR / BR * 0.9f;

            // --- Shaping: how hard each axis may brake, and the linear gain near the target ---
            float resp = Mathf.Max(cfg.Response.Value, 0.05f);
            float alphaP = 0.5f * AP * resp, alphaR = 0.5f * AR * resp, alphaY = 0.5f * AY * yawMax * resp;
            float kP = cfg.PitchAngleGain.Value * resp * slowP, kR = cfg.RollAngleGain.Value * resp * slowR, kY = cfg.YawAngleGain.Value * resp;
            // The oscillation guard slows the roll / yaw rate loops; slow the angle loops by the same factor.
            // Slowing only the inner loop left the outer one outrunning it (damping 0.65 -> 0.3): the guard
            // turned a small rock into a steady side-to-side wobble, and kept it for ~40 s per aircraft type.
            float oscR = Mathf.Clamp(oscRollK, 0.1f, 1f), oscY = Mathf.Clamp(oscYawK, 0.1f, 1f);
            float oscP = Mathf.Clamp(oscPitchK, 0.1f, 1f);
            kP *= oscP; kR *= oscR; kY *= oscY;
            // A ringing fly-by-wire (see fbwRing) gets a slower pitch angle loop too.
            FbwRingK = fbw && fbwRing.TryGetValue(key, out float rk) ? rk : 1f;
            kP *= Mathf.Max(FbwRingK, 0.35f);
            // Angle gain x rate-loop time constant sets the damping (zeta = 1 / (2 sqrt(k tau))). Keep it at
            // least 0.6: yaw at gain 3 on its 0.5 s loop was 0.41 and swung the nose side to side.
            float tauY = Mathf.Max(cfg.YawResponseTime.Value, 0.02f) / oscY;
            kR = Mathf.Min(kR, MaxKTau / (TauR / oscR));
            kY = Mathf.Min(kY, MaxKTau / tauY);

            // Roll rate allowed for this size of correction (allowed roll rate coefficient): gentle when small.
            // Mid-turn weight (see the flat aim's lift-vector roll below): small corrections there may roll at the
            // nominal rate, not the calm small-turn rate.
            float turnW = Mathf.InverseLerp(cfg.TurnBankMin.Value, cfg.TurnBankMin.Value * 2f, Mathf.Abs(bankToLevel))
                * Mathf.InverseLerp(1f, 4f, theta);
            float rollCoeff = Mathf.Lerp(cfg.SmallTurnRollRate.Value, 1.5f, Mathf.InverseLerp(9.8f, 23.6f, theta));
            rollCoeff = Mathf.Max(rollCoeff, turnW);
            float capR = Mathf.Min(cfg.NominalRollRate.Value * rollCoeff, capRollHard);

            float ff = Mathf.Clamp01(cfg.AimFeedForward.Value);

            // --- Mode weight: 1 = flat aim, 0 = roll and pull ---
            // Less roll: a wider flat zone, where sideways errors go to the rudder first (see TurnShare).
            float rollAmount = cfg.RollAmount.Value;
            float flatTurn = TurnShare.Flat(rollAmount), rudderZone = TurnShare.RudderZone(rollAmount);
            float flatA = cfg.FlatAimAngle.Value * TurnShare.ZoneScale(rollAmount);
            float rpA = Mathf.Max(cfg.RollPullAngle.Value * TurnShare.ZoneScale(rollAmount), flatA + 0.5f);
            float tBlend = Mathf.InverseLerp(flatA, rpA, theta);
            WDirect = 1f - tBlend * tBlend * (3f - 2f * tBlend);

            // --- Flat aim ---
            float dPdir = Shape(pitchErr, alphaP, kP, capP) + ff * markNoseUp;
            float dYdir = Shape(yawErr, alphaY, kY, capY) + ff * markYawRight;
            float bankErrFlat;
            if (cfg.FlatAimRoll.Value == FlatAimRollMode.Level)
            {
                // Wings level close to the mark; between that and the flat zone's edge, hold the bank.
                float lvlA = cfg.WingsLevelAngle.Value;
                bankErrFlat = bankToLevel * (1f - Mathf.InverseLerp(lvlA, lvlA * 1.5f, theta));
            }
            else
            {
                // Bank a little toward the side the mark is on (measured against the horizon), level at the mark.
                bankErrFlat = bankToLevel;
                Vector3 lvlRight = Vector3.Cross(Vector3.up, fwd);
                if (lvlRight.sqrMagnitude > 1e-3f)
                {
                    float latErr = Mathf.Asin(Mathf.Clamp(Vector3.Dot(aim, lvlRight.normalized), -1f, 1f)) * Mathf.Rad2Deg;
                    float maxB = cfg.FlatAimBankMax.Value;
                    latErr = TurnShare.BankError(latErr, aos * Mathf.Cos(bankToLevel * Mathf.Deg2Rad), rudderZone, ref bankFollow, dt);
                    bankErrFlat += Mathf.Clamp(latErr * cfg.FlatAimBankPerDegree.Value, -maxB, maxB);
                }
            }
            // Mid-turn (already banked steeply) the mark near the nose is steered by the lift vector, as in
            // roll-and-pull: roll until the mark sits over the canopy (or under the belly, whichever is nearer).
            // Otherwise a nudge down mid-turn rolls the plane back toward the gentle flat-aim bank and pushes,
            // when it should roll further and pull down. Faded out right at the mark, where its direction from
            // the nose is noise.
            // Upside down the bank to level is ~180 deg and its sign flips with noise each tick (roll left,
            // roll right, go nowhere): keep rolling the way it was going until it is clearly past.
            if (havePrevBankFlat && Mathf.Abs(bankErrFlat) > 150f && Mathf.Abs(prevBankFlat) > 150f
                && Mathf.Sign(bankErrFlat) != Mathf.Sign(prevBankFlat))
                bankErrFlat += Mathf.Sign(prevBankFlat) * 360f;
            if (turnW > 0f)
            {
                float canopy = Mathf.Atan2(a.x, a.y) * Mathf.Rad2Deg;       // roll that puts the mark over the canopy
                float belly = canopy - Mathf.Sign(canopy) * 180f;          // ... or under the belly
                // The belly only if the roll leaves the plane upright: from inverted it held it there,
                // pushing at the mark, and never rolled out. Hysteresis around 90 deg (mark straight out to
                // the side) so the choice doesn't flip the roll command back and forth.
                bool bellyOk = Mathf.Abs(Mathf.DeltaAngle(0f, -bankToLevel + belly)) < 90f;
                liftBelly = bellyOk && Mathf.Abs(canopy) > (liftBelly ? 80f : 100f);
                float liftRoll = liftBelly ? belly : canopy;
                // The same roll measured the way bankErrFlat is: blending +175 with -178 gave ~0 (no roll).
                liftRoll = bankErrFlat + Mathf.DeltaAngle(bankErrFlat, liftRoll);
                bankErrFlat = Mathf.Lerp(bankErrFlat, liftRoll, turnW);
            }
            else liftBelly = false;
            if (Mathf.Abs(bankErrFlat) > 270f) bankErrFlat -= Mathf.Sign(bankErrFlat) * 360f;
            prevBankFlat = bankErrFlat; havePrevBankFlat = true;
            float dRdir = Shape(bankErrFlat, alphaR, kR, capR);

            // --- Roll and pull ---
            float rollErr;
            // Only right way up: inverted, "below the nose" is above the horizon, and pushing to it held the
            // plane upside down. Inverted, the mark goes over the canopy instead (rolls it upright).
            bool shallowBelow = a.y < 0f && a.z > 0f && pitchErr > -cfg.PushAngle.Value && Mathf.Abs(bankToLevel) < 90f;
            if (shallowBelow)
            {
                // Slightly below: bank toward its side (straight below = wings level, push).
                float fromDown = Mathf.Atan2(Mathf.Abs(a.x), -a.y) * Mathf.Rad2Deg;
                rollErr = Mathf.Sign(a.x) * fromDown;
            }
            else
            {
                rollErr = Mathf.Atan2(a.x, a.y) * Mathf.Rad2Deg; // put the mark over the canopy
                float h = cfg.RollFlipHysteresis.Value;
                if (Mathf.Abs(rollErr) > 180f - h)
                {
                    // Mark almost straight "under the belly": keep rolling the way we were going.
                    if ((int)Mathf.Sign(rollErr) != rollDir) rollErr -= Mathf.Sign(rollErr) * 360f;
                }
                else if (Mathf.Abs(rollErr) > 1f) rollDir = (int)Mathf.Sign(rollErr);
            }
            float dRrp = Shape(rollErr, alphaR, kR, capR);
            float gate = ovRoll ? 1f : Mathf.Lerp(1f, 0.1f, Mathf.Clamp01((Mathf.Abs(rollErr) - 15f) / 75f));
            float pullErr = shallowBelow ? pitchErr : theta;
            float pullRate = gate * Shape(pullErr, alphaP, kP, capP);
            // Don't out-pull the roll: pulling while the lift vector is still off the mark swings the nose past
            // it (in a turn, up above the horizon), and the roll then has to chase a mark that keeps moving away.
            // Slow the pull so it would close no sooner than the roll puts the mark over the canopy. The roll
            // time is the bank still to go at the roll rate asked for, plus the roll loop's lag to get going.
            float rollLeft = Mathf.Max(Mathf.Abs(rollErr) - 5f, 0f);
            float sync = Mathf.Max(cfg.RollBeforePull.Value, 0f);
            if (!ovRoll && rollLeft > 0f && sync > 0f)
            {
                float tRoll = rollLeft / Mathf.Max(Mathf.Abs(dRrp), 1f)
                    + TauR / Mathf.Max(oscRollK, 0.1f) * Mathf.Clamp01(rollLeft / 10f);
                float syncCap = Mathf.Abs(pullErr) / (tRoll * sync);
                pullRate = Mathf.Clamp(pullRate, -syncCap, syncCap);
            }
            float dPrp = pullRate + ff * markNoseUp;
            float dYrp = Mathf.Clamp(cfg.SideslipGain.Value * aos, -capY, capY); // coordinate: zero sideslip

            // --- Blend ---
            float dP = Mathf.Lerp(dPrp, dPdir, WDirect);
            float dR = Mathf.Lerp(dRrp, dRdir, WDirect);
            // The rudder keeps steering toward the mark further into the blend than the pitch does
            // (sqrt of the flat weight): sideways moves are flown with the rudder while it can still
            // help, instead of handing them all to the roll. Banked over in a roll-and-pull turn the
            // mark sits above the nose in body terms, so the yaw error (and this) is small there.
            float dY = Mathf.Lerp(dYrp, dYdir, Mathf.Sqrt(WDirect));

            // --- Level side turns ---
            // A mark moved sideways (level, or barely up) asks for a turn, not a climb. The pull only turns
            // the plane once the wings are rolled toward the mark; pulled any earlier it lifts the nose above
            // the horizon (the "random up tilt"). So the nose may rise toward the horizon no faster than the
            // mark's height above it asks for: the excess pull is held back until roll (or yaw, in the flat
            // zone) has done the turning. Nose elevation rate from body rates: pitch rate x cos(bank) - yaw rate
            // x sin(bank); the actual yaw rate counts, so a steady banked turn (which yaws on its own) reads level.
            ClimbCap = float.PositiveInfinity;
            float markEl = Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (havePrevMarkEl) markElRate = Mathf.Lerp(markElRate, (markEl - prevMarkEl) / dt, 1f - Mathf.Exp(-dt / 0.1f));
            prevMarkEl = markEl; havePrevMarkEl = true;
            if (cfg.LevelSideTurns.Value && !ovPitch && lv.z > 20f)
            {
                float bank = -bankToLevel * Mathf.Deg2Rad; // + = banked right
                float cosB = Mathf.Cos(bank), sinB = Mathf.Sin(bank);
                if (cosB > 0.15f)
                {
                    float noseEl = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
                    float elErr = markEl - noseEl; // + = mark above the nose, measured against the horizon
                    float allowEl = kP * Mathf.Max(elErr, 0f) + ff * Mathf.Max(markElRate, 0f) + cfg.LevelTurnMargin.Value;
                    ClimbCap = (allowEl + wY * sinB) / cosB;
                    if (dP > ClimbCap) dP = Mathf.Max(ClimbCap, Mathf.Min(dP, 0f));
                }
            }

            // --- Envelope ---
            // Limits hold the AoA / G at the limit instead of cutting the pull to zero: in a turn the nose
            // must keep rotating with the flight path, or the AoA collapses and it pulls again (a 1.5 Hz
            // pitch bob). Cap = flight-path rate + a correction toward the limit.
            if (havePrevAoa) aoaRate = Mathf.Lerp(aoaRate, StallGuard.DeltaAngle(prevAoa, aoa) / dt, 1f - Mathf.Exp(-dt / 0.05f));
            prevAoa = aoa; havePrevAoa = true;
            PathRate = wP - aoaRate;
            AoaLimit = ComputeAoaLimit(ac, fi);
            // At any airspeed worth flying, not only with 20 m/s of forward speed: past ~70 deg of AoA at stall
            // speed the forward part of the velocity falls under that, and the limit switched itself off.
            if (speed > 15f)
                dP = Mathf.Min(dP, PathRate + cfg.AoAHoldGain.Value * slowP * (AoaLimit - aoa));
            if (cfg.SoftGLimit.Value > 0f && speed > 20f)
            {
                AircraftParameters ap = ac.GetAircraftParameters();
                float gl = (fi != null && fi.Enabled ? fi.GLimit : ap != null ? ap.aircraftGLimit : 9f) * cfg.SoftGLimit.Value;
                float nz = Vector3.Dot(ac.accel + Vector3.up, up);
                dP = Mathf.Min(dP, PathRate + 0.7f * (gl - nz) * 9.81f / speed * Mathf.Rad2Deg);
            }
            DesPitch = dP; DesRoll = dR; DesYaw = dY;

            // --- Inner loops (the oscillation guard, if it sees rocking, slows roll / yaw down) ---
            // Past the AoA limit the push cap gives way: on the Q-4D 0.35 of push couldn't stop a 120 deg/s pitch-up
            // and it went to 42 deg AoA.
            float pushLo = speed > 15f ? Mathf.Lerp(maxPush, 1f, Mathf.InverseLerp(AoaLimit - 2f, AoaLimit + 4f, aoa)) : maxPush;
            pitchUp = RateLoop(dP, wP, AP, BP, TauP / oscP / FbwRingK, ref iPitch, -pushLo, 1f, ovPitch, dt);
            // A ringing fly-by-wire (rate-limited elevator, the airframe keeps rotating long after the stick
            // reverses) is set swinging by stick steps: smooth the stick on those, more the worse it rings.
            float smooth = fbw && !ovPitch ? 0.3f * Mathf.InverseLerp(1f, 0.3f, FbwRingK) : 0f;
            pitchOutF = smooth > 0.005f ? Mathf.Lerp(pitchOutF, pitchUp, 1f - Mathf.Exp(-dt / smooth)) : pitchUp;
            pitchUp = pitchOutF;
            if (fbw && !ovPitch)
            {
                // The rate the fly-by-wire should be flying by now (the command through its lag).
                float cmd = pitchUp * fbwK;
                fbwCmdLag = Mathf.Lerp(fbwCmdLag, cmd, 1f - Mathf.Exp(-dt * BP));
                if (Mathf.Abs(wP) > 1.6f * Mathf.Abs(fbwCmdLag) + 10f) FbwRingK = Mathf.Max(0.1f, FbwRingK - 3f * dt);
                else FbwRingK = Mathf.Min(1f, FbwRingK + dt / 60f);
                if (fbwRing.Count > 64) fbwRing.Clear();
                fbwRing[key] = FbwRingK;
                if (FbwRingK < 0.6f && fbwRingLogged.Add(key))
                    Plugin.Log.LogInfo($"Flight: {key} fly-by-wire overshoots pitch; pitch rate feedback x{FbwRingK:0.00}.");
            }
            else fbwCmdLag = wP;
            rollRight = RateLoop(dR, wR, AR, BR, TauR / Mathf.Max(oscRollK, 0.1f), ref iRoll, -1f, 1f, ovRoll, dt);
            // Yaw on fly-by-wire: the game's yaw input already IS a yaw-rate command (rad/s; its filter sets the
            // rudder and yaw vectoring to tightness x (input - yaw rate)). Our own rate loop on top multiplied its
            // rate feedback ~4x, which on thrust-vectoring aircraft (FS-12: yaw tightness 4, 15 deg yaw vectoring)
            // overshot and bounced side to side harder each swing. So ask for the rate and let the game's loop fly it.
            YawFromFbw = fbw;
            if (fbw)
            {
                // How hard that loop works differs by aircraft (yaw tightness 1 to 5). Flat turning needs a firm one, so
                // the loose ones are asked for more, up to the same strength, plus rudder held against the fin.
                if (Time.fixedTime - yawTightRead > 1f)
                {
                    yawTightRead = Time.fixedTime;
                    yawTight = cf.GetFlyByWire().GetParameters().Item2[13]; // live: the game changes it after spawning
                }
                yawHeld = ovYaw ? 0f : TurnShare.HoldRudder(yawHeld, yawErr * oscY, rudderZone, WDirect * flatTurn, dt);
                float yawCmd = TurnShare.YawCommand(dY, wY, yawTight, flatTurn * oscY) + yawHeld;
                yawRight = Mathf.Clamp(yawCmd * Mathf.Deg2Rad, -yawMax, yawMax);
                iYaw = 0f;
            }
            else
                yawRight = RateLoop(dY, wY, AY, BY, cfg.YawResponseTime.Value / Mathf.Max(oscYawK, 0.1f), ref iYaw, -yawMax, yawMax, ovYaw, dt);
        }

        /// <summary>
        /// Time-optimal-ish rate toward an angle error: as fast as the axis can still brake from
        /// (sqrt(2 a e)), linear close in (no chatter), never above the cap.
        /// </summary>
        private static float Shape(float err, float alpha, float k, float cap)
        {
            float m = Mathf.Abs(err);
            float r = Mathf.Min(Mathf.Sqrt(2f * Mathf.Max(alpha, 0f) * m), k * m, Mathf.Max(cap, 0f));
            return err < 0f ? -r : r;
        }

        /// <summary>
        /// Stick for a wanted rate on a plant d(rate)/dt = A u - B rate: cancel the damping, close the
        /// error with time constant tau, plus a small integral (anti-windup, cleared while overridden).
        /// </summary>
        private static float RateLoop(float want, float rate, float A, float B, float tau, ref float integ,
            float lo, float hi, bool overridden, float dt)
        {
            tau = Mathf.Max(tau, 0.02f);
            float err = want - rate;
            float u = (B * want + err / tau + integ) / Mathf.Max(A, 1e-3f);
            float uc = Mathf.Clamp(u, lo, hi);
            if (overridden) integ = 0f;
            else if (Mathf.Approximately(u, uc) || Mathf.Sign(err) != Mathf.Sign(u))
            {
                float ki = Plugin.Cfg.RateI.Value * 0.15f / (tau * tau);
                integ = Mathf.Clamp(integ + ki * err * dt, -0.2f * A, 0.2f * A);
            }
            return uc;
        }
    }
}

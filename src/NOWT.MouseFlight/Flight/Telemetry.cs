using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// What the flight controller did this physics tick. FlightController.Apply fills it in;
    /// telemetry and the debug overlay read it after the game's controls filter has run.
    /// Angles in degrees, rates in deg/s, signs as in FlightController (+ = nose up / bank right / nose right).
    /// </summary>
    internal static class FlightDebug
    {
        public static float Tick = -1f; // Time.fixedTime of the last Apply
        public static bool Heli, OnGround, Manual, Instr;
        public static float Hover, AngleOff, PitchErr, YawErr, BankErr;
        public static float NoseUpRate, RollRightRate, YawRightRate, MarkNoseUp, MarkYawRight;
        public static float PitchScale, YawFade, PitchK, OscPitchK, OscRollK, OscYawK, FinePitchI, FineYawI;
        public static float StallWeight; // stall recovery: 0 = mouse aim flying, 1 = recovery owns the stick
        public static float KeyPitch, KeyRoll, KeyYaw;
        public static float OutPitch, OutRoll, OutYaw; // sent to the game (game signs: pitch + = nose down)

        public static bool RanThisTick => Mathf.Abs(Tick - Time.fixedTime) < 1e-4f;
    }

    /// <summary>
    /// Flight telemetry (overhaul.md step 1). The telemetry key records one CSV row per physics tick
    /// of the local aircraft to BepInEx/telemetry; the overlay key shows the live numbers on screen.
    /// Nothing here changes how the aircraft flies.
    /// </summary>
    internal static class Telemetry
    {
        public static bool Recording => writer != null;
        public static bool OverlayOn;

        private static StreamWriter writer;
        private static string path;
        private static int rows;
        private static float lastFlush;
        private const int MaxRows = 250000; // ~80 min at 50 Hz
        private static readonly HashSet<string> paramsWritten = new HashSet<string>();
        private static readonly HashSet<string> paramsLogged = new HashSet<string>();
        private static readonly StringBuilder sb = new StringBuilder(512);
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private const string Header =
            "t,aircraft,view,ctrl,manual,heli,ground,hover,assist,fbw," +
            "spd,alt,ralt,rho,q,mach,aoa,aos,nz,throttle," +
            "off,ePitch,eYaw,eBank,wPitch,wRoll,wYaw,mPitch,mYaw," +
            "pScale,yFade,pitchK,oscR,oscY,iPitch,iYaw," +
            "kPitch,kRoll,kYaw,uPitch,uRoll,uYaw,fPitch,fRoll,fYaw,fbwRate,fbwK," +
            "instr,wDirect,dPitch,dRoll,dYaw,aP,bP,aR,bR,aY,bY,aoaLim,tauP,tauR,ring";

        // Live values for the overlay (updated every tick while the overlay or recording is on).
        private static Aircraft lastAc;
        private static float oSpd, oQ, oMach, oAoa, oNz, oFbwRate, oFbwK, oFP, oFR, oFY;
        private static bool oFbw, oAssist;

        public static void Toggle()
        {
            if (Recording) Stop("stopped");
            else Start();
        }

        private static void Start()
        {
            try
            {
                string dir = Path.Combine(Paths.BepInExRootPath, "telemetry");
                Directory.CreateDirectory(dir);
                path = Path.Combine(dir, $"NOWT_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
                writer = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 16);
                writer.WriteLine(Header);
                rows = 0;
                paramsWritten.Clear();
                lastFlush = Time.unscaledTime;
                Plugin.Log.LogInfo($"Telemetry recording to {path}");
                SceneSingleton<GameplayUI>.i?.GameMessage("Telemetry recording");
            }
            catch (Exception e)
            {
                writer = null;
                Plugin.Log.LogError($"Telemetry: could not start: {e.Message}");
            }
        }

        public static void Stop(string why)
        {
            if (writer == null) return;
            try { writer.Flush(); writer.Dispose(); } catch { }
            writer = null;
            Plugin.Log.LogInfo($"Telemetry {why}: {rows} rows in {path}");
            SceneSingleton<GameplayUI>.i?.GameMessage($"Telemetry saved ({rows} rows)");
        }

        /// <summary>After Aircraft.FilterInputs: the game's fly-by-wire has turned our inputs into its own.</summary>
        public static void AfterFilter(Aircraft ac)
        {
            LogParamsOnce(ac);
            if (!Recording && !OverlayOn) return;
            try { Sample(ac); }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Telemetry: {e}");
                Stop("stopped after an error");
                OverlayOn = false;
            }
        }

        private static void Sample(Aircraft ac)
        {
            if (ac.cockpit == null || ac.rb == null) return;
            Transform t = ac.cockpit.transform;
            Vector3 lv = t.InverseTransformDirection(ac.rb.velocity);
            float spd = ac.speed;
            float rho = ac.GetAirDensity();
            float q = 0.5f * rho * spd * spd;
            float sos = LevelInfo.GetSpeedOfSound(ac.GlobalPosition().y);
            float mach = sos > 1f ? spd / sos : 0f;
            float aoa = StallGuard.AngleOfAttack(lv.z, lv.y); // full range: a deep stall reads 94, not 0
            float aos = lv.z > 1f ? Mathf.Atan2(lv.x, lv.z) * Mathf.Rad2Deg : 0f;
            float nz = Vector3.Dot(ac.accel + Vector3.up, t.up);
            ControlInputs fin = ac.GetInputs();

            ControlsFilter cf = ac.GetControlsFilter();
            ControlsFilter.FlyByWire fbw = cf != null && !(cf is HeloControlsFilter) ? cf.GetFlyByWire() : null;
            FbwInfo fi = Fbw(ac, cf, fbw);
            bool fbwActive = fi != null && fi.Enabled && spd >= fi.MinSpeed && ac.radarAlt >= fi.MinAlt;
            float fbwRate = fbwActive ? -fbw.GetTargetPitchAngVel() * Mathf.Rad2Deg : 0f; // + = nose up
            float fbwK = fi != null && fi.Enabled ? FbwPitchK(fi, spd, rho, ac.flightAssist) : 0f;

            lastAc = ac;
            oSpd = spd; oQ = q; oMach = mach; oAoa = aoa; oNz = nz;
            oFbw = fbwActive; oAssist = ac.flightAssist; oFbwRate = fbwRate; oFbwK = fbwK;
            oFP = fin.pitch; oFR = fin.roll; oFY = fin.yaw;

            if (!Recording) return;
            if (!paramsWritten.Contains(Key(ac))) WriteParams(ac, cf, fi);

            bool ctrl = FlightDebug.RanThisTick;
            sb.Length = 0;
            F(Time.fixedTime, 3); S(Key(ac)); S(MouseAim.IsLive ? (MouseAim.Mode == MouseAim.ViewMode.Chase ? "chase" : "cockpit") : "-");
            B(ctrl); B(ctrl && FlightDebug.Manual); B(cf is HeloControlsFilter); B(ctrl && FlightDebug.OnGround); F(ctrl ? FlightDebug.Hover : 0f, 2);
            B(ac.flightAssist); B(fbwActive);
            F(spd, 1); F(ac.GlobalPosition().y, 0); F(ac.radarAlt, 0); F(rho, 3); F(q, 0); F(mach, 3); F(aoa, 2); F(aos, 2); F(nz, 2); F(fin.throttle, 2);
            if (ctrl)
            {
                F(FlightDebug.AngleOff, 2); F(FlightDebug.PitchErr, 2); F(FlightDebug.YawErr, 2); F(FlightDebug.BankErr, 2);
                F(FlightDebug.NoseUpRate, 2); F(FlightDebug.RollRightRate, 2); F(FlightDebug.YawRightRate, 2);
                F(FlightDebug.MarkNoseUp, 2); F(FlightDebug.MarkYawRight, 2);
                F(FlightDebug.PitchScale, 3); F(FlightDebug.YawFade, 3); F(FlightDebug.PitchK, 3);
                F(FlightDebug.OscRollK, 2); F(FlightDebug.OscYawK, 2); F(FlightDebug.FinePitchI, 3); F(FlightDebug.FineYawI, 3);
                F(FlightDebug.KeyPitch, 3); F(FlightDebug.KeyRoll, 3); F(FlightDebug.KeyYaw, 3);
                F(FlightDebug.OutPitch, 3); F(FlightDebug.OutRoll, 3); F(FlightDebug.OutYaw, 3);
            }
            else
            {
                // Mod not steering (mouse aim off, blacked out ...): still log the actual rates.
                Vector3 w = t.InverseTransformDirection(ac.rb.angularVelocity) * Mathf.Rad2Deg;
                sb.Append(",,,,"); F(-w.x, 2); F(-w.z, 2); F(w.y, 2);
                sb.Append(",,,,,,,,,,,,,,,"); // mark 2, internals 7, keys 3, outputs 3
            }
            F(fin.pitch, 3); F(fin.roll, 3); F(fin.yaw, 3); F(fbwRate, 2); F(fbwK, 2);
            if (ctrl && FlightDebug.Instr)
            {
                B(true); F(Instructor.WDirect, 3); F(Instructor.DesPitch, 2); F(Instructor.DesRoll, 2); F(Instructor.DesYaw, 2);
                F(Instructor.AP, 1); F(Instructor.BP, 2); F(Instructor.AR, 1); F(Instructor.BR, 2); F(Instructor.AY, 1); F(Instructor.BY, 2);
                F(Instructor.AoaLimit, 1); F(Instructor.TauP, 3); F(Instructor.TauR, 3); F(Instructor.FbwRingK, 2);
            }
            else { B(false); sb.Append(",,,,,,,,,,,,,,"); } // 14 instructor columns
            sb.Length--; // trailing comma
            writer.WriteLine(sb.ToString());

            if (++rows >= MaxRows) { Stop("stopped at the row limit"); return; }
            if (Time.unscaledTime - lastFlush > 2f) { writer.Flush(); lastFlush = Time.unscaledTime; }
        }

        private static void F(float v, int dec) { sb.Append(v.ToString(dec == 0 ? "0" : dec == 1 ? "0.0" : dec == 2 ? "0.00" : "0.000", Inv)).Append(','); }
        private static void B(bool v) { sb.Append(v ? '1' : '0').Append(','); }
        private static void S(string v) { sb.Append(v.Replace(',', ' ')).Append(','); }

        private static string Key(Aircraft ac) => ac.definition != null ? ac.definition.name : ac.name;

        // --- The game's fly-by-wire settings (private serialized fields, read once per aircraft type) ---

        internal class FbwInfo
        {
            public bool Enabled;
            public float GLimit, CornerSpeed, MaxPitchAngVel, MaxRollAngVel, MaxRollSpeed, AlphaLimiter, AlphaLimiterStrength;
            public float YawTightness, RollTightness, Opacity, PFast, DFast, IFactor, MinSpeed, MinAlt;
            public Vector3 Smoothing;
            public string AssistName;
            /// <summary>Roll / yaw rate (deg/s) at full stick, for a modded filter that reads the stick as a rate command; else 0.</summary>
            public float StickRollRate, StickYawRate;
        }

        /// <summary>
        /// Modded filters with a rate controller of their own, in place of the game's fly-by-wire. Each holds the
        /// rates it gives at full stick in maxRollAngularVel and maxYawAngularVel (rad/s).
        /// </summary>
        private static readonly HashSet<string> RateFilters = new HashSet<string>
        {
            "PWMk1.PWControlsFilter", // Project Wingman Mk.1
        };

        private static readonly Dictionary<string, FbwInfo> fbwCache = new Dictionary<string, FbwInfo>();

        internal static FbwInfo Fbw(Aircraft ac, ControlsFilter cf, ControlsFilter.FlyByWire fbw)
        {
            if (cf == null) return null;
            string key = Key(ac);
            if (fbwCache.TryGetValue(key, out FbwInfo fi)) return fi;
            fi = null;
            if (fbw != null)
            {
                var tf = Traverse.Create(fbw);
                var tc = Traverse.Create(cf);
                fi = new FbwInfo
                {
                    Enabled = fbw.Enabled,
                    GLimit = tf.Field("gLimitPositive").GetValue<float>(),
                    CornerSpeed = tf.Field("cornerSpeed").GetValue<float>(),
                    MaxPitchAngVel = tf.Field("maxPitchAngularVel").GetValue<float>(),
                    MaxRollAngVel = tf.Field("maxRollAngularVel").GetValue<float>(),
                    MaxRollSpeed = tf.Field("maxRollSpeed").GetValue<float>(),
                    AlphaLimiter = tf.Field("alphaLimiter").GetValue<float>(),
                    AlphaLimiterStrength = tf.Field("alphaLimiterStrength").GetValue<float>(),
                    YawTightness = tf.Field("yawTightness").GetValue<float>(),
                    RollTightness = tf.Field("rollTightness").GetValue<float>(),
                    Opacity = tf.Field("opacity").GetValue<float>(),
                    PFast = tf.Field("pFactorFast").GetValue<float>(),
                    DFast = tf.Field("dFactorFast").GetValue<float>(),
                    IFactor = tf.Field("iFactor").GetValue<float>(),
                    Smoothing = tf.Field("inputSmoothing").GetValue<Vector3>(),
                    MinSpeed = tc.Field("minSpeed").GetValue<float>(),
                    MinAlt = tc.Field("minAlt").GetValue<float>(),
                    AssistName = tc.Field("flightAssistName").GetValue<string>(),
                };
            }
            if (fi != null && RateFilters.Contains(cf.GetType().FullName))
            {
                var tc = Traverse.Create(cf);
                fi.StickRollRate = tc.Field("maxRollAngularVel").GetValue<float>() * Mathf.Rad2Deg;
                fi.StickYawRate = tc.Field("maxYawAngularVel").GetValue<float>() * Mathf.Rad2Deg;
                Plugin.Log.LogInfo(fi.StickRollRate > 0f && fi.StickYawRate > 0f
                    ? $"Flight model: {key} flies its own rate controller, full stick = roll {fi.StickRollRate:0} deg/s, yaw {fi.StickYawRate:0} deg/s."
                    : $"Flight model: {key}'s own rate controller can't be read; mouse aim may rock it.");
            }
            if (fbwCache.Count > 64) fbwCache.Clear();
            fbwCache[key] = fi;
            return fi;
        }

        /// <summary>
        /// Nose-up pitch rate (deg/s) the fly-by-wire asks for at full pull, from its own formula
        /// (ControlsFilter.FlyByWire.Filter). Ignores its AoA limiter and smoothing.
        /// </summary>
        internal static float FbwPitchK(FbwInfo fi, float speed, float rho, bool assist)
        {
            float qRatio = speed * speed * rho / Mathf.Max(fi.CornerSpeed * fi.CornerSpeed * 1.225f, 1f);
            float fast = fi.GLimit * 9.81f / Mathf.Max(speed, fi.CornerSpeed * 0.75f);
            if (qRatio < 1f) fast *= Mathf.Clamp(qRatio, 0.3f, 1f);
            float k = (assist || qRatio > 1.2f) ? fast : fi.MaxPitchAngVel;
            return k * Mathf.Rad2Deg;
        }

        private static string ParamsText(Aircraft ac, ControlsFilter cf, FbwInfo fi)
        {
            var s = new StringBuilder();
            s.Append(Key(ac)).Append(": filter ").Append(cf != null ? cf.GetType().Name : "none");
            if (fi != null)
            {
                s.Append(string.Format(Inv,
                    "; FBW {0}, G limit {1:0.#}, corner {2:0} m/s, slow pitch {3:0.##} rad/s, roll {4:0.##} rad/s (full above q-ratio {5:0.##}), " +
                    "AoA limiter {6:0.#} deg x{7:0.###}, yaw tightness {8:0.##}, roll tightness {9:0.##}, opacity {10:0.##}, P/I/D {11:0.##}/{12:0.###}/{13:0.##}, " +
                    "smoothing {14}, active above {15:0} m/s and {16:0.#} m, assist '{17}'",
                    fi.Enabled ? "on" : "off", fi.GLimit, fi.CornerSpeed, fi.MaxPitchAngVel, fi.MaxRollAngVel, fi.MaxRollSpeed,
                    fi.AlphaLimiter, fi.AlphaLimiterStrength, fi.YawTightness, fi.RollTightness, fi.Opacity, fi.PFast, fi.IFactor, fi.DFast,
                    fi.Smoothing, fi.MinSpeed, fi.MinAlt, fi.AssistName));
            }
            AircraftParameters ap = ac.GetAircraftParameters();
            if (ap != null)
                s.Append(string.Format(Inv, "; params G limit {0:0.#}, corner {1:0} m/s, max {2:0} m/s, takeoff {3:0} m/s, turn radius {4:0} m, PID ref {5:0} m/s",
                    ap.aircraftGLimit, ap.cornerSpeed, ap.maxSpeed, ap.takeoffSpeed, ap.turningRadius, ap.PIDReferenceAirspeed));
            return s.ToString();
        }

        /// <summary>Log each aircraft type's controls-filter settings once per session (also without recording).</summary>
        private static void LogParamsOnce(Aircraft ac)
        {
            string key = Key(ac);
            if (paramsLogged.Contains(key)) return;
            paramsLogged.Add(key);
            try
            {
                ControlsFilter cf = ac.GetControlsFilter();
                FbwInfo fi = Fbw(ac, cf, cf != null && !(cf is HeloControlsFilter) ? cf.GetFlyByWire() : null);
                Plugin.Log.LogInfo("Flight model: " + ParamsText(ac, cf, fi));
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Flight model: couldn't read {key}: {e.Message}"); }
        }

        private static void WriteParams(Aircraft ac, ControlsFilter cf, FbwInfo fi)
        {
            paramsWritten.Add(Key(ac));
            try { File.AppendAllText(Path.ChangeExtension(path, null) + "_aircraft.txt", ParamsText(ac, cf, fi) + Environment.NewLine); }
            catch (Exception e) { Plugin.Log.LogWarning($"Telemetry: couldn't write aircraft info: {e.Message}"); }
        }

        // --- Debug overlay ---

        private static GUIStyle style;

        public static void DrawOverlay()
        {
            if (!OverlayOn || Event.current.type != EventType.Repaint) return;
            if (style == null)
                style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, richText = false, padding = new RectOffset(8, 8, 6, 6) };

            var s = new StringBuilder();
            s.AppendLine(Recording ? $"TELEMETRY REC  {rows} rows" : "TELEMETRY (not recording)");
            if (lastAc == null || !GameManager.IsLocalAircraft(lastAc))
            {
                s.Append("no aircraft");
            }
            else
            {
                bool ctrl = Time.fixedTime - FlightDebug.Tick < 0.2f;
                s.AppendLine(string.Format(Inv, "{0}  {1}  assist {2}  FBW {3}", Key(lastAc),
                    !ctrl ? "mod idle" : FlightDebug.Manual ? "MANUAL" : "mouse aim", oAssist ? "on" : "off", oFbw ? "on" : "off"));
                s.AppendLine(string.Format(Inv, "spd {0,5:0} m/s  M {1:0.00}  q {2,6:0} Pa  AoA {3,5:0.0}  G {4,4:0.0}", oSpd, oMach, oQ, oAoa, oNz));
                if (ctrl)
                {
                    s.AppendLine(string.Format(Inv, "off {0,5:0.0}  err P {1,6:0.0}  Y {2,6:0.0}  bank {3,6:0.0}",
                        FlightDebug.AngleOff, FlightDebug.PitchErr, FlightDebug.YawErr, FlightDebug.BankErr));
                    s.AppendLine(string.Format(Inv, "rate P {0,6:0.0}  R {1,6:0.0}  Y {2,6:0.0}   mark P {3,5:0.0} Y {4,5:0.0}",
                        FlightDebug.NoseUpRate, FlightDebug.RollRightRate, FlightDebug.YawRightRate, FlightDebug.MarkNoseUp, FlightDebug.MarkYawRight));
                    if (FlightDebug.Instr)
                    {
                        s.AppendLine(string.Format(Inv, "want P {0,6:0.0}  R {1,6:0.0}  Y {2,6:0.0}   flat {3:0.00}  AoA lim {4:0.0}",
                            Instructor.DesPitch, Instructor.DesRoll, Instructor.DesYaw, Instructor.WDirect, Instructor.AoaLimit));
                        s.AppendLine(string.Format(Inv, "model P {0}{1:0}/{2:0.0}  R {3}{4:0}/{5:0.0}  Y {6}{7:0}/{8:0.0}  (A/B)",
                            Instructor.PitchFromFbw ? "fbw " : "", Instructor.AP, Instructor.BP,
                            Instructor.RollLearned ? "learned " : "default ", Instructor.AR, Instructor.BR,
                            Instructor.YawFromFbw ? "fbw " : Instructor.YawLearned ? "learned " : "default ", Instructor.AY, Instructor.BY));
                        s.AppendLine(string.Format(Inv, "response P {0:0.00} s  R {1:0.00} s", Instructor.TauP, Instructor.TauR));
                    }
                    else s.AppendLine("classic controller");
                    if (FlightDebug.StallWeight > 0f)
                        s.AppendLine(string.Format(Inv, "STALL RECOVERY {0:0.00}", FlightDebug.StallWeight));
                    if (FlightDebug.OscPitchK < 1f || FlightDebug.OscRollK < 1f || FlightDebug.OscYawK < 1f)
                        s.AppendLine(string.Format(Inv, "oscillation guard  P x{0:0.00}  R x{1:0.00}  Y x{2:0.00}",
                            FlightDebug.OscPitchK, FlightDebug.OscRollK, FlightDebug.OscYawK));
                    s.AppendLine(string.Format(Inv, "out  P {0,6:0.00}  R {1,6:0.00}  Y {2,6:0.00}", FlightDebug.OutPitch, FlightDebug.OutRoll, FlightDebug.OutYaw));
                }
                s.AppendLine(string.Format(Inv, "game P {0,6:0.00}  R {1,6:0.00}  Y {2,6:0.00}", oFP, oFR, oFY));
                if (oFbwK > 0f)
                    s.Append(string.Format(Inv, "FBW wants {0,6:0.0} deg/s nose up   full pull = {1:0.0} deg/s", oFbwRate, oFbwK));
            }
            GUIContent c = new GUIContent(s.ToString());
            Vector2 size = style.CalcSize(c);
            GUI.color = Color.white;
            GUI.Box(new Rect(12f, Screen.height * 0.38f, size.x, size.y), c, style);
        }
    }

    [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.FilterInputs))]
    internal static class FilterInputsTelemetryPatch
    {
        private static void Postfix(Aircraft __instance)
        {
            if (!Plugin.On || !GameManager.IsLocalAircraft(__instance)) return;
            Telemetry.AfterFilter(__instance);
        }
    }
}

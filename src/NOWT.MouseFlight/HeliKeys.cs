using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Easy keys for the player's helicopters and tiltrotors: a held pitch or roll key leans the aircraft to an angle,
    /// letting go levels it and, when slow, stops it. Used wherever the player flies by hand: with mouse aim off, and
    /// while a key overrides mouse aim. Yaw, throttle and tilt stay the game's own. A tiltrotor hands over to the
    /// game's normal controls as its rotors swing forward; auto-hover and the ground are left alone.
    /// Only ever called from the player's own pilot state, so the AI's flying is untouched. The maths are in <see cref="HeliKeysMath"/>.
    /// </summary>
    internal static class HeliKeys
    {
        /// <summary>What the easy keys need to know about one aircraft; null for aircraft they don't fly.</summary>
        private class Rotorcraft
        {
            public IWingAngleGauge Tilt;
            /// <summary>Pitch and roll rate (deg/s) that full stick asks the fly-by-wire for.</summary>
            public float PitchRate = 40f, RollRate = 68f;
            /// <summary>Damping on the turning rate. The fly-by-wire already holds the rate it is asked for, so little is needed.</summary>
            public float Damping = 0.25f;
            /// <summary>Most (deg/s) a held pitch key turns the nose in forward flight.</summary>
            public float FastPitchRate = float.MaxValue;
        }

        private static readonly Dictionary<Aircraft, Rotorcraft> cache = new Dictionary<Aircraft, Rotorcraft>();

        private const float FadeIn = 0.5f, ShipCheckEvery = 3f, ShipRange = 500f;

        private static Aircraft last;
        private static float pitchTrim, bankTrim, airborne, nextShipCheck;
        private static Ship nearShip;

        /// <summary>
        /// The aircraft's tilt wing (rotors that swing forward), or null. Wings that sweep back or slide out use the
        /// same gauge, and must not count: their thrust never points down.
        /// </summary>
        internal static IWingAngleGauge TiltWing(Aircraft ac)
        {
            foreach (IWingAngleGauge w in ac.GetComponentsInChildren<IWingAngleGauge>(true))
                if (w is TiltWingController || !(w is SwingWingController) && TiltrotorMath.IsTilt(w.GetUpperAngleLimit())) return w;
            return null;
        }

        private static Rotorcraft Get(Aircraft ac)
        {
            if (cache.TryGetValue(ac, out Rotorcraft r)) return r;
            if (cache.Count > 64) cache.Clear();
            IWingAngleGauge tilt = TiltWing(ac);
            var helo = ac.GetControlsFilter() as HeloControlsFilter;
            bool ownPhysics = Helicopters.HasOwnPhysics(ac);
            if (helo != null || tilt != null || ownPhysics)
            {
                r = new Rotorcraft { Tilt = tilt };
                if (ownPhysics)
                {
                    DirectRotor(r);
                    r.FastPitchRate = 40f; // the Ka-50's two rotors can strike each other in a hard push and pull
                }
                else if (helo != null) ReadRates(helo, r);
                Plugin.Log.LogInfo($"Easy helicopter keys: {ac.definition?.name} ({(tilt != null ? "tiltrotor" : "helicopter")}), " +
                                   $"full stick {r.PitchRate:0} deg/s pitch, {r.RollRate:0} deg/s roll.");
            }
            cache[ac] = r;
            return r;
        }

        /// <summary>No fly-by-wire, the stick tips the rotor directly: about the gains mouse aim flies helicopters with.</summary>
        private static void DirectRotor(Rotorcraft r)
        {
            r.PitchRate = r.RollRate = 80f;
            r.Damping = 1.5f;
        }

        private static void ReadRates(HeloControlsFilter helo, Rotorcraft r)
        {
            try
            {
                object fbw = AccessTools.Field(typeof(HeloControlsFilter), "heloFlyByWire").GetValue(helo);
                if (!(bool)AccessTools.Field(fbw.GetType(), "Enabled").GetValue(fbw))
                {
                    DirectRotor(r);
                    return;
                }
                var max = (Vector3)AccessTools.Field(fbw.GetType(), "maxAngularVel").GetValue(fbw);
                if (max.x > 0f) r.PitchRate = max.x * Mathf.Rad2Deg;
                if (max.z > 0f) r.RollRate = max.z * Mathf.Rad2Deg;
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Easy helicopter keys: couldn't read the fly-by-wire's rates ({e.Message}); using defaults."); }
        }

        /// <summary>
        /// Turns the player's pitch and roll (game signs: pitch + = nose down, roll + = right) into the stick that flies
        /// the easy keys. Leaves them as they are for other aircraft, on the ground, in auto-hover, or switched off.
        /// Call once per physics tick while the player flies by hand.
        /// </summary>
        public static void Apply(Aircraft ac, bool onGround, ref float pitch, ref float roll)
        {
            try { Fly(ac, onGround, ref pitch, ref roll); }
            catch (Exception e)
            {
                // A modded aircraft's part misbehaving mustn't take the controls away.
                cache[ac] = null;
                Plugin.Log.LogWarning($"Easy helicopter keys turned off for this aircraft: {e}");
            }
        }

        private static void Fly(Aircraft ac, bool onGround, ref float pitch, ref float roll)
        {
            var cfg = Plugin.Cfg;
            if (ac != last) { last = ac; pitchTrim = bankTrim = airborne = nextShipCheck = 0f; nearShip = null; }
            Rotorcraft craft = cfg.HeliKeysOn.Value ? Get(ac) : null;
            if (craft == null) return;

            float dt = Time.fixedDeltaTime;
            if (onGround || ac.IsAutoHoverEnabled()) { airborne = pitchTrim = bankTrim = 0f; return; }
            airborne = Mathf.Min(1f, airborne + dt / FadeIn); // take over gently after lift-off
            float weight = airborne;
            if (craft.Tilt != null)
                weight *= HeliKeysMath.RotorShare(HeliKeysMath.TiltThrustDown(craft.Tilt.GetWingAngle(), craft.Tilt.GetUpperAngleLimit()));
            if (weight <= 0f) return;

            Transform t = ac.cockpit.transform;
            Vector3 fwd = t.forward;
            Vector3 flat = Vector3.ProjectOnPlane(fwd, Vector3.up);
            if (flat.sqrMagnitude < 0.01f) return; // nose straight up or down: no heading to work with
            flat.Normalize();
            float nose = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
            float bank = -TargetCalc.GetAngleOnAxis(t.up, Vector3.up, -fwd); // + = banked right
            Vector3 w = t.InverseTransformDirection(ac.rb.angularVelocity) * Mathf.Rad2Deg;

            // Drift is measured against a ship close by, so the hover holds over a moving deck.
            Vector3 vel = ac.rb.velocity - DeckVelocity(ac);
            float forward = Vector3.Dot(vel, flat), side = Vector3.Dot(vel, Vector3.Cross(Vector3.up, flat));
            float cruise = HeliKeysMath.Cruise(forward);

            float noseKey = -pitch, rollKey = roll;
            float noseRest = 0f, bankRest = 0f;
            if (cfg.HeliKeysStop.Value)
            {
                if (cruise <= 0f && Mathf.Abs(noseKey) < HeliKeysMath.Released) pitchTrim = HeliKeysMath.Trim(pitchTrim, forward, dt);
                if (cruise <= 0f && Mathf.Abs(rollKey) < HeliKeysMath.Released) bankTrim = HeliKeysMath.Trim(bankTrim, -side, dt);
                noseRest = HeliKeysMath.StopLean(forward, pitchTrim);
                bankRest = HeliKeysMath.StopLean(-side, bankTrim);
            }

            float response = cfg.HeliKeysResponse.Value;
            float noseRate = HeliKeysMath.PitchRate(noseKey, nose, noseRest, cruise, cfg.HeliKeysPitch.Value, cfg.HeliKeysPitchFast.Value, response, Mathf.Min(craft.PitchRate, craft.FastPitchRate));
            float bankRate = HeliKeysMath.RollRate(rollKey, bank, bankRest, cruise, cfg.HeliKeysBank.Value, cfg.HeliKeysBankFast.Value, response);
            pitch = Mathf.Lerp(pitch, -HeliKeysMath.Stick(noseRate, -w.x, craft.PitchRate, craft.Damping), weight);
            roll = Mathf.Lerp(roll, HeliKeysMath.Stick(bankRate, -w.z, craft.RollRate, craft.Damping), weight);
        }

        /// <summary>Velocity (level part) of a friendly ship within 500 m, like the game's auto-hover; zero without one.</summary>
        private static Vector3 DeckVelocity(Aircraft ac)
        {
            if (Time.timeSinceLevelLoad >= nextShipCheck || nextShipCheck > Time.timeSinceLevelLoad + ShipCheckEvery)
            {
                nextShipCheck = Time.timeSinceLevelLoad + ShipCheckEvery;
                nearShip = ac.NetworkHQ != null && ac.NetworkHQ.TryGetNearestShip(ac.GlobalPosition(), out Ship ship, out float squareDistance)
                           && squareDistance < ShipRange * ShipRange ? ship : null;
            }
            if (nearShip == null || nearShip.rb == null) return Vector3.zero;
            Vector3 v = nearShip.rb.velocity;
            v.y = 0f;
            return v;
        }
    }
}

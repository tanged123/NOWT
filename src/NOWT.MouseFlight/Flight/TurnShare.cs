using System;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// How mouse aim shares a turn between turning flat (rudder, tail rotor) and banking. Pure maths, no Unity, so it
    /// can be unit tested.
    ///
    /// The player's "Roll Amount" goes from 1 (bank for everything, as mouse aim did before the setting existed) to 0
    /// (turn flat wherever the aircraft can). Two different limits apply:
    ///  - A plane's rudder only points the nose a few degrees off its path, and the path itself hardly turns without
    ///    bank. So a small sideways correction goes to the rudder first, and the bank follows slowly with whatever is
    ///    left. Big turns still roll and pull.
    ///  - A helicopter turns on its rotor mast at any angle while slow. With speed the airflow holds its nose on the
    ///    flight path (the game's own fly-by-wire does so from 40 m/s, fully at 60), so there it has to bank.
    ///
    /// Angles in degrees, + = right; rates in deg/s; speeds in m/s.
    /// </summary>
    internal static class TurnShare
    {
        /// <summary>Widest angle to the side that is the rudder's job first, at Roll Amount 0.</summary>
        public const float MaxRudderZone = 6f;
        /// <summary>How much wider the near-the-nose zone gets, at Roll Amount 0.</summary>
        public const float MaxZoneScale = 2f;
        /// <summary>How slowly (s) the bank follows an error inside the rudder zone.</summary>
        public const float FollowTime = 1f;
        /// <summary>Share of the sideslip that also asks for bank, so the flight path catches up with the nose.</summary>
        public const float SlipShare = 0.5f;
        /// <summary>Yaw tightness (the game's fly-by-wire setting) flat aim brings every plane up to; stock jets have 1.</summary>
        public const float WantedTightness = 3f;
        /// <summary>Held rudder: how fast it builds (deg/s of yaw command per degree-second) and its most (deg/s).</summary>
        public const float HoldGain = 1f, MaxHold = 20f;
        /// <summary>How much later a helicopter starts to bank, and banks fully, at Roll Amount 0.</summary>
        public const float MaxBankStartScale = 3f, MaxBankFullScale = 2.2f;
        /// <summary>How much harder a helicopter uses its pedals when they do the turning.</summary>
        public const float PedalBoost = 1.6f;

        /// <summary>
        /// How far flat turning is switched in: 0 at Roll Amount 1, so that is exactly the old behaviour, and full from
        /// 0.5 down. For what is either wanted or not, such as a stronger rudder; the angles use the amount itself.
        /// </summary>
        public static float Flat(float rollAmount) => HeliKeysMath.Clamp(2f * (1f - rollAmount), 0f, 1f);

        // --- Planes ---

        /// <summary>Error to the side that the rudder gets to fix before the wings join in.</summary>
        public static float RudderZone(float rollAmount) => MaxRudderZone * HeliKeysMath.Clamp(1f - rollAmount, 0f, 1f);

        /// <summary>Factor on the angles at which a plane goes from pointing its nose to rolling and pulling.</summary>
        public static float ZoneScale(float rollAmount) => HeliKeysMath.Lerp(MaxZoneScale, 1f, rollAmount);

        /// <summary>
        /// The error the bank answers to. Outside the rudder zone it counts at once; inside, only what stays there does,
        /// through <paramref name="follow"/> (kept by the caller, 0 to start). sideslip: + = moving right of the nose.
        /// </summary>
        public static float BankError(float sideError, float sideslip, float zone, ref float follow, float dt)
        {
            if (zone <= 0f) { follow = 0f; return sideError; }
            float inside = HeliKeysMath.Clamp(sideError - SlipShare * sideslip, -zone, zone);
            follow += (inside - follow) * (1f - (float)Math.Exp(-dt / FollowTime));
            float outside = sideError - HeliKeysMath.Clamp(sideError, -zone, zone);
            return outside + follow;
        }

        /// <summary>
        /// Yaw command for a wanted yaw rate, on a fly-by-wire that answers in proportion to its own yaw tightness.
        /// A loose one (tightness 1) barely moves the rudder for a small rate, so ask for more there; a tight one is
        /// left alone, because more would make it swing.
        /// </summary>
        public static float YawCommand(float wantRate, float rate, float tightness, float flat)
        {
            float k = HeliKeysMath.Clamp(WantedTightness / Math.Max(tightness, 0.1f), 1f, WantedTightness);
            return rate + (wantRate - rate) * HeliKeysMath.Lerp(1f, k, flat);
        }

        /// <summary>
        /// One step of the rudder held against the fin, which otherwise pulls the nose back before it reaches the mark.
        /// weight 1..0 = near the nose .. elsewhere; it leaks away where it has no use.
        /// </summary>
        public static float HoldRudder(float held, float yawError, float zone, float weight, float dt)
        {
            float w = weight * (1f - HeliKeysMath.InverseLerp(zone + 1f, 2f * zone + 2f, Math.Abs(yawError)));
            return w > 0f && zone > 0f
                ? HeliKeysMath.Clamp(held + HoldGain * yawError * w * dt, -MaxHold, MaxHold)
                : held * (float)Math.Exp(-3f * dt);
        }

        // --- Helicopters, and tiltrotors on their rotors ---

        /// <summary>How much of a turn is flown by banking, 0..1, from the "Bank Start Speed" and "Bank Full Speed" settings.</summary>
        public static float HeliBankShare(float forwardSpeed, float startSpeed, float fullSpeed, float rollAmount)
        {
            float start = startSpeed * HeliKeysMath.Lerp(MaxBankStartScale, 1f, rollAmount);
            float full = fullSpeed * HeliKeysMath.Lerp(MaxBankFullScale, 1f, rollAmount);
            return HeliKeysMath.InverseLerp(start, Math.Max(full, start + 0.1f), forwardSpeed);
        }

        /// <summary>
        /// Bank of a slow helicopter. It used to lean into every turn; flat, it only leans against sliding sideways, so
        /// after a turn on the mast its path swings round to where the nose points. sideSpeed: + = sliding right.
        /// </summary>
        public static float HeliSlowBank(float yawError, float sideSpeed, float flat)
            => HeliKeysMath.Lerp(HeliKeysMath.Clamp(yawError * 0.5f, -15f, 15f), HeliKeysMath.StopLean(-sideSpeed, 0f), flat);

        /// <summary>Factor on the pedals: more while they, and not the bank, do the turning.</summary>
        public static float HeliPedals(float bankShare, float flat) => HeliKeysMath.Lerp(1f, PedalBoost, flat * (1f - bankShare));
    }
}

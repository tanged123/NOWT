using System;

namespace NOWT
{
    /// <summary>
    /// How urgent an incoming missile is, for the minimap's missile warnings (game-free, unit tested).
    /// Seeker names are the game's Missile.GetSeekerType() strings; seeker modes its Missile.SeekerMode
    /// (activeLock 1, activeSearch 2, passive 3).
    /// </summary>
    internal static class MissileThreatMath
    {
        /// <summary>Under this many seconds to impact a missile is critical whatever its seeker.</summary>
        public const float CriticalSeconds = 5f;

        public enum SeekerMode { ActiveLock = 1, ActiveSearch = 2, Passive = 3 }

        /// <summary>Seconds to impact from distance and closing speed (m, m/s); infinity when not closing.</summary>
        public static float TimeToImpact(float distance, float closing) =>
            closing > 1f && distance >= 0f ? distance / closing : float.PositiveInfinity;

        /// <summary>
        /// Short tag for a seeker type, three letters at most so it fits beside a minimap icon:
        /// IR, ARH, SARH → SAR, ARAD → ARM, optical and INS/optical → OPT, laser → LSR, none → MSL.
        /// </summary>
        public static string ShortSeeker(string seeker)
        {
            switch ((seeker ?? "").Trim())
            {
                case "": return "MSL";
                case "SARH": return "SAR";
                case "ARAD": return "ARM";
                case "Optical":
                case "INS / Opt.": return "OPT";
                case "Laser": return "LSR";
                default:
                    string s = seeker.Trim().ToUpperInvariant();
                    return s.Length > 3 ? s.Substring(0, 3) : s;
            }
        }

        /// <summary>
        /// True when the missile is guiding on you by itself or about to hit: an active radar missile whose own
        /// seeker has gone active (searching or locked: it no longer needs the launcher), a semi-active one
        /// locked on (its launcher's radar is painting you), or anything under <see cref="CriticalSeconds"/>.
        /// </summary>
        public static bool Critical(string seeker, SeekerMode mode, float timeToImpact)
        {
            if (timeToImpact < CriticalSeconds) return true;
            switch ((seeker ?? "").Trim())
            {
                case "ARH": return mode == SeekerMode.ActiveLock || mode == SeekerMode.ActiveSearch;
                case "SARH": return mode == SeekerMode.ActiveLock;
                default: return false;
            }
        }

        /// <summary>How a missile finds you, which decides how you beat it.</summary>
        public enum Guidance
        {
            /// <summary>Radar (ARH, SARH): notch it, chaff and jam.</summary>
            Radar,
            /// <summary>Heat (IR): flares, and cut the throttle.</summary>
            Heat,
            /// <summary>Anything else (optical, laser, anti-radiation, unknown).</summary>
            Other
        }

        public static Guidance GuidanceOf(string seeker)
        {
            switch ((seeker ?? "").Trim())
            {
                case "ARH":
                case "SARH": return Guidance.Radar;
                case "IR": return Guidance.Heat;
                default: return Guidance.Other;
            }
        }

        /// <summary>The sort of missile in a word: IR (flares), RDR (notch and jam), or the seeker's own short tag.</summary>
        public static string KindTag(string seeker)
        {
            switch (GuidanceOf(seeker))
            {
                case Guidance.Heat: return "IR";
                case Guidance.Radar: return "RDR";
                default: return ShortSeeker(seeker);
            }
        }

        /// <summary>
        /// True while a radar missile's radar looks for you and gets no usable return: jammed, notched, hidden, or
        /// not yet found you. The missile still flies at your last known place and can lock again.
        /// </summary>
        public static bool NoLock(string seeker, SeekerMode mode) =>
            GuidanceOf(seeker) == Guidance.Radar && mode == SeekerMode.ActiveSearch;

        /// <summary>HUD words for a radar missile with no lock, and for one that gave up on you.</summary>
        public const string NoLockText = "NO LOCK", LostText = "LOST YOU";

        /// <summary>"ARH 7" (seeker and whole seconds to impact), or just the seeker when not closing.</summary>
        public static string Label(string seeker, float timeToImpact)
        {
            string tag = ShortSeeker(seeker);
            if (float.IsInfinity(timeToImpact) || float.IsNaN(timeToImpact)) return tag;
            return tag + " " + Math.Max(0, (int)Math.Round(timeToImpact));
        }
    }
}

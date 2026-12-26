using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// Which countermeasure answers which missile (game-free, unit tested): flares fool heat seekers, ECM and
    /// chaff fool radar ones. Nothing on board fools the rest (optical, laser, anti-radiation).
    /// Seeker names are the game's Missile.GetSeekerType() strings; a countermeasure lists the ones it answers.
    /// </summary>
    internal static class CountermeasureAdvice
    {
        [Flags]
        public enum Kind { None = 0, Flares = 1, Ecm = 2 }

        /// <summary>
        /// A second missile of the other sort counts only within this distance (m): the range at which the game's
        /// own missile warning sees a missile by itself. Further out, the nearest missile comes first.
        /// </summary>
        public const float CloseBy = 5000f;

        /// <summary>What answers a missile with this seeker.</summary>
        public static Kind Against(string seeker)
        {
            switch (MissileThreatMath.GuidanceOf(seeker))
            {
                case MissileThreatMath.Guidance.Heat: return Kind.Flares;
                case MissileThreatMath.Guidance.Radar: return Kind.Ecm;
                default: return Kind.None;
            }
        }

        /// <summary>What a countermeasure is, from the seekers it says it answers (None: decoys and the like).</summary>
        public static Kind Of(IEnumerable<string> threatTypes)
        {
            Kind kind = Kind.None;
            if (threatTypes != null)
                foreach (string seeker in threatTypes) kind |= Against(seeker);
            return kind;
        }

        /// <summary>
        /// What to use now against the missiles coming in: what answers the nearest one that can be fooled, plus
        /// the other sort when such a missile is close by too.
        /// </summary>
        public static Kind Now(IReadOnlyList<(string seeker, float distance)> missiles)
        {
            float heat = float.PositiveInfinity, radar = float.PositiveInfinity;
            foreach (var (seeker, distance) in missiles)
            {
                Kind k = Against(seeker);
                if (k == Kind.Flares) heat = Math.Min(heat, distance);
                else if (k == Kind.Ecm) radar = Math.Min(radar, distance);
            }
            Kind now = Kind.None;
            if (!float.IsInfinity(heat) && (heat <= radar || heat <= CloseBy)) now |= Kind.Flares;
            if (!float.IsInfinity(radar) && (radar <= heat || radar <= CloseBy)) now |= Kind.Ecm;
            return now;
        }
    }
}

namespace NOWT
{
    /// <summary>
    /// Game-free pieces of the weapon engagement checks the range bar shows in the chase view (ChaseRanges in
    /// NOWT.UI). They follow the game's own 3D HUD weapon readouts, so the bar says the same thing in both views.
    /// </summary>
    internal static class EngagementMath
    {
        /// <summary>Seconds between max-range/NEZ recalculations, as the game (distances update every frame).</summary>
        public const float RecalcInterval = 1f;

        /// <summary>
        /// The arc a laser-guided weapon allows, in degrees: its own min alignment, narrowed at short range so the
        /// target has to sit near the nose (the game uses 0.002 degrees per metre of max(distance, min range)).
        /// </summary>
        public static float LaserArc(float minAlignment, float distance, float minRange)
        {
            float d = distance > minRange ? distance : minRange;
            float a = d * 0.002f;
            return minAlignment < a ? minAlignment : a;
        }

        /// <summary>
        /// What still blocks the shot once the range is fine, in the game's order (arc, speed, laser spot), or
        /// null when nothing does. Shown on the range bar's chip.
        /// </summary>
        public static string Blocker(bool inArc, bool fastEnough, bool lased)
        {
            if (!inArc) return "OUT OF ARC";
            if (!fastEnough) return "TOO SLOW";
            if (!lased) return "NOT LASED";
            return null;
        }
    }
}

using System;

namespace NOWT
{
    /// <summary>
    /// The aircraft's own radar jammer (the game's RadarJammer). Its strength is its rated strength times the share
    /// of power the capacitor gives it: full while the capacitor is over 70% of the aircraft's own capacity, then
    /// falling to nothing as it empties. The game fades the jammer's sound by the same share.
    /// </summary>
    internal static class JammerMath
    {
        /// <summary>The quietest a working jammer gets, as a share of its full volume.</summary>
        public const float QuietestShare = 0.6f;

        /// <summary>
        /// Volume of your own jammer. share: power it gets, 0..1. rated: the jammer's own volume. setting: the
        /// player's volume, 0..1. It still drops as the capacitor empties, but stays easy to hear until it is empty.
        /// </summary>
        public static float Volume(float share, float rated, float setting)
        {
            if (!(share > 0f)) return 0f;
            float s = Math.Min(share, 1f);
            return Clamp01(Clamp01(rated) * Clamp01(setting) * (QuietestShare + (1f - QuietestShare) * s));
        }

        /// <summary>The jammer's strength now for the HUD: "ECM 40%".</summary>
        public static string Tag(string name, float share) => name + " " + (int)Math.Round(Clamp01(share) * 100f) + "%";

        private static float Clamp01(float v) => v > 0f ? Math.Min(v, 1f) : 0f; // NaN counts as 0
    }
}

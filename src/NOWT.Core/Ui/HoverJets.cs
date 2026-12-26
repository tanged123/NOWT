using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// Modded jets whose own flight controls drive them like a car while the gear is out: they level themselves, and read
    /// the pitch and roll input as a forward and sideways speed. Mouse aim may only turn them then.
    /// Game-free, so it can be unit tested.
    /// </summary>
    internal static class HoverJets
    {
        /// <summary>Aircraft keys (the definition's jsonKey).</summary>
        private static readonly HashSet<string> Keys = new HashSet<string>
        {
            "PWMK1", // Project Wingman Mk.1: skids instead of wheels
        };

        public static bool Drives(string jsonKey, bool gearDeployed) => gearDeployed && jsonKey != null && Keys.Contains(jsonKey);
    }
}

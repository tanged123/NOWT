using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// The radar warning logic behind the missile radar's emitter symbols, kept free of Unity so it is tested.
    /// The ideas follow KaceyTronic RWR's threat-tier scope: each radar that sweeps you is labelled with what it
    /// is and placed on a ring by how dangerous it is right now, not by its range (bearing is always real).
    /// </summary>
    internal static class RwrMath
    {
        public enum Kind { Air, Ground, Ship }

        /// <summary>Aware: it sweeps you. Critical: it has you targeted or locked. Lethal: it guides a missile at you.</summary>
        public enum Tier { Aware, Critical, Lethal }

        public static Tier TierOf(bool targeted, bool locked, bool guiding) =>
            guiding ? Tier.Lethal : targeted || locked ? Tier.Critical : Tier.Aware;

        /// <summary>
        /// Where a tier sits, as a fraction of the scope's radius: Lethal on the inner ring, Critical on the middle
        /// one, Aware just inside the rim (the rings are at a third, two thirds and all of the radius).
        /// </summary>
        public static float TierRadius(Tier tier)
        {
            switch (tier)
            {
                case Tier.Lethal: return 1f / 3f;
                case Tier.Critical: return 2f / 3f;
                default: return 0.86f;
            }
        }

        // Ground radars by the game's unit key: what they are, in three letters or fewer.
        private static readonly Dictionary<string, string> GroundLabels = new Dictionary<string, string>
        {
            { "RadarSAM1", "SAM" },            // Boltstrike: a SAM with its own radar
            { "HLT-R", "RDR" },                // radar truck that cues SAMs
            { "Truck2-R", "RDR" },             // mobile radar
            { "MC260_RadarContainer", "RDR" }, // MC-260's air-droppable radar container
            { "radarStation1", "EW" },         // early-warning radar station
        };

        private const int MaxCodeLength = 6;

        /// <summary>
        /// The emitter's label: an aircraft's own type code ("FS-12") when it has a short one, else AIR; a ship
        /// SHP; a known ground radar its role (SAM, RDR, EW), else GND.
        /// </summary>
        public static string Designator(Kind kind, string code, string jsonKey)
        {
            switch (kind)
            {
                case Kind.Ship: return "SHP";
                case Kind.Air:
                    string c = code?.Trim();
                    return !string.IsNullOrEmpty(c) && c.Length <= MaxCodeLength ? c.ToUpperInvariant() : "AIR";
                default:
                    return jsonKey != null && GroundLabels.TryGetValue(jsonKey, out string g) ? g : "GND";
            }
        }

        /// <summary>HI or LO when the threat is more than <paramref name="band"/> metres above or below you, else "".</summary>
        public static string HiLo(float heightAboveYou, float band = 150f) =>
            heightAboveYou > band ? "HI" : heightAboveYou < -band ? "LO" : "";

        /// <summary>The two beam bearings (degrees, -180..180) for a threat at <paramref name="bearing"/>: 90 degrees either side.</summary>
        public static (float left, float right) BeamBearings(float bearing) => (Wrap(bearing - 90f), Wrap(bearing + 90f));

        /// <summary>An angle in degrees brought into -180..180.</summary>
        public static float Wrap(float deg)
        {
            float a = deg % 360f;
            if (a > 180f) a -= 360f;
            if (a <= -180f) a += 360f;
            return a;
        }
    }
}

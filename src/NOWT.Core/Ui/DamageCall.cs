namespace NOWT
{
    /// <summary>Whether a pilot who has just been hit can still say so and mean it: "I'm hit! Still flying."</summary>
    public static class DamageCall
    {
        /// <summary>
        /// Seconds from the hit to the line. A jet that is lost comes apart over the first few: fire spreads from the
        /// tanks and parts go one after another.
        /// </summary>
        public const float Wait = 2.5f;

        /// <summary>Half the share of lost parts at which the game's AI ejects (0.12, looked at every 5 s).</summary>
        public const float LostParts = 0.06f;

        /// <param name="pilotIn">Alive and in the seat, in an aircraft that isn't written off.</param>
        /// <param name="burning">A fuel tank is on fire: aces shot down are lost within seconds to half a minute of that.</param>
        /// <param name="lostParts">Share of the aircraft's parts that have come off.</param>
        /// <param name="noseToPath">Cosine between the nose and the way it moves; under 0 it flies backwards, and the AI ejects.</param>
        public static bool FliesOn(bool pilotIn, bool burning, float lostParts, float noseToPath) =>
            pilotIn && !burning && lostParts < LostParts && noseToPath > 0f;
    }
}

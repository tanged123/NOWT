namespace NOWT
{
    /// <summary>
    /// What makes the radio's voices equally loud: a share of each mod's own volume. Left alone they are far apart,
    /// because their recordings are, and so are their default volumes: the aces played some 12 dB louder than friendly
    /// chatter. Measured Dec 31 as the median loudness (ITU-R BS.1770, LUFS) of up to 250 recordings of each. All meet
    /// at the quietest, Overwatch's, played at full volume (game-free, unit tested).
    /// </summary>
    internal static class RadioLevels
    {
        /// <summary>Overwatch levels all its calls, ours included, to this.</summary>
        public const float OverwatchLoudness = -16.1f;
        public const float AcesLoudness = -11.0f, DirectorLoudness = -11.4f, WsoLoudness = -9.6f;

        /// <summary>The mods' own default volumes, at which their voices are to be equal.</summary>
        public const float OverwatchVolume = 0.8f, AcesVolume = 0.8f, DirectorVolume = 0.9f, WsoVolume = 1f;

        public static readonly float Overwatch = Level(OverwatchLoudness, OverwatchVolume);
        public static readonly float Aces = Level(AcesLoudness, AcesVolume);
        public static readonly float Director = Level(DirectorLoudness, DirectorVolume);
        public static readonly float Wso = Level(WsoLoudness, WsoVolume);

        /// <summary>The share of its own volume at which a voice is as loud as Overwatch's at full volume.</summary>
        internal static float Level(float loudness, float volume) =>
            (float)System.Math.Pow(10.0, (OverwatchLoudness - loudness) / 20.0) / volume;
    }
}

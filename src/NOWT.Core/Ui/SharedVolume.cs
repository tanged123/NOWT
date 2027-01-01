namespace NOWT
{
    /// <summary>
    /// A volume that another mod sets and NOWT plays a share of. It remembers the mod's own value, so the share can
    /// change at any time, and anything it didn't write itself is a new value of the mod's (game-free, unit tested).
    /// </summary>
    internal sealed class SharedVolume
    {
        private float own, written = float.NaN;

        /// <summary>The volume to play at.</summary>
        /// <param name="now">What it is set to at the moment.</param>
        /// <param name="share">0 is silent, 1 the mod's own volume.</param>
        public float Step(float now, float share)
        {
            if (now != written) own = now;
            written = own * share;
            return written;
        }

        /// <summary>What it reads after it was set, which can differ in the last digit.</summary>
        public void Written(float value) => written = value;
    }
}

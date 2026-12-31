namespace NOWT
{
    /// <summary>
    /// Whether a recording that was started is really playing. One that the sound system has lost (it does that to
    /// recordings read from files when it starts anew) starts without an error and never moves
    /// (game-free, unit tested).
    /// </summary>
    internal sealed class LineWatch
    {
        /// <summary>How long a line gets before it is judged (s).</summary>
        public const float Patience = 0.4f;

        /// <summary>Shorter recordings can be over before anyone looks (s).</summary>
        public const float Shortest = 1f;

        private float left; // until the line is judged; 0 with none to judge

        /// <summary>A line of this many seconds was started. A lost recording can say it has no length at all.</summary>
        public void Start(float length) => left = length >= Shortest || length <= 0f ? Patience : 0f;

        /// <summary>It was cut off on purpose.</summary>
        public void Stop() => left = 0f;

        /// <summary>Every frame. Null until the line has been judged; then once whether it was heard.</summary>
        /// <param name="moving">The recording has got past its beginning.</param>
        /// <param name="halted">The game holds all sound, so nothing moves.</param>
        public bool? Step(bool moving, bool halted, float seconds)
        {
            if (left <= 0f || halted) return null;
            if (moving)
            {
                left = 0f;
                return true;
            }
            left -= seconds < MostPerFrame ? seconds : MostPerFrame;
            if (left > 0f) return null;
            left = 0f;
            return false;
        }

        // A frame that hung says nothing about the sound: the line needs several frames to be found silent.
        private const float MostPerFrame = 0.1f;
    }
}

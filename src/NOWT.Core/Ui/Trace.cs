using System;

namespace NOWT
{
    /// <summary>
    /// The last readings of one figure, for a small graph of how it changed. Holds a fixed number of them, the oldest
    /// fall out. No game or Unity types.
    /// </summary>
    internal sealed class Trace
    {
        private readonly float[] values;
        private readonly float leastSpan;
        private readonly bool fromZero;
        private int next;

        /// <param name="room">How many readings it holds.</param>
        /// <param name="leastSpan">The graph covers at least this much, so a small wobble doesn't look like a big change.</param>
        /// <param name="fromZero">The graph's bottom is always zero.</param>
        public Trace(int room, float leastSpan, bool fromZero = false)
        {
            values = new float[Math.Max(2, room)];
            this.leastSpan = leastSpan;
            this.fromZero = fromZero;
        }

        public int Count { get; private set; }
        public int Room => values.Length;

        public void Clear() { Count = 0; next = 0; }

        public void Add(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return;
            values[next] = value;
            next = (next + 1) % values.Length;
            Count = Math.Min(Count + 1, values.Length);
        }

        /// <summary>
        /// The readings as heights on the graph, 0 (bottom) to 1 (top), the oldest first. Returns how many there are.
        /// into must have <see cref="Room"/> places.
        /// </summary>
        public int Heights(float[] into)
        {
            if (Count == 0) return 0;
            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < Count; i++)
            {
                float v = into[i] = values[(next - Count + i + values.Length) % values.Length];
                low = Math.Min(low, v);
                high = Math.Max(high, v);
            }
            if (fromZero) { low = Math.Min(0f, low); high = Math.Max(high, low + leastSpan); }
            else if (high - low < leastSpan)
            {
                float middle = (low + high) / 2f;
                low = middle - leastSpan / 2f;
                high = middle + leastSpan / 2f;
            }
            float span = Math.Max(high - low, 1e-6f);
            for (int i = 0; i < Count; i++) into[i] = (into[i] - low) / span;
            return Count;
        }
    }
}

using System;
using System.Globalization;

namespace NOWT
{
    /// <summary>What a part of the HUD costs, gathered over many frames for one line in the log. No game or Unity types.</summary>
    internal sealed class FrameCost
    {
        private double sum, worst;

        public int Frames { get; private set; }

        public void Clear() { sum = worst = 0; Frames = 0; }

        public void Add(double ms)
        {
            Frames++;
            sum += ms;
            worst = Math.Max(worst, ms);
        }

        /// <summary>"0.021 ms a frame on average, 1.3 ms at worst, over 5400 frames".</summary>
        public string Summary() => string.Format(CultureInfo.InvariantCulture, "{0:F3} ms a frame on average, {1:F1} ms at worst, over {2} frames",
            Frames > 0 ? sum / Frames : 0, worst, Frames);
    }
}

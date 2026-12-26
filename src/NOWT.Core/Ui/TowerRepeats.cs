using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// Decides whether the tower may say something by itself (no Unity types, so it is unit tested). It may not say the same
    /// thing twice in a row, however long ago that was, nor anything it already said in the last <see cref="Window"/> seconds,
    /// so two calls taking turns stop too. Another aircraft, or an urgent call (a wave-off), starts over: what follows is news.
    /// </summary>
    internal sealed class TowerRepeats
    {
        public const float Window = 60f;

        private readonly Dictionary<string, float> said = new Dictionary<string, float>();
        private string last;
        private int aircraft;

        public bool Allow(int aircraft, string text, float now, bool urgent)
        {
            if (urgent || string.IsNullOrEmpty(text) || aircraft != this.aircraft) return true;
            if (text == last) return false;
            // A time ahead of now is from before a mission restart.
            return !said.TryGetValue(text, out float at) || now < at || now - at >= Window;
        }

        /// <summary>Call when the line really went out.</summary>
        public void Said(int aircraft, string text, float now, bool urgent)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (urgent || aircraft != this.aircraft) said.Clear();
            this.aircraft = aircraft;
            said[text] = now;
            last = text;
        }
    }
}

using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// A random choice that stands for a few seconds, so asking again for the same thing gives the same answer
    /// (game-free, unit tested).
    /// </summary>
    internal sealed class RecentPicks<T> where T : class
    {
        /// <summary>How long a choice stands (s): a radio line waits at most this long between being timed and played.</summary>
        public const float Seconds = 10f;

        private readonly Dictionary<string, (T choice, float at)> made = new Dictionary<string, (T choice, float at)>();

        /// <summary>The choice made for this key a moment ago if it is still <paramref name="valid"/>, else a new one.</summary>
        public T Get(string key, float now, Func<T> choose, Func<T, bool> valid)
        {
            if (made.TryGetValue(key, out var last) && now - last.at <= Seconds && valid(last.choice)) return last.choice;
            T choice = choose();
            made[key] = (choice, now);
            return choice;
        }
    }
}

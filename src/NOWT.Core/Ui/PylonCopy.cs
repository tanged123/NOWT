using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>Which weapon a station gets when another station's weapon is dropped on it (hangar step 2). No game or Unity types.</summary>
    internal static class PylonCopy
    {
        /// <summary>
        /// The option with the very same mount, else the same weapon with the nearest number of rounds, the smaller number
        /// when two are as near. -1 when the station can't carry that weapon.
        /// </summary>
        /// <param name="options">What the station offers; null for Empty.</param>
        /// <param name="sameWeapon">True for two mounts of one weapon in different numbers.</param>
        public static int Best<T>(T dragged, IReadOnlyList<T> options, Func<T, T, bool> sameWeapon, Func<T, int> rounds) where T : class
        {
            if (dragged == null) return -1;
            int best = -1, want = rounds(dragged);
            for (int i = 0; i < options.Count; i++)
            {
                T o = options[i];
                if (o == null) continue;
                if (ReferenceEquals(o, dragged)) return i;
                if (!sameWeapon(o, dragged)) continue;
                if (best < 0) { best = i; continue; }
                int off = Math.Abs(rounds(o) - want), bestOff = Math.Abs(rounds(options[best]) - want);
                if (off < bestOff || (off == bestOff && rounds(o) < rounds(options[best]))) best = i;
            }
            return best;
        }
    }
}

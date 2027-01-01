using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// The game's rules for which weapons go together on an aircraft: every hardpoint set has a list of what fits it, and a
    /// set can name others that must be empty for it to carry anything. No game or Unity types.
    /// </summary>
    internal static class FittingRules
    {
        /// <summary>The set whose weapon keeps this one from carrying any, or -1.</summary>
        /// <param name="needsEmpty">Per set: the sets that must be empty for it; may be null.</param>
        public static int BlockedBy<T>(int set, IReadOnlyList<T> fitted, Func<int, IReadOnlyList<byte>> needsEmpty) where T : class
        {
            IReadOnlyList<byte> others = needsEmpty(set);
            if (others != null)
                foreach (byte other in others)
                    if (other < fitted.Count && fitted[other] != null) return other;
            return -1;
        }

        /// <summary>
        /// A loadout that keeps to the rules, one weapon per set and null for none: a set drops a weapon that doesn't fit
        /// it, or that a weapon on another set rules out.
        /// </summary>
        /// <param name="first">The set that was changed last: its weapon stays and the others give way. -1 for none.</param>
        public static T[] Settle<T>(IReadOnlyList<T> want, int sets, Func<int, T, bool> fits, Func<int, IReadOnlyList<byte>> needsEmpty, int first = -1) where T : class
        {
            var now = new T[sets];
            for (int i = 0; i < sets && i < want.Count; i++)
                if (want[i] != null && fits(i, want[i])) now[i] = want[i];
            for (int i = 0; i < sets; i++)
                if (i != first && now[i] != null && BlockedBy(i, now, needsEmpty) >= 0) now[i] = null;
            return now;
        }

        /// <summary>
        /// Of a loadout, only what belongs to the aircraft's own shape, such as a radome or a laser turret: a part of that
        /// kind on a set that offers nothing else.
        /// </summary>
        public static T[] OwnParts<T>(IReadOnlyList<T> loadout, int sets, Func<T, bool> isPart, Func<int, int> choices) where T : class
        {
            var parts = new T[sets];
            for (int i = 0; i < sets && i < loadout.Count; i++)
                if (loadout[i] != null && isPart(loadout[i]) && choices(i) == 1) parts[i] = loadout[i];
            return parts;
        }
    }
}

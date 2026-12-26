using System.Collections.Generic;

namespace NOWT.Tweaks
{
    /// <summary>
    /// The game-free decisions behind the defensive target key (unit tested in tests/NOWT.Tests):
    /// which incoming missile to select, which weapon to shoot it down with, and when two presses of the lock button count as a double tap.
    /// </summary>
    internal static class DefensiveTargetMath
    {
        /// <summary>
        /// The incoming missile to select: the nearest one that none of your own missiles is flying at yet.
        /// Once every incoming missile has one of yours on it, the nearest one again (to send a second).
        /// So pressing the key after each shot walks out from the nearest threat to the next.
        /// -1 if there is nothing to pick.
        /// </summary>
        /// <param name="distances">Per incoming missile: its distance from you.</param>
        /// <param name="engaged">Per incoming missile: true if one of your missiles is already flying at it.</param>
        public static int Pick(IList<float> distances, IList<bool> engaged)
        {
            int nearest = -1, nearestFree = -1;
            for (int i = 0; i < distances.Count; i++)
            {
                if (nearest < 0 || distances[i] < distances[nearest]) nearest = i;
                if (!engaged[i] && (nearestFree < 0 || distances[i] < distances[nearestFree])) nearestFree = i;
            }
            return nearestFree >= 0 ? nearestFree : nearest;
        }

        /// <summary>What the counter-weapon choice needs to know about one weapon station.</summary>
        public struct CounterOption
        {
            /// <summary>A missile the lock rules treat as air-to-air or leave alone (never a ground-attack one).</summary>
            public bool AirMissile;
            /// <summary>Its seeker is infrared (a heat seeker).</summary>
            public bool Infrared;
            /// <summary>The game's rating of it against missiles, 0 to 1.</summary>
            public float AntiMissile;
            /// <summary>The game's rating of it against aircraft, 0 to 1.</summary>
            public float AntiAir;
            /// <summary>Its longest range in metres (the game's target requirements; 0 = not set).</summary>
            public float MaxRange;
            /// <summary>Rounds left.</summary>
            public int Ammo;
        }

        /// <summary>Longest range (m) that still counts as a short range missile for shooting down missiles.</summary>
        public const float ShortRange = 15000f;

        /// <summary>
        /// How well a weapon suits shooting down an incoming missile; 0 = not at all. Tiers, best first:
        /// short range heat seekers that can hit air or missiles, then other short range missiles rated against
        /// missiles. Long range missiles, guns, bombs, ground-attack and empty stations score 0. Within a tier the
        /// higher anti-missile rating wins, then the shorter range (quicker off the rail, harder to decoy at close range).
        /// </summary>
        public static float CounterScore(CounterOption w)
        {
            if (!w.AirMissile || w.Ammo <= 0) return 0f;
            bool shortRange = w.MaxRange <= ShortRange;
            if (!shortRange) return 0f;
            float tier;
            if (w.Infrared && (w.AntiMissile > 0f || w.AntiAir > 0f)) tier = 2f;
            else if (w.AntiMissile > 0f) tier = 1f;
            else return 0f;
            // AntiMissile in 0..1 dominates; range adds a tie-break below 0.001.
            float range = w.MaxRange > 0f ? w.MaxRange : ShortRange;
            return tier + w.AntiMissile * 0.5f + (1f - range / ShortRange) * 0.001f;
        }

        /// <summary>
        /// The station to switch to for shooting down a missile: the best <see cref="CounterScore"/>. The current
        /// station is kept when it scores as well as the best, and when nothing scores above 0.
        /// </summary>
        public static int PickCounterWeapon(IList<CounterOption> stations, int current)
        {
            int best = -1;
            float bestScore = 0f;
            for (int i = 0; i < stations.Count; i++)
            {
                float score = CounterScore(stations[i]);
                if (score > bestScore) { best = i; bestScore = score; }
            }
            if (best < 0) return current;
            if (current >= 0 && current < stations.Count && CounterScore(stations[current]) >= bestScore) return current;
            return best;
        }

        /// <summary>
        /// Tells a double tap from single presses. A press within <c>window</c> seconds of the one before
        /// is a double tap; the press after a double tap starts over, so a triple tap is one double tap.
        /// </summary>
        public sealed class DoubleTap
        {
            private float? last;

            /// <summary>Record a press at <paramref name="now"/> (seconds). True if it completes a double tap.</summary>
            public bool Press(float now, float window)
            {
                if (last.HasValue && now - last.Value <= window)
                {
                    last = null;
                    return true;
                }
                last = now;
                return false;
            }

            /// <summary>Forget the last press (for example when you respawn).</summary>
            public void Reset() => last = null;
        }
    }
}

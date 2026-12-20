using System.Collections.Generic;

namespace NOWT.Tweaks
{
    /// <summary>
    /// The game-free decisions behind the defensive target key (unit tested in tests/NOWT.Tests):
    /// which incoming missile to select, and when two presses of the lock button count as a double tap.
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

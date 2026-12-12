using System.Collections.Generic;

namespace NOWT.LockOverhaul
{
    /// <summary>
    /// The game-free decisions behind multi-target locks (unit tested in tests/NOWT.Tests):
    /// which finished lock the next missile goes to, and how the game's target list has to change so that one
    /// missile flies at exactly that target.
    /// </summary>
    internal static class MultiLock
    {
        /// <summary>How the target list is changed for one launch.</summary>
        internal enum Send
        {
            /// <summary>The list already holds only the target: launch as it is.</summary>
            AsIs,
            /// <summary>
            /// The target is one of several selected: for the launch frame the list holds only the target, then the
            /// whole selection is put back unchanged, so the other locks stay for the next missiles.
            /// </summary>
            Temporary,
            /// <summary>The target isn't selected (a heat lock found by the nose): it becomes the selection.</summary>
            Replace,
        }

        public static Send HowToSend<T>(IList<T> selection, T target) where T : class
        {
            if (selection.Count == 1 && selection[0] == target) return Send.AsIs;
            return selection.Contains(target) ? Send.Temporary : Send.Replace;
        }

        /// <summary>
        /// The lock the next missile goes to: of the finished locks, the one that has waited longest since a missile
        /// was sent at it (never beats any time; ties go to the lock started first). Each press then sends one
        /// missile at each locked target in turn before any target gets a second one.
        /// -1 if no lock is finished.
        /// </summary>
        /// <param name="locked">Per lock, in the order the locks were started: true if it is finished.</param>
        /// <param name="lastShotAt">Per lock: when a missile was last sent at it, or null for never.</param>
        public static int NextShot(IList<bool> locked, IList<float?> lastShotAt)
        {
            int best = -1;
            for (int i = 0; i < locked.Count; i++)
            {
                if (!locked[i]) continue;
                if (best < 0) { best = i; continue; }
                float? a = lastShotAt[i], b = lastShotAt[best];
                if (a == null ? b != null : b != null && a.Value < b.Value) best = i;
            }
            return best;
        }
    }
}

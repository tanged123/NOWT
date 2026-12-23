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
            /// <summary>The list already holds exactly the launch's targets: launch as it is.</summary>
            AsIs,
            /// <summary>
            /// For the launch frame the list holds only the launch's targets, then the whole selection is put back
            /// unchanged, so the other locks stay for the next missiles.
            /// </summary>
            Temporary,
            /// <summary>
            /// A target isn't selected (a heat lock found by the nose) and "Select Target On Fire" is on: the targets
            /// become the selection.
            /// </summary>
            Replace,
        }

        /// <summary>
        /// How to change the selection so one press launches at exactly <paramref name="targets"/>. With
        /// <paramref name="selectOnFire"/>, targets that weren't selected become the selection.
        /// </summary>
        public static Send HowToSend<T>(IList<T> selection, IList<T> targets, bool selectOnFire) where T : class
        {
            foreach (T t in targets) if (!selection.Contains(t)) return selectOnFire ? Send.Replace : Send.Temporary;
            if (selection.Count != targets.Count) return Send.Temporary;
            foreach (T s in selection) if (!targets.Contains(s)) return Send.Temporary;
            return Send.AsIs;
        }

        public static Send HowToSend<T>(IList<T> selection, T target, bool selectOnFire) where T : class =>
            HowToSend(selection, new[] { target }, selectOnFire);

        /// <summary>
        /// The targets one press of Fire launches at. With <paramref name="salvo"/>, every finished lock, in the
        /// order the locks were started (the game fires one missile at each target in the list, like its own
        /// multi-target salvo). Without it, only the one <see cref="NextShot"/> picks. Empty if no lock is finished.
        /// </summary>
        public static List<int> ShotsForPress(IList<bool> locked, IList<float?> lastShotAt, bool salvo)
        {
            var shots = new List<int>();
            if (salvo)
            {
                for (int i = 0; i < locked.Count; i++) if (locked[i]) shots.Add(i);
                return shots;
            }
            int next = NextShot(locked, lastShotAt);
            if (next >= 0) shots.Add(next);
            return shots;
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

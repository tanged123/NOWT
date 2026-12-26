using System.Collections.Generic;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Missiles that gave up on you in the last few seconds and still fly. The game takes a missile off its warning
    /// list the moment its target is no longer you, so without this the HUD would just go quiet. Such a missile flies
    /// on to where it expects you and its fuse still works, so it can still hit if you don't turn away.
    /// </summary>
    internal sealed class LostMissiles
    {
        private const float KeepSeconds = 3f;

        private readonly Dictionary<Missile, float> lostAt = new Dictionary<Missile, float>();
        private readonly List<Missile> done = new List<Missile>();
        private MissileWarning source;
        private Aircraft own;

        public IEnumerable<Missile> All => lostAt.Keys;

        /// <summary>Once a frame, before the HUD pieces that show them.</summary>
        public void Update(Aircraft ac)
        {
            MissileWarning mw = ac.GetMissileWarningSystem();
            if (mw != source || ac != own)
            {
                if (source != null) source.offMissileWarning -= OnGone;
                lostAt.Clear();
                source = mw;
                own = ac;
                if (source != null) source.offMissileWarning += OnGone;
            }
            if (lostAt.Count == 0) return;
            done.Clear();
            foreach (var kv in lostAt)
                if (kv.Key == null || !GaveUp(kv.Key) || Time.time - kv.Value > KeepSeconds) done.Add(kv.Key);
            foreach (Missile m in done) lostAt.Remove(m);
        }

        private void OnGone(MissileWarning.OffMissileWarning e)
        {
            if (e.missile != null && GaveUp(e.missile)) lostAt[e.missile] = Time.time;
        }

        /// <summary>Still flying, but not at you (one that hit or was shot down is disabled).</summary>
        private bool GaveUp(Missile m) => own != null && !m.disabled && m.targetID != own.persistentID;
    }
}

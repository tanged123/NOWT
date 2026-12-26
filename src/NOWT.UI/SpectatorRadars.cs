using System.Collections.Generic;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The radar warning receiver of the aircraft the spectator watches: which radars sweep it, from where, and how
    /// dangerous each is, by the same rules and labels as your own (<see cref="MissileRadar"/>, <see cref="RwrMath"/>).
    /// The game raises its warning event on every aircraft anyway, so this only listens; it never searches for radars.
    /// Anything but an aircraft has no receiver and shows none.
    /// </summary>
    internal sealed class SpectatorRadars
    {
        private const float Life = 4f; // seconds a sweep stays on the ring, as on your own receiver
        private const float Near = 150f; // metres: a missile's guide is its launcher's place when last known

        internal struct Mark
        {
            public string Label;
            public float Bearing; // from the nose, clockwise
            public RwrMath.Tier Tier;
            public bool Detected;
            public float Age; // 0 just swept, 1 gone
        }

        private sealed class Sweep { public float Time; public bool Detected, IsTarget; public string Label; }

        private readonly Dictionary<Unit, Sweep> sweeps = new Dictionary<Unit, Sweep>();
        private readonly List<Unit> old = new List<Unit>();
        private Aircraft listening;

        /// <summary>The radars on it now, the most dangerous first.</summary>
        public readonly List<Mark> Marks = new List<Mark>();

        /// <summary>Listens to this unit's receiver from now on; null, or anything but an aircraft, to stop.</summary>
        public void Watch(Unit unit)
        {
            Aircraft next = unit as Aircraft;
            if (ReferenceEquals(listening, next)) return;
            if (!ReferenceEquals(listening, null)) listening.onRadarWarning -= Swept;
            sweeps.Clear();
            Marks.Clear();
            listening = next;
            if (!ReferenceEquals(next, null)) next.onRadarWarning += Swept;
        }

        private void Swept(Aircraft.OnRadarWarning e)
        {
            // a radar missile's own seeker counts too; missiles have their own marks
            if (e.emitter == null || e.emitter is Missile) return;
            if (!sweeps.TryGetValue(e.emitter, out Sweep s)) sweeps[e.emitter] = s = new Sweep { Label = MissileRadar.Label(e.emitter) };
            s.Time = Time.time;
            s.Detected = e.detected;
            s.IsTarget = e.isTarget;
        }

        /// <summary>guides: where the radars are that steer the missiles on their way to it.</summary>
        public void Read(List<Vector3> guides)
        {
            Marks.Clear();
            if (listening == null || listening.disabled) return;
            IList<Unit> locks = Bridge.RadarLocksOnMe(listening);
            old.Clear();
            foreach (KeyValuePair<Unit, Sweep> kv in sweeps)
            {
                Unit u = kv.Key;
                float age = (Time.time - kv.Value.Time) / Life;
                if (u == null || u.disabled || age > 1f) { old.Add(u); continue; }
                if (!locks.Contains(u)) Add(u, kv.Value.Label, kv.Value.Detected || kv.Value.IsTarget, kv.Value.IsTarget, false, age, guides);
            }
            foreach (Unit u in old) sweeps.Remove(u);
            for (int i = 0; i < locks.Count; i++)
                if (locks[i] != null) Add(locks[i], sweeps.TryGetValue(locks[i], out Sweep s) ? s.Label : MissileRadar.Label(locks[i]), true, false, true, 0f, guides);
            Marks.Sort((a, b) => a.Tier != b.Tier ? b.Tier.CompareTo(a.Tier) : a.Age.CompareTo(b.Age));
        }

        private void Add(Unit u, string label, bool detected, bool target, bool locked, float age, List<Vector3> guides)
        {
            Vector3 at = u.transform.position;
            bool guiding = false;
            foreach (Vector3 g in guides) guiding |= (g - at).sqrMagnitude < Near * Near;
            Marks.Add(new Mark
            {
                Label = label,
                Bearing = SpectatorPanel.Bearing(listening, at),
                Tier = RwrMath.TierOf(target, locked, guiding),
                Detected = detected,
                Age = age,
            });
        }
    }
}

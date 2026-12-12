using System.Collections.Generic;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The missiles coming at you this frame, shared by the missile radar and the missile warning. They come
    /// from the game's own warning list, MissileWarning.knownMissiles (locked on you and within 5 km with line
    /// of sight, or tracked by radar). Bearings are in the heading frame: 0 is where your nose points,
    /// flattened onto the horizon, so they stay readable when you roll.
    /// </summary>
    internal class MissileThreats
    {
        internal struct Entry
        {
            public Missile M;
            /// <summary>Distance (m) and closing speed (m/s, smoothed; positive when it gets nearer).</summary>
            public float Dist, Closing;
            /// <summary>Degrees clockwise from your nose to the missile, and of the way the missile flies.</summary>
            public float Bearing, Heading;
            /// <summary>Degrees above (positive) or below your horizon.</summary>
            public float Elevation;
            /// <summary>Seeker tag (IR, SARH, ARH, OPT ...) and the missile's short name (empty if unknown).</summary>
            public string Seeker, Name;
            /// <summary>A radar missile whose own seeker has locked on (ARH in active mode).</summary>
            public bool Active;
            public float Tti => ThreatMath.TimeToImpact(Dist, Closing);
        }

        private class Track { public float Dist, Closing; public bool Has; }

        private readonly Dictionary<Missile, Track> tracks = new Dictionary<Missile, Track>();
        private readonly List<Missile> stale = new List<Missile>();
        private readonly List<Entry> entries = new List<Entry>();
        private int frame = -1;

        /// <summary>This frame's missiles, nearest first.</summary>
        public IReadOnlyList<Entry> Entries => entries;

        /// <summary>Your nose direction flattened onto the horizon, as a compass angle in degrees.</summary>
        public float NoseYaw { get; private set; }

        /// <summary>Collects this frame's missiles; later calls in the same frame do nothing.</summary>
        public void Update(Aircraft ac)
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            entries.Clear();
            MissileWarning mw = ac.GetMissileWarningSystem();
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);

            // Heading frame: nose direction flattened (falls back to the aircraft's up when pointing straight up/down).
            Vector3 fwd = ac.transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) { fwd = -ac.transform.up; fwd.y = 0f; }
            fwd.Normalize();
            NoseYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;

            if (mw != null)
            {
                foreach (Missile m in mw.knownMissiles)
                {
                    if (m == null || m.disabled) continue;
                    Vector3 rel = m.GlobalPosition() - ac.GlobalPosition();
                    float d = rel.magnitude;

                    // Closing speed from the change in distance (works for remote missiles too), smoothed.
                    if (!tracks.TryGetValue(m, out Track t)) tracks[m] = t = new Track();
                    if (t.Has) t.Closing = Mathf.Lerp(t.Closing, (t.Dist - d) / dt, 1f - Mathf.Exp(-4f * dt));
                    t.Dist = d;
                    t.Has = true;

                    Vector3 mf = m.transform.forward;
                    string seeker = "";
                    try { seeker = m.GetSeekerType() ?? ""; } catch { /* no seeker */ }
                    string name = "";
                    try
                    {
                        WeaponInfo info = m.GetWeaponInfo();
                        if (info != null) name = !string.IsNullOrEmpty(info.shortName) ? info.shortName : info.weaponName ?? "";
                    }
                    catch { /* no weapon info */ }
                    float flat = new Vector2(rel.x, rel.z).magnitude;
                    entries.Add(new Entry
                    {
                        M = m,
                        Dist = d,
                        Closing = t.Closing,
                        Bearing = Mathf.DeltaAngle(NoseYaw, Mathf.Atan2(rel.x, rel.z) * Mathf.Rad2Deg),
                        Heading = Mathf.DeltaAngle(NoseYaw, Mathf.Atan2(mf.x, mf.z) * Mathf.Rad2Deg),
                        Elevation = Mathf.Atan2(rel.y, flat) * Mathf.Rad2Deg,
                        Seeker = ThreatMath.SeekerTag(seeker),
                        Name = name,
                        Active = m.seekerMode == Missile.SeekerMode.activeLock && seeker == "ARH"
                    });
                }
            }

            stale.Clear();
            foreach (var kv in tracks)
                if (kv.Key == null || !Contains(kv.Key)) stale.Add(kv.Key);
            foreach (Missile m in stale) tracks.Remove(m);

            entries.Sort((a, b) => a.Dist.CompareTo(b.Dist));
        }

        /// <summary>Index of the most urgent missile (soonest impact, then nearest), or -1 when there is none.</summary>
        public int MostUrgent()
        {
            int best = -1;
            float bestU = float.MaxValue;
            for (int i = 0; i < entries.Count; i++)
            {
                float u = ThreatMath.Urgency(entries[i].Dist, entries[i].Closing);
                if (u < bestU) { bestU = u; best = i; }
            }
            return best;
        }

        private bool Contains(Missile m)
        {
            foreach (Entry e in entries) if (e.M == m) return true;
            return false;
        }
    }
}

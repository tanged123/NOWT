using System.Collections.Generic;
using UnityEngine;
using static NOWT.ImpactCamMath;

namespace NOWT.UI
{
    /// <summary>
    /// The impact cameras, top centre, in chase and cockpit views (in the cockpit the game's own target screen stays
    /// as it is). Up to <see cref="Settings.ImpactCamPanels"/> panels open at once, so a salvo shows each weapon
    /// on its own: one panel at full size, two side by side, three or four in a two-by-two grid.
    /// <para>
    /// Each of your weapons in flight (air-to-air and air-to-ground missiles, guided and unguided bombs, rockets)
    /// gets a panel once it is expected to hit within <see cref="Settings.ImpactCamLead"/> seconds: its target,
    /// aircraft, ground vehicle, building or ship, for a guided one; the ground or water for an unguided one. Of an
    /// unguided volley (a rocket salvo, a bomb ripple) only the first weapon gets a panel. When every panel is busy,
    /// the next weapon waits for one that shows a miss, the gun kill camera, or a hit that has been up a while
    /// (<see cref="ImpactCamMath.PickSlot"/>). When your guns hit a unit, the gun kill camera takes a panel the same
    /// way (one at a time).
    /// </para>
    /// </summary>
    internal class ImpactCams
    {
        private const int MaxPanels = 4;
        private const float ScanEvery = 0.1f;   // seconds between looks for your weapons
        private const float VolleyWindow = 1.5f; // unguided weapons launched this close together are one volley

        private readonly ImpactCamPanel[] panels = new ImpactCamPanel[MaxPanels];
        private readonly SlotUse[] uses = new SlotUse[MaxPanels];
        private readonly float[] ages = new float[MaxPanels];

        private readonly List<Missile> mine = new List<Missile>();
        private readonly Dictionary<Missile, float> seen = new Dictionary<Missile, float>(new ByReference()); // first seen (unscaled time)
        private readonly HashSet<Missile> passed = new HashSet<Missile>(new ByReference()); // not to be shown (again): taken once, or the rest of a volley
        private readonly List<Candidate> candidates = new List<Candidate>();
        private readonly List<Missile> dead = new List<Missile>();
        private float nextScan, lastSeenHit = -10f;
        private Aircraft owner;

        private struct Candidate
        {
            public Missile missile;
            public Unit target;
            public float tti;
        }

        public ImpactCams(Transform parent)
        {
            for (int i = 0; i < MaxPanels; i++) panels[i] = new ImpactCamPanel(parent, i);
        }

        public void Update(Aircraft ac)
        {
            if (!Plugin.Cfg.HudImpactCam.Value) { Close(); return; }
            if (ac != owner)
            {
                owner = ac;
                Close();
                mine.Clear();
                seen.Clear();
                passed.Clear();
                nextScan = 0f;
            }

            float now = Time.unscaledTime;
            if (now >= nextScan)
            {
                nextScan = now + ScanEvery;
                Scan(ac, now);
            }

            int max = Mathf.Clamp(Plugin.Cfg.ImpactCamPanels.Value, 1, MaxPanels);
            for (int i = max; i < MaxPanels; i++) if (panels[i].Wanted || panels[i].Use != SlotUse.Idle) panels[i].Close();

            AssignWeapons(max, now);
            AssignGun(max);

            for (int i = 0; i < MaxPanels; i++) panels[i].Tick(ac);
            Arrange();
            for (int i = 0; i < MaxPanels; i++) panels[i].Fade();
            ShareFrames();
        }

        /// <summary>
        /// Each camera goes through the whole scene again, more than 1 ms in a large battle. With several open, each
        /// draws in every second frame, half of them at a time.
        /// </summary>
        private void ShareFrames()
        {
            int running = 0, turn = 0;
            foreach (ImpactCamPanel p in panels) if (p.Running) running++;
            foreach (ImpactCamPanel p in panels)
                if (p.Running) p.Turn(running == 1 || (Time.frameCount + turn++) % 2 == 0);
        }

        /// <summary>Close every panel at once and stop rendering.</summary>
        public void Close()
        {
            for (int i = 0; i < MaxPanels; i++) panels[i].Close();
            arranged = 0;
        }

        // ---- weapons ----

        /// <summary>Your weapons in flight (owner id = your aircraft); forget the ones that are gone.</summary>
        private void Scan(Aircraft ac, float now)
        {
            mine.Clear();
            var me = ac.persistentID;
            foreach (var unit in UnitRegistry.allUnits)
                if (unit is Missile m && m != null && !m.disabled && m.ownerID == me)
                {
                    mine.Add(m);
                    if (!seen.ContainsKey(m)) seen[m] = now;
                }

            dead.Clear();
            foreach (var m in seen.Keys) if (m == null || m.disabled) dead.Add(m);
            foreach (var m in dead) { seen.Remove(m); passed.Remove(m); }
        }

        /// <summary>Weapons due to hit within the lead time take free (or freeable) panels, soonest first.</summary>
        private void AssignWeapons(int max, float now)
        {
            float lead = Plugin.Cfg.ImpactCamLead.Value;
            bool unguided = Plugin.Cfg.ImpactCamUnguided.Value;
            candidates.Clear();
            foreach (Missile m in mine)
            {
                if (m == null || m.disabled || passed.Contains(m)) continue; // passed: shown already, or the rest of a volley
                Unit t = ImpactCamPanel.TargetOf(m);
                float tti;
                if (t != null)
                    tti = TimeToTarget(Vector3.Distance(m.transform.position, t.transform.position), ImpactCamPanel.ClosingSpeed(m, t));
                else if (unguided)
                    tti = TimeToImpact(m, lead);
                else continue;
                if (tti > lead) continue;
                if (t == null && InShownVolley(m)) { passed.Add(m); continue; }
                candidates.Add(new Candidate { missile = m, target = t, tti = tti });
            }
            if (candidates.Count == 0) return;
            candidates.Sort((a, b) => a.tti.CompareTo(b.tti));

            foreach (var c in candidates)
            {
                if (c.target == null && InShownVolley(c.missile)) { passed.Add(c.missile); continue; } // one taken just now
                int i = Pick(max);
                if (i < 0) return;
                panels[i].TakeWeapon(c.missile, c.target);
                passed.Add(c.missile); // never taken again, e.g. after a MISS while it flies on
            }
        }

        /// <summary>An unguided weapon launched within the volley window of one a panel already follows.</summary>
        private bool InShownVolley(Missile m)
        {
            if (!seen.TryGetValue(m, out float t)) return false;
            foreach (var p in panels)
            {
                Missile w = p.Weapon;
                if (w is object && p.WeaponUnguided && seen.TryGetValue(w, out float tw) && Mathf.Abs(tw - t) < VolleyWindow) return true;
            }
            return false;
        }

        private int Pick(int max)
        {
            for (int i = 0; i < MaxPanels; i++) { uses[i] = panels[i].Use; ages[i] = panels[i].HoldAge; }
            return PickSlot(uses, ages, max);
        }

        /// <summary>
        /// Seconds until an unguided weapon hits the ground, water or a ship: the sooner of a free-fall estimate from
        /// its height and a ray along its velocity. Larger than <paramref name="lookAhead"/> when nothing is within
        /// that many seconds.
        /// </summary>
        internal static float TimeToImpact(Missile m, float lookAhead)
        {
            Vector3 pos = m.transform.position;
            Vector3 v = m.rb != null ? m.rb.linearVelocity : Vector3.zero;
            int mask = PhysicsLayers.RadarAltSources.value;
            float h = pos.GlobalY();
            if (Physics.Raycast(pos, Vector3.down, out RaycastHit down, Mathf.Max(h, 1f) + 50f, mask)) h = Mathf.Min(h, down.distance);
            float t = TimeToGround(h, v.y);
            float speed = v.magnitude;
            if (speed > 1f && Physics.Raycast(pos, v / speed, out RaycastHit ahead, speed * lookAhead, mask))
                t = Mathf.Min(t, ahead.distance / speed);
            return t;
        }

        // ---- gun kill camera ----

        /// <summary>A new gun hit on a live unit opens (or moves) the gun kill camera.</summary>
        private void AssignGun(int max)
        {
            Unit hit = NewGunHit();
            if (hit == null || !Plugin.Cfg.HudKillCam.Value) return;
            int at = -1;
            for (int i = 0; i < max && at < 0; i++) if (ReferenceEquals(panels[i].GunTarget, hit)) at = i;
            for (int i = 0; i < max && at < 0; i++) if (panels[i].GunTarget != null) at = i;
            if (at < 0) at = Pick(max);
            if (at >= 0) panels[at].GunHit(hit);
        }

        /// <summary>The unit your guns hit since the last frame, if it is still alive.</summary>
        private Unit NewGunHit()
        {
            float t = HitNotes.LastHitTime;
            if (t <= lastSeenHit) return null;
            lastSeenHit = t;
            Unit u = HitNotes.LastHitUnit;
            return u != null && !u.disabled && !(u is Missile) && u != owner ? u : null;
        }

        // ---- layout ----

        /// <summary>
        /// Give each panel its place when one opens or has gone: alone at full size, else side by side or two by two.
        /// Panels change place in one step, and a closing one keeps its place until it has faded out, so none ever
        /// covers another.
        /// </summary>
        private void Arrange()
        {
            int now = 0;
            for (int i = 0; i < MaxPanels; i++) if (panels[i].OnScreen) now |= 1 << i;
            if (now == arranged) return;

            open.Clear();
            openX.Clear();
            openY.Clear();
            for (int i = 0; i < MaxPanels; i++)
            {
                if (!panels[i].OnScreen) continue;
                bool placed = (arranged & (1 << i)) != 0;
                open.Add(panels[i]);
                openX.Add(placed ? panels[i].Place.x : float.NaN);
                openY.Add(placed ? panels[i].Place.y - Top : float.NaN);
            }
            arranged = now;
            int[] places = AssignPlaces(openX, openY);
            for (int i = 0; i < open.Count; i++)
            {
                Layout(open.Count, places[i], out float x, out float y, out float s);
                open[i].SetPlace(new Vector2(x, y + Top), s);
            }
        }

        private int arranged; // which panels (bits) the current layout is for
        private readonly List<ImpactCamPanel> open = new List<ImpactCamPanel>();
        private readonly List<float> openX = new List<float>(), openY = new List<float>();
        private const float Top = -6f; // first row 6 px from the top (the funds counter sits right of it)

        /// <summary>Missiles compared by reference (Unity's == calls every destroyed object equal to null).</summary>
        private sealed class ByReference : IEqualityComparer<Missile>
        {
            public bool Equals(Missile a, Missile b) => ReferenceEquals(a, b);
            public int GetHashCode(Missile m) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(m);
        }
    }
}

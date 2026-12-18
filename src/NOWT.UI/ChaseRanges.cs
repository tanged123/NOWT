using System.Collections.Generic;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Weapon engagement ranges (MAX, NEZ, MIN and the target caret) for the range bar in the chase view.
    ///
    /// Since 0.35 the game only updates its weapon readouts on the cockpit's 3D HUD glass: in the chase view its
    /// weapon state never runs, so MissileTap and LaserTap had nothing to read and the range bar stayed hidden.
    /// This works the numbers out the same way the 3D HUD does and feeds them to the bar through MissileTap.Feed:
    /// - Missiles: max range and no-escape range from the missile's own flight model (Missile.CalcRange) at your
    ///   speed and height against the farthest selected target's height, distance and the fastest target's speed,
    ///   once a second; the target distances every frame. Min range, arc and min speed from the weapon's
    ///   target requirements.
    /// - Laser-guided: the same flight model against the first target only (target speed 0), max range smoothed
    ///   over a second, no NEZ, and an arc that narrows at short range; NOT LASED until your side lases it.
    /// Only target positions your side knows are used, like the game. Bombs and guns have their own sights.
    /// </summary>
    internal class ChaseRanges
    {
        private WeaponStation station;
        private Unit first;
        private int count;
        private float nextCalc, maxRange, nez, laserMax, smoothVel;

        public void Reset()
        {
            station = null;
            first = null;
        }

        public void Update(Aircraft ac)
        {
            if (!ChaseMarkersPatch.FlatOverride || !Plugin.Cfg.HudRangeBar.Value) { Reset(); return; }

            WeaponManager wm = ac.weaponManager;
            WeaponStation st = wm != null ? wm.currentWeaponStation : null;
            WeaponInfo info = st != null ? st.WeaponInfo : null;
            FactionHQ hq = ac.NetworkHQ;
            if (info == null || hq == null || st.Ammo <= 0 || info.gun || info.weaponPrefab == null) { Reset(); return; }
            bool laser = info.laserGuided;
            if (!laser && !info.missile && !info.glideBomb) { Reset(); return; }
            Missile prefab = info.weaponPrefab.GetComponent<Missile>();
            List<Unit> targets = wm.GetTargetList();
            if (prefab == null || targets == null || targets.Count == 0) { Reset(); return; }

            TargetRequirements req = info.targetRequirements;
            if (st != station || targets[0] != first || targets.Count != count)
            {
                station = st;
                first = targets[0];
                count = targets.Count;
                maxRange = nez = laserMax = req.maxRange;
                smoothVel = 0f;
                nextCalc = 0f;
            }

            Vector3 own = ac.GlobalPosition().AsVector3();
            Vector3 nose = ac.transform.forward;
            float near = float.MaxValue, far = 0f, farY = own.y, offNose = 0f, fastest = 0f;
            int known = 0;
            for (int i = 0; i < (laser ? 1 : targets.Count); i++)
            {
                Unit u = targets[i];
                if (u == null || u.disabled || !hq.TryGetKnownPosition(u, out GlobalPosition gp)) continue;
                Vector3 p = gp.AsVector3();
                Vector3 to = p - own;
                float d = to.magnitude;
                known++;
                near = Mathf.Min(near, d);
                if (d > far) { far = d; farY = p.y; }
                offNose = Mathf.Max(offNose, Vector3.Angle(nose, to));
                fastest = Mathf.Max(fastest, u.speed);
            }
            if (known == 0) { Reset(); return; }

            if (Time.time >= nextCalc)
            {
                nextCalc = Time.time + EngagementMath.RecalcInterval;
                float max = prefab.CalcRange(ac.speed, own.y, farY, far, laser ? 0f : fastest, out float noEscape);
                if (laser) laserMax = max;
                else { maxRange = max; nez = noEscape; }
            }
            if (laser) maxRange = Mathf.SmoothDamp(maxRange, laserMax, ref smoothVel, 1f, 1000f);

            float arc = laser ? EngagementMath.LaserArc(req.minAlignment, far, req.minRange) : req.minAlignment;
            bool inArc = arc <= 0f || offNose <= arc;
            bool fast = laser || ac.speed >= req.minOwnerSpeed; // the game checks speed for missiles only
            bool lased = !laser || hq.IsTargetLased(first);
            string blocker = EngagementMath.Blocker(inArc, fast, lased);

            MissileTap.Feed(new MissileTap.Data
            {
                valid = maxRange > 0f,
                requirementsMet = blocker == null,
                maxTargetDist = far,
                minTargetDist = near,
                minRange = req.minRange,
                maxRange = maxRange,
                noEscapeRange = laser ? maxRange : nez,
                hint = blocker
            });
        }

    }
}

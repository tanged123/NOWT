using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static NOWT.GunLeadMath;

namespace NOWT.UI
{
    /// <summary>
    /// Gun lead pip in the chase view. Since 0.35 the game draws its gun pip only on the cockpit's 3D HUD glass, so
    /// outside the cockpit guns had no lead. This puts one back: a ring with a centre dot where the gun has to point
    /// for its rounds to meet the selected target (GunLeadMath, same ballistics as the game's own pip).
    ///
    /// Shown with the same checks as the game's pip: a forward-firing gun selected (not a turret) with ammo, a
    /// target selected whose position your side knows, inside the gun's max range and within 40 degrees of the
    /// gun's axis. Only in the chase view with the 3D HUD on (in the cockpit the game's own pip shows, and in the
    /// legacy flat HUD mode the game draws its pip in every view).
    ///
    /// Put the nose marker on the pip and fire. To make that exact from behind the aircraft, the nose marker moves
    /// to the gun's axis at the target's range while the pip shows (Bridge.GunBoresight); seen from the chase
    /// camera, a point 2 km out would sit visibly off the gun line at dogfight range. Without NOWT-MouseFlight's
    /// nose marker, a small cross marks that point instead. The pip turns solid when the gun is on it inside 75%
    /// of max range (the game's SHOOT cue).
    /// </summary>
    internal class GunPip
    {
        private const float PipSize = 30f, DotSize = 5f, CrossArm = 9f, CrossLine = 2f;
        private const float MaxOffAxis = 40f;         // degrees, as the game
        private const float ShootRangeFrac = 0.75f;   // SHOOT inside 75% of max range...
        private const float ShootAngle = 1.15f;       // ...with the gun this close to the pip (degrees, as the 3D HUD)
        private const float AccelSmooth = 0.25f;      // seconds, as the game

        private readonly RectTransform pip, cross;
        private readonly Image ring, dot;

        // Target acceleration estimate (the game smooths it the same way).
        private Unit lastTarget;
        private Vector3 lastVel, accel, accelRate;
        private float lastTime;

        /// <summary>The gun's axis at the target's range while the pip shows, else null (read by the crosshair).</summary>
        public static Vector3? Boresight { get; private set; }

        public GunPip(Transform parent)
        {
            Vector2 mid = new Vector2(0.5f, 0.5f);
            pip = Ui.Place(Ui.Rect("GunPip", parent), mid, mid, Vector2.zero, new Vector2(PipSize, PipSize));
            ring = Ui.Image(pip, "Ring", HudB.Ink);
            ring.sprite = Ui.Ring;
            ring.raycastTarget = false;
            Ui.Fill(ring.rectTransform);
            dot = Ui.Image(pip, "Dot", HudB.Ink);
            dot.raycastTarget = false;
            Ui.Place(dot.rectTransform, mid, mid, Vector2.zero, new Vector2(DotSize, DotSize));

            cross = Ui.Place(Ui.Rect("GunCross", parent), mid, mid, Vector2.zero, new Vector2(CrossArm * 2, CrossArm * 2));
            Ui.Place(Ui.Image(cross, "H", HudB.InkDim).rectTransform, mid, mid, Vector2.zero, new Vector2(CrossArm * 2, CrossLine));
            Ui.Place(Ui.Image(cross, "V", HudB.InkDim).rectTransform, mid, mid, Vector2.zero, new Vector2(CrossLine, CrossArm * 2));
            Hide();
        }

        public void Hide()
        {
            Boresight = null;
            if (pip.gameObject.activeSelf) pip.gameObject.SetActive(false);
            if (cross.gameObject.activeSelf) cross.gameObject.SetActive(false);
        }

        public void Update(Aircraft ac)
        {
            if (!Plugin.Cfg.HudGunPip.Value || Cursor.visible || !ChaseMarkersPatch.FlatOverride || !Solve(ac, out Vector3 aim, out Vector3 bore, out bool shoot))
            {
                lastTarget = null;
                Hide();
                return;
            }

            Camera cam = SceneSingleton<CameraStateManager>.i?.mainCamera;
            if (cam == null || !HudCanvas.WorldToCanvas(cam, aim, out Vector2 p)) { Hide(); return; }
            Boresight = bore;
            if (!pip.gameObject.activeSelf) pip.gameObject.SetActive(true);
            pip.anchoredPosition = p;
            // Solid dot only on a firing solution, so the pip reads as "shoot" at a glance.
            if (dot.enabled != shoot) dot.enabled = shoot;
            Color c = shoot ? HudB.Ink : HudB.InkDim;
            if (ring.color != c) ring.color = c;

            Vector2 b = default;
            bool crossOn = !Bridge.NoseMarkerShown() && HudCanvas.WorldToCanvas(cam, bore, out b);
            if (cross.gameObject.activeSelf != crossOn) cross.gameObject.SetActive(crossOn);
            if (crossOn) cross.anchoredPosition = b;
        }

        /// <summary>The aim point, the gun's axis at the same range, and whether it's a SHOOT solution.</summary>
        private bool Solve(Aircraft ac, out Vector3 aim, out Vector3 bore, out bool shoot)
        {
            aim = bore = default;
            shoot = false;
            WeaponManager wm = ac.weaponManager;
            WeaponStation st = wm != null ? wm.currentWeaponStation : null;
            WeaponInfo info = st != null ? st.WeaponInfo : null;
            if (info == null || !info.gun || !info.boresight || st.Ammo <= 0 || st.HasTurret()) return false;

            List<Unit> targets = wm.GetTargetList();
            Unit target = targets != null && targets.Count > 0 ? targets[0] : null;
            if (target == null || target.disabled) return false;
            if (ac.NetworkHQ == null || !ac.NetworkHQ.IsTargetPositionAccurate(target, 10f)) return false;

            if (!GunAxis(st, out Vector3 gun, out Vector3 gunDir)) return false;
            Vector3 tPos = target.transform.position;
            Vector3 toTarget = tPos - gun;
            float maxRange = info.targetRequirements.maxRange;
            float targetRange = toTarget.magnitude;
            if (maxRange > 0f && targetRange > maxRange) return false;
            if (Vector3.Angle(gunDir, toTarget) > MaxOffAxis) return false;

            Vector3 tVel = TargetVelocity(target);
            Vector3 tAcc = TargetAccel(target, tVel);
            Rigidbody rb = ac.cockpit != null ? ac.cockpit.rb : null;
            Vector3 myVel = rb != null ? rb.velocity : Vector3.zero;
            var b = new Ballistics(info.muzzleVelocity, info.dragCoef, info.gravMult);
            if (!GunLeadMath.Solve(V(gun), V(myVel), V(tPos), V(tVel), V(tAcc), b, out Solution s)) return false;

            aim = U(s.AimPoint);
            float range = (aim - gun).magnitude;
            bore = gun + gunDir * range;
            shoot = (maxRange <= 0f || targetRange < maxRange * ShootRangeFrac) && Vector3.Angle(gunDir, aim - gun) < ShootAngle;
            return true;
        }

        /// <summary>The station's mean muzzle position and summed barrel direction (as the game's boresight).</summary>
        private static bool GunAxis(WeaponStation st, out Vector3 pos, out Vector3 dir)
        {
            pos = dir = Vector3.zero;
            int n = 0;
            foreach (Weapon w in st.Weapons)
            {
                if (w == null) continue;
                pos += w.transform.position;
                dir += w.transform.forward;
                n++;
            }
            if (n == 0 || dir.sqrMagnitude < 1e-6f) return false;
            pos /= n;
            dir.Normalize();
            return true;
        }

        private static Vector3 TargetVelocity(Unit target)
        {
            if (target.speed < 1f) return Vector3.zero; // as the game: parked or landed units don't lead
            Rigidbody rb = target.rb;
            return rb != null ? rb.velocity : Vector3.zero;
        }

        private Vector3 TargetAccel(Unit target, Vector3 vel)
        {
            float now = Time.time;
            if (target != lastTarget)
            {
                lastTarget = target;
                accel = accelRate = Vector3.zero;
            }
            else
            {
                float dt = now - lastTime;
                if (dt > 1e-4f)
                    accel = Vector3.SmoothDamp(accel, (vel - lastVel) / dt, ref accelRate, AccelSmooth, Mathf.Infinity, dt);
            }
            lastVel = vel;
            lastTime = now;
            return accel;
        }

        private static Vec V(Vector3 v) => new Vec(v.x, v.y, v.z);
        private static Vector3 U(Vec v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);
    }
}

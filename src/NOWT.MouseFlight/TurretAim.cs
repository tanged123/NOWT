using HarmonyLib;
using UnityEngine;

namespace NOWT.MouseFlight
{
    /// <summary>
    /// Player-controlled turrets (helicopter chin guns) follow the camera. The game only points them
    /// where the camera looks in cockpit view (Turret.FixedUpdate checks for cockpitState), so in
    /// NOWT's chase view they froze on the last cockpit direction and ignored free look.
    /// Here, in chase view, they aim at the point under the camera's centre: the ground or object it
    /// looks at, else a point far out, so the shots converge on the crosshair despite the camera
    /// sitting behind the heli.
    /// </summary>
    [HarmonyPatch(typeof(Turret), "FixedUpdate")]
    internal static class TurretAimPatch
    {
        private static readonly AccessTools.FieldRef<Turret, bool> ManualRef = AccessTools.FieldRefAccess<Turret, bool>("manual");
        private static readonly AccessTools.FieldRef<Turret, Aircraft> AircraftRef = AccessTools.FieldRefAccess<Turret, Aircraft>("aircraft");
        private static readonly AccessTools.FieldRef<Turret, Unit> TargetRef = AccessTools.FieldRefAccess<Turret, Unit>("target");
        private static readonly AccessTools.FieldRef<Turret, Transform> ElevationRef = AccessTools.FieldRefAccess<Turret, Transform>("elevationTransform");
        private static readonly AccessTools.FieldRef<Turret, WeaponStation> StationRef = AccessTools.FieldRefAccess<Turret, WeaponStation>("currentWeaponStation");
        private static readonly AccessTools.FieldRef<Turret, float> LastSentRef = AccessTools.FieldRefAccess<Turret, float>("lastVectorSent");

        private const float FarDistance = 1500f, RayDistance = 4000f;
        private static readonly int RayMask = PhysicsLayers.DefaultMask | PhysicsLayers.StaticsMask | PhysicsLayers.WaterMask | PhysicsLayers.ShipsMask;
        private static readonly RaycastHit[] hits = new RaycastHit[16];

        private static int pointFrame = -1;
        private static Vector3 point;

        private static void Prefix(Turret __instance)
        {
            if (!MouseAim.IsLive || MouseAim.Mode != MouseAim.ViewMode.Chase) return;
            if (!ManualRef(__instance) || TargetRef(__instance) != null) return;
            Aircraft ac = AircraftRef(__instance);
            if (ac == null || ac != MouseAim.Aircraft || !ac.LocalSim) return;
            CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
            if (cam == null || cam.currentState != cam.chaseState) return;

            Transform from = ElevationRef(__instance) ?? __instance.transform;
            Vector3 dir = AimPoint(cam.transform, ac) - from.position;
            if (dir.sqrMagnitude < 1f) return;
            dir.Normalize();
            __instance.SetVector(dir);

            // Same as the game's cockpit path: tell the server, at most 5 times a second.
            WeaponStation station = StationRef(__instance);
            ref float lastSent = ref LastSentRef(__instance);
            if (station != null && Time.timeSinceLevelLoad - lastSent > 0.2f)
            {
                ac.SetTurretVector(station.Number, dir);
                lastSent = Time.timeSinceLevelLoad;
            }
        }

        /// <summary>What the camera's centre looks at (skipping the player's own aircraft), once per physics step.</summary>
        private static Vector3 AimPoint(Transform cam, Aircraft ac)
        {
            int step = Mathf.RoundToInt(Time.fixedTime / Time.fixedDeltaTime);
            if (step == pointFrame) return point;
            pointFrame = step;

            Vector3 o = cam.position, f = cam.forward;
            float nearest = float.MaxValue;
            int n = Physics.RaycastNonAlloc(o, f, hits, RayDistance, RayMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (hits[i].distance < nearest && !hits[i].collider.transform.IsChildOf(ac.transform))
                    nearest = hits[i].distance;
            point = o + f * (nearest < float.MaxValue ? nearest : FarDistance);
            return point;
        }
    }
}

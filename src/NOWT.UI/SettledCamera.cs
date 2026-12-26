using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Shows every aircraft in the hangar from where the camera ends up, at once and whatever was there before. Two
    /// things got in the way of that, and ShiftedView, which keeps the aircraft on its place in the picture, turned both
    /// into a strong stretch:
    /// - The game eases the camera's distance from the last aircraft's to the new one's.
    /// - The Submarine Pack puts the camera on a fixed spot after every switch, submarine or not. The game then takes about
    ///   a second to turn it back to the aircraft, from further off the longer the view has been circling.
    /// So this runs after every other mod's change to SpawnPreview.
    /// </summary>
    [HarmonyPatch(typeof(AircraftSelectionMenu), "SpawnPreview")]
    internal static class HangarSettledCameraPatch
    {
        private static readonly AccessTools.FieldRef<CameraSelectionState, float> viewDistance = Ref<float>("viewDistance"), cameraDistance = Ref<float>("cameraDistance"),
            smoothing = Ref<float>("cameraSmoothingVel"), height = Ref<float>("cameraHeight"), angle = Ref<float>("orbitalAngle");
        private static readonly AccessTools.FieldRef<CameraSelectionState, bool> fixedTarget = Ref<bool>("fixedTarget"), byHand = Ref<bool>("manualViewMode");
        private static readonly AccessTools.FieldRef<CameraSelectionState, Transform> target = Ref<Transform>("target"), proxy = Ref<Transform>("followProxy"),
            overrideView = Ref<Transform>("overrideView");

        private static AccessTools.FieldRef<CameraSelectionState, T> Ref<T>(string field) => AccessTools.FieldRefAccess<CameraSelectionState, T>(field);

        [HarmonyPriority(Priority.First)]
        private static void Prefix(out bool __state)
        {
            CameraStateManager csm = SceneSingleton<CameraStateManager>.i;
            __state = csm != null && byHand(csm.selectionState); // the pack also drops this: the view would start circling again
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Aircraft ___previewAircraft, bool __state)
        {
            CameraStateManager csm = SceneSingleton<CameraStateManager>.i;
            if (!HangarScreen.Wanted || csm == null || ___previewAircraft == null || CameraStateManager.cameraMode != CameraMode.selection) return;
            CameraSelectionState state = csm.selectionState;
            float distanceWas = cameraDistance(state);
            cameraDistance(state) = viewDistance(state);
            smoothing(state) = 0f;
            byHand(state) = __state;
            Transform cam = csm.transform, at = target(state), centre = proxy(state);
            if (fixedTarget(state) || overrideView(state) != null || at == null) return;

            // the same as the game's UpdateOrbit and MoveCamera, without the easing
            Quaternion facing = centre != null ? centre.rotation : Quaternion.identity;
            Vector3 pivot = centre != null ? centre.position : csm.cameraPivot.position;
            csm.cameraPivot.SetPositionAndRotation(pivot, facing * Quaternion.Euler(0f, angle(state), 0f));
            HangarOrbit.Eye(angle(state), 0f, viewDistance(state), out float x, out _, out float z);
            Vector3 eye = pivot + facing * new Vector3(x, 0f, z) + Vector3.up * (height(state) * viewDistance(state) * HangarOrbit.Reach);
            Quaternion look = Quaternion.LookRotation(at.position - eye);
            Plugin.Log.LogInfo($"Hangar camera for {___previewAircraft.definition.unitName}: distance {distanceWas:F1} to {viewDistance(state):F1}, " +
                $"circle at {angle(state):F0} deg, height {height(state):F2}, field of view {csm.mainCamera.fieldOfView:F1}; " +
                $"was {Vector3.Distance(cam.position, eye):F1} m and {Quaternion.Angle(cam.rotation, look):F0} deg off its place.");
            cam.SetPositionAndRotation(eye, look);
        }
    }

    /// <summary>The encyclopedia's camera eases its distance too; it works it out from the unit every frame.</summary>
    [HarmonyPatch(typeof(CameraEncyclopediaState), "MoveCamera")]
    internal static class EncyclopediaSettledCameraPatch
    {
        private static void Prefix(float ___distPrev, ref float ___cameraDistSmoothed, ref float ___cameraDistSmoothingVel,
            ref float ___cameraHeightSmoothed, ref float ___cameraHeightSmoothingVel)
        {
            if (!EncyclopediaAircraft.Visible && !EncyclopediaUnits.Visible) return;
            EncyclopediaBrowser browser = SceneSingleton<EncyclopediaBrowser>.i;
            if (browser == null || browser.spawnedUnitObject == null) return;
            Unit unit = browser.GetSpawnedUnit();
            if (unit == null) return;
            float distance = unit.maxRadius * 2.6f; // the game's own distance, and its height for a new unit below
            if (distance <= 0f || distance == ___distPrev) return;
            ___cameraDistSmoothed = distance;
            ___cameraDistSmoothingVel = 0f;
            ___cameraHeightSmoothed = Mathf.Max(1.7f, distance * 0.25f);
            ___cameraHeightSmoothingVel = 0f;
        }
    }
}

using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Starts every aircraft at the camera distance it ends at. The game eases there from the last aircraft's distance.
    /// ShiftedView has to widen the picture while a large aircraft is seen from a small one's distance, so with the
    /// easing each step up in size began with a strong stretch that shrank back.
    /// </summary>
    [HarmonyPatch(typeof(CameraSelectionState), nameof(CameraSelectionState.SetPreviewAircraft))]
    internal static class HangarSettledCameraPatch
    {
        private static void Postfix(float ___viewDistance, ref float ___cameraDistance, ref float ___cameraSmoothingVel, bool ___fixedTarget, Transform ___overrideView)
        {
            if (!HangarScreen.Wanted) return;
            float before = ___cameraDistance;
            ___cameraDistance = ___viewDistance;
            ___cameraSmoothingVel = 0f;
            if (___fixedTarget || ___overrideView != null || before <= 0f) return;
            // the camera may already have moved this frame: the same direction from the pivot, at the new distance
            CameraStateManager csm = SceneSingleton<CameraStateManager>.i;
            if (csm == null || CameraStateManager.cameraMode != CameraMode.selection) return;
            Vector3 pivot = csm.cameraPivot.position;
            csm.transform.position = pivot + (csm.transform.position - pivot) * (___viewDistance / before);
        }
    }

    /// <summary>The same for the encyclopedia, whose camera works out its distance from the unit every frame.</summary>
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

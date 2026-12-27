using HarmonyLib;
using Rewired;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The hangar's and the encyclopedia's cameras turn while "Free Look" (the right mouse button) is held. Here the left
    /// button does the same when it goes down on the world, clear of every panel, as it does on the weapon pictures.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.GetButton), new[] { typeof(string) })]
    internal static class TurnByHandPatch
    {
        private static bool held;
        private static int frame = -1;

        private static void Postfix(string actionName, ref bool __result)
        {
            if (__result || actionName != "Free Look" || !Plugin.AllowedHere()) return;
            CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
            if (cam == null || (cam.currentState != cam.selectionState && cam.currentState != cam.encyclopediaState)) { held = false; return; }
            if (frame != Time.frameCount)
            {
                frame = Time.frameCount;
                if (Input.GetMouseButtonDown(0)) held = MenuClicks.OverWorld(Input.mousePosition);
                else if (!Input.GetMouseButton(0)) held = false;
            }
            __result = held;
        }
    }
}

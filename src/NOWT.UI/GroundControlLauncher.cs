using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Ground Control (RTS) draws its "CMD" launcher button (IMGUI) at the left edge of the screen, halfway down,
    /// whenever its Commander view is closed. On NOWT's hangar screen that spot is the aircraft list, so the
    /// button covered aircraft tiles. While the hangar screen shows, this shifts Ground Control's launcher
    /// (and the banners it draws with it) right, just past the hangar's left column. It translates GUI.matrix
    /// around the call, which moves the button's drawing and its clicks together. Elsewhere nothing changes.
    /// Off with "Ground Control Integration" (nowt.core.cfg). Without Ground Control the patch isn't applied.
    /// </summary>
    [HarmonyPatch]
    internal static class GroundControlLauncher
    {
        private const float Gap = 8f;

        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = AccessTools.TypeByName("GroundControlRts.CommanderOverlayUi");
            target = t != null ? AccessTools.Method(t, "DrawInactiveLauncher") : null;
            return target != null;
        }

        private static MethodBase TargetMethod() => target;

        private static void Prefix(out Matrix4x4? __state)
        {
            __state = null;
            if (!NowtCore.Cfg.GroundControlIntegration.Value) return;
            float right = HangarScreen.LeftColumnRight;
            if (right <= 0f) return;
            __state = GUI.matrix;
            GUI.matrix = Matrix4x4.Translate(new Vector3(right + Gap, 0f, 0f)) * GUI.matrix;
        }

        private static void Finalizer(Matrix4x4? __state)
        {
            if (__state.HasValue) GUI.matrix = __state.Value;
        }
    }
}

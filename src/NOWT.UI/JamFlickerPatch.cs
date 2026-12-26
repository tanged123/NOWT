using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Setting "Jamming Marker Flicker" (see <see cref="JamFlicker"/>): softens or removes the game's jamming effect
    /// on HUD unit markers. Both the game and NO_Optimisation's marker update call JammingDistortion, so patching it
    /// covers both.
    /// </summary>
    [HarmonyPatch(typeof(HUDUnitMarker), nameof(HUDUnitMarker.JammingDistortion))]
    internal static class JamFlickerPatch
    {
        private static bool Prefix() => JamFlickerMath.RunGameEffect(Plugin.Cfg.JammingMarkerFlicker.Value);

        private static void Postfix(HUDUnitMarker __instance)
        {
            JamFlicker mode = Plugin.Cfg.JammingMarkerFlicker.Value;
            if (mode != JamFlicker.Dim || __instance?.image == null) return;
            Color c = __instance.image.color;
            float a = JamFlickerMath.MarkerAlpha(mode, c.a);
            if (a != c.a) __instance.image.color = new Color(c.r, c.g, c.b, a);
        }
    }
}

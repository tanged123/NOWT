using System;
using HarmonyLib;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Big map: mouse-wheel zoom and left-drag panning that work even when the game's binds for them
    /// are missing. The map reads the Rewired actions "Zoom View" (wheel) and "Pan View" / "Tilt View"
    /// (mouse X/Y while the left button is held); if a player's saved binds have none of those on the
    /// mouse, the map can't be zoomed or dragged. This reads the mouse directly, but only on frames
    /// where the game's own action gave nothing, so it never doubles up with working binds.
    /// </summary>
    [HarmonyPatch(typeof(DynamicMap), "MapControls")]
    internal static class MapInputFallback
    {
        private const float ZoomPerNotch = 0.15f; // fraction of the current zoom per wheel notch

        private static readonly AccessTools.FieldRef<DynamicMap, Vector2> PositionOffset =
            AccessTools.FieldRefAccess<DynamicMap, Vector2>("positionOffset");

        private static readonly System.Reflection.FieldInfo MapChanged = AccessTools.Field(typeof(DynamicMap), "onMapChanged");

        private static bool loggedZoom, loggedPan, broken;

        private static void Postfix(DynamicMap __instance)
        {
            try
            {
                if (broken || !Plugin.Cfg.MapMouseFallback.Value || !DynamicMap.mapMaximized || GameManager.playerInput == null) return;
                if (GameManager.gameState == GameState.Editor) return;
                if (ModCompat.GroundControl.CommanderActive) return; // its tactical map has its own mouse controls
                var player = GameManager.playerInput;

                float scroll = Input.mouseScrollDelta.y;
                if (scroll != 0f && player.GetAxis("Zoom View") == 0f && __instance.mapScaleCenter != null)
                {
                    float zoom = Mathf.Clamp(__instance.GetZoomLevel() * (1f + ZoomPerNotch * scroll), 1f, 40f);
                    __instance.SetZoomLevel(zoom);
                    if (!loggedZoom) { loggedZoom = true; Plugin.Log.LogInfo("Map: 'Zoom View' has no wheel bind; zooming the map from the wheel directly."); }
                }

                if (Input.GetMouseButton(0) && !Bridge.SpawnScreenBlocksMapDrag() && player.GetAxis("Pan View") == 0f && player.GetAxis("Tilt View") == 0f)
                {
                    Vector2 d = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
                    if (d != Vector2.zero)
                    {
                        // Same direction as the game's drag: the map follows the mouse.
                        float k = Plugin.Cfg.MapDragSpeed.Value / Mathf.Max(__instance.GetZoomLevel(), 0.01f);
                        PositionOffset(__instance) += new Vector2(-d.x * k, -d.y * k);
                        // 0.35 made the event per map (it was static): read it from this map.
                        (MapChanged?.GetValue(MapChanged.IsStatic ? null : __instance) as Action)?.Invoke();
                        if (!loggedPan) { loggedPan = true; Plugin.Log.LogInfo("Map: 'Pan View'/'Tilt View' have no mouse bind; dragging the map from the mouse directly."); }
                    }
                }
            }
            catch (Exception e)
            {
                broken = true; // off for this session only: saving it off left it off for good
                Plugin.Log.LogError($"Map mouse fallback failed and is off until the game restarts: {e}");
            }
        }
    }
}

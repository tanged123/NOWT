using System;
using System.Collections.Generic;
using UnityEngine;
using C = NOWT.UI.Compact;

namespace NOWT.UI
{
    /// <summary>
    /// Moves the game's hangar view so the aircraft stands in the space the current step leaves free, not behind the
    /// list (ShiftedView).
    /// </summary>
    internal static partial class HangarScreen
    {
        private static readonly List<FreeArea> freeAreas = new List<FreeArea>();
        private static readonly ShiftedView view = new ShiftedView();
        private static bool viewFailed;

        /// <summary>An error here costs only the view's place, not the hangar screen.</summary>
        private static void FrameView()
        {
            if (viewFailed) return;
            try { MoveView(); }
            catch (Exception e)
            {
                viewFailed = true;
                Plugin.Log.LogError($"Hangar view error, leaving the game's view as it is for this session: {e}");
                view.Release();
            }
        }

        private static void MoveView()
        {
            CameraStateManager csm = SceneSingleton<CameraStateManager>.i;
            Camera cam = csm != null ? csm.mainCamera : null;
            var aircraft = F<Aircraft>(menu, "previewAircraft");
            if (cam == null) return;
            // the cargo bay's view is aimed at the bay: that one is only moved
            if (F<Transform>(csm.selectionState, "overrideView") != null) { aircraft = null; ViewZoom.Release(); }

            // the layout is centred on the canvas, which is larger if the resolution changed since it was built
            Vector2 canvasSize = ((RectTransform)root.transform).rect.size;
            if (canvasSize.x <= 0f || canvasSize.y <= 0f) return;
            FindFreeAreas((canvasSize.x - W) / 2f, (canvasSize.y - H) / 2f);
            view.Place(cam, aircraft, freeAreas, canvasSize);
        }

        /// <summary>What the current step's panels leave free, moved by (dx, dy): the whole screen while they are hidden.</summary>
        private static void FindFreeAreas(float dx, float dy)
        {
            freeAreas.Clear();
            void Add(float x, float y, float right, float bottom) => freeAreas.Add(new FreeArea(x + dx, y + dy, right - x, bottom - y));
            if (curtain.Hidden) { Add(0f, 0f, W, H); return; }
            switch (step)
            {
                case 0: // between the list and what is known about the aircraft
                    Add(C.Edge + ListPanel.PanelW + C.Edge, C.Strip, InfoX - C.Edge, NextY - C.Edge);
                    break;
                case 1: // between the weapons and the panel of one of them
                    Add(WListX + WListW + C.Edge, C.Strip, WPanelX - C.Edge, NextY - C.Edge);
                    break;
                default:
                    Add(C.Edge + S3W + C.Edge, C.Strip, CheckX - C.Edge, H - C.Edge - FlyH - C.Edge);
                    break;
            }
        }

        /// <summary>Gives the camera its own projection back, once the hangar view is over (a pause keeps it).</summary>
        private static void ReleaseView()
        {
            if (!view.Active) return;
            if (menu != null && menu.isActiveAndEnabled && GameplayUI.GameIsPaused && CameraStateManager.cameraMode == CameraMode.selection) return;
            view.Release();
        }
    }
}

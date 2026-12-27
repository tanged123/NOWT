using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Moves the game's hangar view so the aircraft stands in the space the current step leaves free, not behind the
    /// list (ShiftedView).
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float ViewGap = 24f;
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

        /// <summary>What the current step's boxes leave free, moved by (dx, dy).</summary>
        private static void FindFreeAreas(float dx, float dy)
        {
            freeAreas.Clear();
            void Add(float x, float y, float right, float bottom) => freeAreas.Add(new FreeArea(x + dx, y + dy, right - x, bottom - y));
            float left, side = W - ViewGap;
            switch (step)
            {
                case 0: // right of the roster, above the information strip and the variants
                    left = Pad + S1LeftW + ViewGap;
                    Add(left, BodyY, side, VariantsTop);
                    break;
                case 1: // between the weapon list and the weapon display, or under the display and the description
                    left = WListX + WListW + ViewGap;
                    Add(left, BodyY, DispX - ViewGap, BodyY + BodyH);
                    Add(left, DescY + DescMax + ViewGap, side, BodyY + BodyH);
                    break;
                default: // above the check list, or between it and the left column
                    left = Pad + S3LeftW + ViewGap;
                    Add(left, BodyY, side, -checkBox.anchoredPosition.y);
                    Add(left, BodyY, S3RightX - ViewGap, BodyY + S3BodyH);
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

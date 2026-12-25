using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Moves the game's hangar view so the aircraft stands in the space the current step leaves free, not behind the
    /// list. Only the camera's projection changes (shifted, and smaller when the aircraft wouldn't fit): the game keeps
    /// moving the camera itself, so turning and tilting work as ever and it can't end up in a wall.
    /// </summary>
    internal static partial class HangarScreen
    {
        private const float ViewGap = 24f, ViewSpeed = 6f; // speed: about a third of a second from one step's place to the next's
        private static readonly List<FreeArea> freeAreas = new List<FreeArea>();
        private static Camera viewCam; // the camera whose projection is ours at the moment
        private static Framing view;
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
                if (viewCam != null) viewCam.ResetProjectionMatrix();
                viewCam = null;
            }
        }

        private static void MoveView()
        {
            CameraStateManager csm = SceneSingleton<CameraStateManager>.i;
            Camera cam = csm != null ? csm.mainCamera : null;
            var aircraft = F<Aircraft>(menu, "previewAircraft");
            if (cam == null) return;
            cam.ResetProjectionMatrix();
            Matrix4x4 m = cam.projectionMatrix;

            Vector2 at = Vector2.zero; // where the aircraft is in the game's own picture, -1 to 1
            float halfW = 0.01f, halfH = 0.01f;
            // the cargo bay's view is aimed at the bay: that one is only moved
            bool sized = aircraft != null && aircraft.definition != null && F<Transform>(csm.selectionState, "overrideView") == null;
            if (sized)
            {
                Vector3 pos = aircraft.transform.position, eye = cam.transform.position;
                UnitDefinition d = aircraft.definition;
                ViewFraming.Need(d.length, d.width, d.height, Vector3.Distance(eye, pos), eye.y - pos.y, out halfW, out halfH);
                Vector3 p = cam.WorldToViewportPoint(pos);
                if (p.z > 0f) at = new Vector2(Mathf.Clamp(p.x * 2f - 1f, -1f, 1f), Mathf.Clamp(p.y * 2f - 1f, -1f, 1f));
            }

            // the layout is centred on the canvas, which is larger if the resolution changed since it was built
            Vector2 canvasSize = ((RectTransform)root.transform).rect.size;
            if (canvasSize.x <= 0f || canvasSize.y <= 0f) return;
            FindFreeAreas((canvasSize.x - W) / 2f, (canvasSize.y - H) / 2f);
            Framing goal = ViewFraming.Fit(freeAreas, canvasSize.x, canvasSize.y, 1f / m.m11, halfW, halfH);

            float k = viewCam == cam ? 1f - Mathf.Exp(-ViewSpeed * Time.unscaledDeltaTime) : 1f; // the first frame starts in place
            view.x = Mathf.Lerp(view.x, goal.x, k);
            view.y = Mathf.Lerp(view.y, goal.y, k);
            view.scale = Mathf.Lerp(view.scale, goal.scale, k);

            m.m00 *= view.scale;
            m.m11 *= view.scale;
            m.m02 -= view.x - at.x * view.scale; // clip x = m00 x + m02 z over w = -z, so less m02 is further right
            m.m12 -= view.y - at.y * view.scale;
            cam.projectionMatrix = m;
            viewCam = cam;
        }

        /// <summary>What the current step's boxes leave free, moved by (dx, dy).</summary>
        private static void FindFreeAreas(float dx, float dy)
        {
            freeAreas.Clear();
            void Add(float x, float y, float right, float bottom) => freeAreas.Add(new FreeArea(x + dx, y + dy, right - x, bottom - y));
            float left, side = W - ViewGap;
            switch (step)
            {
                case 0: // above the information box, or between it and the roster
                    left = Pad + S1LeftW + ViewGap;
                    Add(left, BodyY, side, NameY - 12f);
                    Add(left, BodyY, S1RightX - 16f - ViewGap, S1Bottom);
                    break;
                case 1: // between the weapon list and the weapon display, or under the display
                    left = WListX + WListW + ViewGap;
                    Add(left, BodyY, DispX - ViewGap, BodyY + BodyH);
                    Add(left, BodyY + DispH + ViewGap, side, BodyY + BodyH);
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
            if (ReferenceEquals(viewCam, null)) return;
            if (viewCam != null)
            {
                if (menu != null && menu.isActiveAndEnabled && GameplayUI.GameIsPaused && CameraStateManager.cameraMode == CameraMode.selection) return;
                viewCam.ResetProjectionMatrix();
            }
            viewCam = null;
        }
    }
}

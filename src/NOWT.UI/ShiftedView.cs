using System.Collections.Generic;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Shows an aircraft or another unit in the part of the screen a menu leaves free. Only the camera's projection changes (shifted, and
    /// smaller when the unit wouldn't fit): the game keeps moving the camera itself, so turning and tilting work as
    /// ever and it can't end up in a wall. Used by the hangar and the encyclopedia.
    /// </summary>
    internal sealed class ShiftedView
    {
        private const float Speed = 6f; // about a third of a second from one place to the next
        private Camera cam; // the camera whose projection is ours at the moment
        private Unit last;
        private Framing now;
        private float shownAt;
        private bool strayed;

        public bool Active => !ReferenceEquals(cam, null);

        /// <summary>Call once a frame, after the game has moved the camera. Without a unit the view is only moved.</summary>
        public void Place(Camera camera, Unit unit, List<FreeArea> free, Vector2 canvas)
        {
            camera.ResetProjectionMatrix();
            Matrix4x4 m = camera.projectionMatrix;

            Vector2 at = Vector2.zero; // where the unit is in the game's own picture, -1 to 1
            float halfW = 0.01f, halfH = 0.01f;
            if (unit != null && unit.definition != null)
            {
                // zoomed in, the picture keeps the size it has from the game's distance: the wheel must not be undone here
                Vector3 pos = ViewZoom.Focus(unit), eye = camera.transform.position;
                float closer = ViewZoom.Closer;
                UnitDefinition d = unit.definition;
                ViewFraming.Need(d.length, d.width, d.height, Vector3.Distance(eye, pos) / closer, (eye.y - pos.y) / closer, out halfW, out halfH);
                Vector3 p = camera.WorldToViewportPoint(pos);
                if (p.z > 0f) at = new Vector2(HangarOrbit.Shift(p.x * 2f - 1f), HangarOrbit.Shift(p.y * 2f - 1f));
            }
            Framing goal = ViewFraming.Fit(free, canvas.x, canvas.y, 1f / m.m11, halfW, halfH);

            // the first frame and every new unit start in place; only a change of the free area is eased
            bool same = cam == camera && ReferenceEquals(last, unit);
            last = unit;
            float k = same ? 1f - Mathf.Exp(-Speed * Time.unscaledDeltaTime) : 1f;
            now.x = Mathf.Lerp(now.x, goal.x, k);
            now.y = Mathf.Lerp(now.y, goal.y, k);
            now.scale = Mathf.Lerp(now.scale, goal.scale, k);

            m.m00 *= now.scale;
            m.m11 *= now.scale;
            m.m02 -= now.x - at.x * now.scale; // clip x = m00 x + m02 z over w = -z, so less m02 is further right
            m.m12 -= now.y - at.y * now.scale;
            camera.projectionMatrix = m;
            cam = camera;
            Watch(unit, same, at, camera.fieldOfView);
        }

        /// <summary>
        /// Logs a view that doesn't hold still in the second after a new unit, once for each: nothing but the menu's free
        /// area should change it, so another mod is moving the camera.
        /// </summary>
        private void Watch(Unit unit, bool same, Vector2 at, float fieldOfView)
        {
            if (!same) { shownAt = Time.unscaledTime; strayed = false; }
            if (strayed || unit == null || unit.definition == null || Time.unscaledTime - shownAt > 1f) return;
            if (Mathf.Abs(at.x) < HangarOrbit.MaxShift && Mathf.Abs(at.y) < HangarOrbit.MaxShift && now.scale > 0.7f) return;
            strayed = true;
            Plugin.Log.LogInfo($"View of {unit.definition.unitName} strays {Time.unscaledTime - shownAt:F2} s after it was shown: off centre by ({at.x:F2}, {at.y:F2}), " +
                $"picture size {now.scale:F2}, field of view {fieldOfView:F1}, {Vector3.Distance(cam.transform.position, unit.transform.position):F1} m away.");
        }

        /// <summary>Gives the camera its own projection back.</summary>
        public void Release()
        {
            if (cam != null) cam.ResetProjectionMatrix();
            cam = null;
            last = null;
        }
    }
}

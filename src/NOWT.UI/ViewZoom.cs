using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The mouse wheel brings the encyclopedia's and the hangar's camera closer to the model. The game still turns and
    /// tilts its camera; after that, this moves it along the line to the model, so it can't get below the ground or into
    /// a wall. Over a list the wheel scrolls as before. Every new unit starts at the game's own distance.
    /// </summary>
    internal static class ViewZoom
    {
        private const float Speed = 10f; // the picture follows the wheel within about a third of a second

        private static Unit unit;
        private static float goal = 1f, zoom = 1f;
        private static Vector3 middle, half; // of the unit, in its own axes
        private static Camera cam;           // the camera whose near plane is ours at the moment
        private static bool failed;

        /// <summary>The camera's distance now over the game's: 1 while not zoomed.</summary>
        public static float Closer { get; private set; } = 1f;

        /// <summary>What the view centres on: the unit's own origin, its middle when zoomed in.</summary>
        public static Vector3 Focus(Unit of) => of != unit || zoom >= 1f ? of.transform.position
            : Vector3.Lerp(Middle, of.transform.position, zoom);

        private static Vector3 Middle => unit.transform.TransformPoint(middle);

        /// <summary>Call after the game has placed its camera for this frame. gameTarget is the point it looks at.</summary>
        public static void Apply(CameraStateManager csm, Unit of, Vector3 gameTarget)
        {
            if (failed) return;
            try { Move(csm, of, gameTarget); }
            catch (Exception e)
            {
                failed = true;
                Release();
                Plugin.Log.LogError($"View zoom error, no zoom for this session: {e}");
            }
        }

        private static void Move(CameraStateManager csm, Unit of, Vector3 gameTarget)
        {
            if (of == null || of.definition == null) { Release(); return; }
            if (of != unit)
            {
                Release();
                unit = of;
                Measure();
            }
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f && Cursor.visible && MenuClicks.OverWorld(Input.mousePosition)) goal = ZoomMath.Step(goal, wheel);
            zoom = Mathf.Lerp(zoom, goal, 1f - Mathf.Exp(-Speed * Time.unscaledDeltaTime));
            if (goal >= 1f && zoom > 0.999f) zoom = 1f;
            if (zoom >= 1f)
            {
                Closer = 1f;
                RestoreNear();
                return;
            }

            Transform eye = csm.transform;
            Vector3 centre = Vector3.Lerp(Middle, gameTarget, zoom), line = eye.position - centre;
            float gameDistance = line.magnitude;
            if (gameDistance < 0.01f) return;
            Vector3 way = unit.transform.InverseTransformDirection(line);
            float surface = ZoomMath.Surface(way.x, way.y, way.z, half.x, half.y, half.z);
            float closest = ZoomMath.Closest(surface, 2f * Mathf.Min(half.x, Mathf.Min(half.y, half.z)), gameDistance);
            float distance = ZoomMath.Distance(zoom, closest, gameDistance);
            Vector3 at = centre + line * (distance / gameDistance);
            eye.SetPositionAndRotation(at, Quaternion.LookRotation(centre - at, Vector3.up));
            Closer = distance / gameDistance;
            cam = csm.mainCamera;
            cam.nearClipPlane = ZoomMath.Near(distance - surface);
        }

        /// <summary>Back to the game's own distance, at once.</summary>
        public static void Release()
        {
            unit = null;
            goal = zoom = Closer = 1f;
            RestoreNear();
        }

        private static void RestoreNear()
        {
            if (cam != null) cam.nearClipPlane = ZoomMath.GameNear;
            cam = null;
        }

        // ---------- the unit ----------

        /// <summary>
        /// The unit's middle, from its meshes: its origin can be anywhere, at a building's foot for example. The sizes are
        /// the game's own. A mesh much larger than the unit (an effect, a radar's reach) doesn't count.
        /// </summary>
        private static void Measure()
        {
            UnitDefinition d = unit.definition;
            half = Vector3.Max(new Vector3(d.width, d.height, d.length) * 0.5f, Vector3.one * 0.05f);
            float most = 1.5f * Mathf.Max(d.width, Mathf.Max(d.height, d.length));
            var box = new Bounds();
            bool any = false;
            foreach (Renderer r in unit.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                Bounds b = r.bounds;
                if (Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) > most) continue;
                Vector3 p = unit.transform.InverseTransformPoint(b.center);
                if (!any) { box = new Bounds(p, Vector3.zero); any = true; }
                Matrix4x4 m = r.transform.localToWorldMatrix;
                Bounds own = r.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                    box.Encapsulate(unit.transform.InverseTransformPoint(m.MultiplyPoint3x4(own.center + Vector3.Scale(own.extents, corner))));
                }
            }
            // far off means meshes that stand beside the unit: its own origin is the better guess then
            middle = any && box.center.magnitude <= most * 0.5f ? box.center : Vector3.zero;
        }
    }

    [HarmonyPatch(typeof(CameraEncyclopediaState), "MoveCamera")]
    internal static class EncyclopediaZoomPatch
    {
        private static void Postfix(CameraStateManager cam)
        {
            EncyclopediaBrowser browser = SceneSingleton<EncyclopediaBrowser>.i;
            Unit unit = browser != null && browser.spawnedUnitObject != null ? browser.GetSpawnedUnit() : null;
            if (unit == null || !EncyclopediaAircraft.Visible && !EncyclopediaUnits.Visible) { ViewZoom.Release(); return; }
            ViewZoom.Apply(cam, unit, unit.transform.position - unit.definition.spawnOffset * 0.5f);
        }
    }

    [HarmonyPatch(typeof(CameraSelectionState), "MoveCamera")]
    internal static class HangarZoomPatch
    {
        private static void Postfix(CameraStateManager cam, Transform ___target)
        {
            Unit unit = HangarScreen.Wanted && ___target != null ? ___target.GetComponent<Unit>() : null;
            if (unit == null) { ViewZoom.Release(); return; }
            ViewZoom.Apply(cam, unit, unit.transform.position);
        }
    }

    /// <summary>
    /// The game draws the first-person cockpit with a second camera over the main one: only what belongs to a cockpit, up
    /// to 5 m away. Every view outside the cockpit has it off, but the encyclopedia leaves it on. Nobody sees that from the
    /// game's own distance. Zoomed in, it drew the aircraft's cockpit a second time, and beside the first one, because
    /// ShiftedView moves only the main camera's picture.
    /// </summary>
    [HarmonyPatch(typeof(CameraEncyclopediaState), nameof(CameraEncyclopediaState.EnterState))]
    internal static class EncyclopediaCockpitCameraPatch
    {
        private static void Postfix(CameraStateManager cam)
        {
            if (cam.cockpitCamRender != null) cam.cockpitCamRender.enabled = false;
        }
    }

    /// <summary>The next view gets the camera as the game expects it.</summary>
    [HarmonyPatch]
    internal static class LeaveZoomPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CameraEncyclopediaState), nameof(CameraEncyclopediaState.LeaveState));
            yield return AccessTools.Method(typeof(CameraSelectionState), nameof(CameraSelectionState.LeaveState));
        }

        private static void Postfix() => ViewZoom.Release();
    }
}

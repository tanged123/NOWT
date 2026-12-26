using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The names of the objectives on the full-screen map (M). The game writes each one over its marker, so those of
    /// markers close together are printed over each other, and over the airbases. Here each takes the shortest way clear of
    /// the markers, the airbases by them and the names before it.
    /// </summary>
    [HarmonyPatch(typeof(ObjectiveMarkerManager), "UpdateObjectiveMarkers")]
    internal static class MapObjectiveLabels
    {
        private const float IconPart = 0.5f; // how much of a marker's square its picture fills

        private static readonly AccessTools.FieldRef<ObjectiveMarker, Text> NameOf = AccessTools.FieldRefAccess<ObjectiveMarker, Text>("objName");
        private static readonly List<ScreenRect> taken = new List<ScreenRect>();
        private static readonly Vector3[] corners = new Vector3[4];
        private static bool failed;

        private static void Postfix(List<ObjectiveMarker> ___objectiveMarkers)
        {
            if (failed || !DynamicMap.mapMaximized) return;
            try { Place(___objectiveMarkers); }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogWarning($"Map: objective names stay where the game puts them: {e.Message}");
            }
        }

        private static void Place(List<ObjectiveMarker> markers)
        {
            float scale = Screen.height / 1080f;
            taken.Clear();
            foreach (ObjectiveMarker m in markers)
            {
                if (m == null || !m.shown || m.markerImg == null) continue;
                m.markerImg.rectTransform.GetWorldCorners(corners);
                Vector3 middle = (corners[0] + corners[2]) / 2f, half = (corners[2] - corners[0]) / 2f * IconPart;
                taken.Add(Box(middle - half, middle + half, scale));
            }
            int pins = taken.Count;
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (map != null && pins > 0)
            {
                foreach (AirbaseMapIcon icon in SpawnScreen.AirbaseIconsRef(map).Values) AddBase(icon, pins, scale);
                AddBase(SpawnScreen.AirIcon, pins, scale);
            }
            foreach (ObjectiveMarker m in markers)
            {
                if (m == null || !m.shown || m.markerImg == null) continue;
                Text name = NameOf(m);
                if (name == null || !name.enabled || string.IsNullOrEmpty(name.text)) continue;
                RectTransform rt = name.rectTransform;
                rt.localPosition = new Vector3(0f, m.markerImg.rectTransform.sizeDelta.x, 0f); // where the game puts it, once
                Written(name, out Vector2 min, out Vector2 max);
                ScreenRect box = Box(rt.TransformPoint(min), rt.TransformPoint(max), scale);
                LabelRoom.Move(box, taken, Screen.width / scale, 1080f, out float dx, out float dy);
                taken.Add(box.Moved(dx, dy));
                if (dx != 0f || dy != 0f) rt.position += new Vector3(dx * scale, -dy * scale, 0f);
            }
        }

        /// <summary>An airbase's disc, if it is near enough to a marker to matter to its name.</summary>
        private static void AddBase(MapIcon icon, int pins, float scale)
        {
            const float Near = 150f; // board pixels
            if (icon == null || !icon.isActiveAndEnabled || icon.iconImage == null || !icon.iconImage.enabled) return;
            icon.iconImage.rectTransform.GetWorldCorners(corners);
            ScreenRect disc = Box(corners[0], corners[2], scale);
            for (int i = 0; i < pins; i++)
                if (disc.Touches(taken[i], Near)) { taken.Add(disc); return; }
        }

        /// <summary>From screen pixels (y up) to board pixels (y down).</summary>
        private static ScreenRect Box(Vector3 min, Vector3 max, float scale) =>
            new ScreenRect(min.x / scale, max.x / scale, (Screen.height - max.y) / scale, (Screen.height - min.y) / scale);

        /// <summary>The part of the text's box that it fills, in the box's own units.</summary>
        private static void Written(Text text, out Vector2 min, out Vector2 max)
        {
            Rect r = text.rectTransform.rect;
            var size = new Vector2(text.horizontalOverflow == HorizontalWrapMode.Wrap ? Mathf.Min(text.preferredWidth, r.width) : text.preferredWidth,
                text.verticalOverflow == VerticalWrapMode.Truncate ? Mathf.Min(text.preferredHeight, r.height) : text.preferredHeight);
            Vector2 anchor = Text.GetTextAnchorPivot(text.alignment); // the point of the box the text hangs from
            min = new Vector2(Mathf.Lerp(r.xMin, r.xMax, anchor.x) - size.x * anchor.x, Mathf.Lerp(r.yMin, r.yMax, anchor.y) - size.y * anchor.y);
            max = min + size;
        }
    }
}

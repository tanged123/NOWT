using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The names of the objectives on the full-screen map (M). The game writes each one over its marker, so those of
    /// markers close together are printed over each other, and over the airbases. Here each takes the shortest way clear of
    /// the markers, the airbases, vehicles and ships by them and the names before it. Pins and names are drawn a little
    /// smaller than the game's, and a short name stays on one line, so they cover less of the units around them. The words are in
    /// the menus' font.
    /// </summary>
    [HarmonyPatch(typeof(ObjectiveMarkerManager), "UpdateObjectiveMarkers")]
    internal static class MapObjectiveLabels
    {
        private const float Size = 0.8f; // of the game's pin and name
        private const int OneLine = 40; // letters
        private const int MostUnits = 80; // around one name
        private const float SameCrowd = 8f; // board pixels between units that count as one piece
        private const float IconPart = 0.5f; // how much of a marker's square its picture fills

        private static readonly AccessTools.FieldRef<ObjectiveMarker, Text> NameOf = AccessTools.FieldRefAccess<ObjectiveMarker, Text>("objName");
        private static readonly List<ScreenRect> taken = new List<ScreenRect>();
        private static readonly List<MapIcon> units = new List<MapIcon>();
        private static readonly List<ScreenRect> unitBoxes = new List<ScreenRect>();
        private static float nextLook;
        /// <summary>Where Theater Command draws a group of vehicles as one row of shapes, in screen pixels (y up).</summary>
        private static Func<List<Rect>> groups;
        private static bool lookedForGroups;
        private static readonly Vector3[] corners = new Vector3[4];
        private static bool failed;

        private static void Postfix(List<ObjectiveMarker> ___objectiveMarkers, bool __runOriginal)
        {
            if (!__runOriginal) return; // NO_Optimisation lets the game do this only twice a second
            Update(___objectiveMarkers);
        }

        private static void Update(List<ObjectiveMarker> markers)
        {
            if (failed) return;
            try
            {
                foreach (ObjectiveMarker m in markers) if (m != null) Write(NameOf(m));
                if (DynamicMap.mapMaximized) Place(markers);
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogWarning($"Map: objective names stay where the game puts them: {e.Message}");
            }
        }

        /// <summary>
        /// While the map zooms, NO_Optimisation gives the markers the game's size between two of the game's own updates.
        /// Last, so that ours is the size that shows.
        /// </summary>
        [HarmonyPatch(typeof(ObjectiveMarkerManager), "Update")]
        private static class KeepSize
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(List<ObjectiveMarker> ___objectiveMarkers)
            {
                if (failed || !DynamicMap.mapMaximized) return;
                float size = MarkerScale();
                foreach (ObjectiveMarker m in ___objectiveMarkers)
                {
                    if (m == null || !m.shown || Mathf.Approximately(m.transform.localScale.x, size)) continue;
                    MapObjectiveLabels.Update(___objectiveMarkers);
                    return;
                }
            }
        }

        /// <summary>The scale that keeps a marker one size on the screen at every zoom.</summary>
        private static float MarkerScale()
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            float zoom = map == null || map.mapImage == null ? 1f : map.mapImage.transform.localScale.x;
            return zoom > 0f ? Size / zoom : Size;
        }

        private static readonly Dictionary<Text, TextMeshProUGUI> written = new Dictionary<Text, TextMeshProUGUI>();

        /// <summary>
        /// Writes a name in NOWT's font. The game's label can't: a font made from a file has no letters for that older
        /// kind of text. So the game's turns clear and keeps the place, and a label inside it shows the words.
        /// </summary>
        private static void Write(Text name)
        {
            if (name == null) return;
            if (!written.TryGetValue(name, out TextMeshProUGUI words) || words == null)
            {
                foreach (Text gone in written.Keys.Where(t => t == null).ToList()) written.Remove(gone);
                words = HudB.Words(name.transform, "Words", name.fontSize, Hanging(name.alignment));
                words.richText = false; // names from the mission
                Ui.Fill(words.rectTransform);
                written[name] = words;
                name.color = HudB.WithAlpha(name.color, 0f);
            }
            if (words.enabled != name.enabled) words.enabled = name.enabled;
            if (!name.enabled) return;
            Ui.SetText(words, name.text);
            bool wrap = name.text.Length > OneLine;
            if (words.enableWordWrapping != wrap) words.enableWordWrapping = wrap;
        }

        private static TextAlignmentOptions Hanging(TextAnchor a)
        {
            Vector2 at = Text.GetTextAnchorPivot(a);
            return at.y > 0.75f ? TextAlignmentOptions.Top : at.y < 0.25f ? TextAlignmentOptions.Bottom : TextAlignmentOptions.Center;
        }

        private static void Place(List<ObjectiveMarker> markers)
        {
            float scale = Screen.height / 1080f;
            Vector3 size = Vector3.one * MarkerScale();
            taken.Clear();
            foreach (ObjectiveMarker m in markers)
            {
                if (m == null || !m.shown || m.markerImg == null) continue;
                m.transform.localScale = size; // set, never multiplied: this may run twice on the same marker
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
            FindUnits(map, scale);
            foreach (ObjectiveMarker m in markers)
            {
                if (m == null || !m.shown || m.markerImg == null) continue;
                Text name = NameOf(m);
                if (name == null || !name.enabled || string.IsNullOrEmpty(name.text)) continue;
                name.horizontalOverflow = name.text.Length <= OneLine ? HorizontalWrapMode.Overflow : HorizontalWrapMode.Wrap;
                RectTransform rt = name.rectTransform;
                rt.localPosition = new Vector3(0f, m.markerImg.rectTransform.sizeDelta.x, 0f); // where the game puts it, once
                Written(name, out Vector2 min, out Vector2 max);
                ScreenRect box = Box(rt.TransformPoint(min), rt.TransformPoint(max), scale);
                int fixedCount = taken.Count;
                AddUnits(box);
                LabelRoom.Move(box, taken, Screen.width / scale, 1080f, out float dx, out float dy);
                taken.RemoveRange(fixedCount, taken.Count - fixedCount);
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

        /// <summary>Where the vehicles' and ships' icons are. Which icons those are is looked up once a second.</summary>
        private static void FindUnits(DynamicMap map, float scale)
        {
            unitBoxes.Clear();
            if (map == null) return;
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + 1f;
                units.Clear();
                foreach (MapIcon icon in map.mapIcons)
                    if (icon is UnitMapIcon mark && mark.unit is Ship or GroundVehicle) units.Add(icon);
            }
            foreach (MapIcon icon in units)
            {
                if (icon == null || !icon.isActiveAndEnabled || icon.iconImage == null || !icon.iconImage.enabled) continue;
                if (icon.iconImage.canvasRenderer.GetAlpha() == 0f) continue; // stands for a group, which is drawn over it
                icon.iconImage.rectTransform.GetWorldCorners(corners); // turned with the unit, so in any order
                Vector3 min = Vector3.Min(Vector3.Min(corners[0], corners[1]), Vector3.Min(corners[2], corners[3]));
                Vector3 max = Vector3.Max(Vector3.Max(corners[0], corners[1]), Vector3.Max(corners[2], corners[3]));
                if (max.x - min.x < 1f) continue; // in a group, which is drawn elsewhere
                unitBoxes.Add(Box(min, max, scale));
            }
            FindGroups(scale);
        }

        private static void FindGroups(float scale)
        {
            if (!lookedForGroups)
            {
                lookedForGroups = true;
                Type rows = LoadedTypes.Find("GroundControlRts.CommanderMapBlocks");
                MethodInfo areas = rows == null ? null : AccessTools.Method(rows, "ScreenAreas", Type.EmptyTypes);
                if (areas != null) groups = (Func<List<Rect>>)Delegate.CreateDelegate(typeof(Func<List<Rect>>), areas, false);
            }
            if (groups == null) return;
            try
            {
                foreach (Rect row in groups()) unitBoxes.Add(Box(row.min, row.max, scale));
            }
            catch (Exception e)
            {
                groups = null;
                Plugin.Log.LogWarning($"Map: names don't keep clear of Theater Command's groups: {e.Message}");
            }
        }

        private static void AddUnits(ScreenRect name)
        {
            const float Near = 60f; // board pixels
            int before = taken.Count;
            foreach (ScreenRect unit in unitBoxes)
            {
                if (!name.Touches(unit, Near)) continue;
                taken.Add(unit);
                if (taken.Count - before == MostUnits) break;
            }
            LabelRoom.Join(taken, before, SameCrowd);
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

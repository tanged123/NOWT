using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.MissionEditorScripts.Buttons;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Where the restyled mission editor (<see cref="EditorLook"/>) also moves things: the strip at the top is as low as
    /// NOWT's others and has words instead of buttons, windows keep their distance from the screen's edges, the unit
    /// window begins with the unit's name, the unit browser's filters are whole words, and any number of maps fits the File
    /// window. Sizes are the editor's own canvas, 1080 high. A part that a game update renames is left as it is.
    /// </summary>
    internal static class EditorLayout
    {
        public const float Strip = Compact.Strip * Compact.Scale, Edge = Compact.Edge * Compact.Scale;
        private const float PanelPadding = 5f; // the game's own, around what stands at the left

        private static readonly Dictionary<string, string> filterWords = new Dictionary<string, string>
        {
            ["AircraftToggle"] = "Air", ["MissileToggle"] = "Missile", ["VehicleToggle"] = "Ground", ["BuildingToggle"] = "Building",
            ["ShipToggle"] = "Ship", ["SceneryToggle"] = "Scenery", ["MiscToggle"] = "Other", ["AllUnitsToggle"] = "All",
            ["MapUnitsToggle"] = "Map", ["NeutralToggle"] = "None", ["ResetFiltersButton"] = "Reset", ["SelectFilteredButton"] = "Select"
        };

        public static void Apply(Transform editor)
        {
            TopBar(editor.Find("TopBar"));
            Place(editor.Find("Handle Settings"), -Edge, -Strip - Edge);
            Place(editor.Find("HintBox"), -Edge, -Strip - Edge - 62f); // under the tools
            Place(editor.Find("UnitBrower"), -Edge, Edge);             // the game's spelling
            if (editor.Find("Panels") is Transform panels)
            {
                if (panels.Find("LeftPanel") is RectTransform left)
                {
                    left.anchoredPosition = new Vector2(Edge - PanelPadding, -Strip / 2f);
                    left.sizeDelta = new Vector2(left.sizeDelta.x, -Strip - 2f * (Edge - PanelPadding));
                }
                foreach (string name in new[] { "FullScreenPanel", "MissionSettngsTabs" }) // the game's spelling
                    if (panels.Find(name) is RectTransform full)
                    {
                        full.anchoredPosition = new Vector2(0f, -Strip / 2f);
                        full.sizeDelta = new Vector2(0f, -Strip);
                    }
            }
            foreach (Selectable s in editor.GetComponentsInChildren<Selectable>(true))
            {
                if (!filterWords.TryGetValue(s.name, out string word) || !(s.GetComponentInChildren<TextMeshProUGUI>(true) is TextMeshProUGUI label)) continue;
                label.text = word;
                label.enableWordWrapping = false;
            }
        }

        private static void Place(Transform t, float x, float y)
        {
            if (t is RectTransform rt) rt.anchoredPosition = new Vector2(x, y);
        }

        // ---------- the strip ----------

        private static void TopBar(Transform bar)
        {
            if (bar == null) return;
            Height(bar);
            if (bar.TryGetComponent(out Image back)) back.color = S.Panel;
            foreach (string part in new[] { "SubmenuIcons", "Middle", "TopRightPanel" }) Height(bar.Find(part));
            if (bar.Find("SubmenuIcons") is Transform words)
                foreach (Button b in words.GetComponentsInChildren<Button>(true)) Word(b);
            if (bar.Find("Middle") is Transform middle && middle.GetComponentInChildren<TextMeshProUGUI>(true) is TextMeshProUGUI mission)
            {
                Height(mission.transform);
                mission.color = S.White;
            }
            if (!(bar.Find("TopRightPanel") is Transform right)) return;
            foreach (Transform child in right)
            {
                Height(child);
                Button b = child.name == "FileDropdownButton" ? child.Find("FileButton")?.GetComponent<Button>() : child.GetComponent<Button>();
                if (b == null || b.image == null) continue;
                bool play = child.name == "PlayButton"; // what the editor leads to
                b.image.color = play ? S.Gold : S.Panel;
                if (!play || !(b.GetComponentInChildren<TextMeshProUGUI>(true) is TextMeshProUGUI label)) continue;
                label.color = S.Ink;
                label.fontStyle |= FontStyles.UpperCase;
            }
            if (right.Find("FileDropdownButton/SubMenu") is RectTransform menu) menu.anchoredPosition = new Vector2(0f, -Strip);
        }

        private static void Height(Transform t)
        {
            if (t is RectTransform rt) rt.sizeDelta = new Vector2(rt.sizeDelta.x, Strip);
        }

        /// <summary>A button of the strip becomes its word; the one of the open window is white (<see cref="Lit"/>).</summary>
        private static void Word(Button b)
        {
            Height(b.transform);
            if (b.image != null) b.image.color = Color.clear;
            TextMeshProUGUI word = null;
            foreach (Transform child in b.transform)
            {
                bool keep = child.TryGetComponent(out TextMeshProUGUI t) && !t.font.name.StartsWith("Material");
                child.gameObject.SetActive(keep);
                if (keep) word = t;
            }
            if (word == null) return;
            if (b.name == "UnitBrowserButton") word.text = "Units"; // it had only an icon
            S.SetFace(word, Fc.TextMedium);
            word.fontSize = 17f;
            word.color = S.Dim;
            word.enableWordWrapping = false;
            word.rectTransform.sizeDelta = new Vector2(Mathf.Ceil(S.Width(word)) + 2f, Strip);
            b.targetGraphic = word; // the pointer lights the word
        }

        public static void Lit(HighlightButton b, bool on)
        {
            if (b.TryGetComponent(out Button button) && button.targetGraphic is TextMeshProUGUI word) word.color = on ? S.White : S.Dim;
        }

        // ---------- windows that are made anew each time ----------

        /// <summary>The unit's name first, and what is done with the whole unit last.</summary>
        public static void UnitWindow(TextMeshProUGUI title, Button copy)
        {
            if (title != null)
            {
                title.transform.parent.SetAsFirstSibling();
                title.horizontalAlignment = HorizontalAlignmentOptions.Left;
                title.margin = new Vector4(10f, 0f, 10f, 0f);
            }
            if (copy != null) copy.transform.parent.SetAsLastSibling();
        }

        private const float MapsW = 420f, MapsH = 200f, MapGap = 6f; // the room under "Map"

        /// <summary>The File window's maps in rows, in tiles that fit however many there are: mods add some.</summary>
        public static void Maps(RectTransform maps)
        {
            if (maps == null) return;
            GridLayoutGroup grid = maps.GetComponent<GridLayoutGroup>();
            if (grid == null)
            {
                if (maps.TryGetComponent(out LayoutGroup row)) Object.DestroyImmediate(row); // an object can have only one
                grid = maps.gameObject.AddComponent<GridLayoutGroup>();
            }
            int count = 0;
            foreach (Transform t in maps)
                if (t.gameObject.activeSelf) count++;
            (int perRow, float w, float h) = EditorPaint.Tiles(count, MapsW, MapsH, MapGap, 1f);
            float size = Mathf.Min(160f, Mathf.Floor(Mathf.Min(w, h)));
            grid.cellSize = new Vector2(size, size);
            grid.spacing = new Vector2(MapGap, MapGap);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = perRow;
            foreach (TextMeshProUGUI name in maps.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                name.enableAutoSizing = true;
                name.fontSizeMin = 10f;
                name.fontSizeMax = 18f;
            }
        }

        [HarmonyPatch(typeof(HighlightButton), nameof(HighlightButton.Highlight))]
        private static class HighlightPatch
        {
            private static void Postfix(HighlightButton __instance, bool highlight) { if (EditorLook.On) Lit(__instance, highlight); }
        }

        [HarmonyPatch(typeof(UnitPanel), "Awake")]
        private static class UnitPanelPatch
        {
            private static void Postfix(TextMeshProUGUI ___titleText, Button ___copyButton) { if (EditorLook.On) UnitWindow(___titleText, ___copyButton); }
        }

        /// <summary>Each time the page opens, after any mod has added its maps.</summary>
        [HarmonyPatch(typeof(MissionEditorNewMenuV2), "OnEnable")]
        private static class NewMenuPatch
        {
            private static void Prefix(RectTransform ___mapListParent) => Maps(___mapListParent);
        }
    }
}

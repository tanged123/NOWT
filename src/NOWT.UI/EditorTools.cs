using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// The mission editor's two sets of small switches, as words like the strip above them: the tools at the top right
    /// (they mixed two kinds of icons, orange letters and words) and the filters of the list of placed units. A word is
    /// white while it is on, else dim. The switches themselves stay the game's.
    /// </summary>
    internal static class EditorTools
    {
        private const float LineH = 30f, Gap = 14f, TextSize = 16f;
        private const float BrowserW = 460f, BrowserPad = 16f, BrowserIn = BrowserW - 2f * BrowserPad, RowH = 28f;

        /// <summary>
        /// The tools' names in the game and here, left to right. Short, because beside an open window a 4:3 screen has less
        /// than 1000 left for them; the game's own hint under the pointer says the rest.
        /// </summary>
        private static readonly Dictionary<string, string> tools = new Dictionary<string, string>
        {
            ["Select Button"] = "Select", ["Position Button"] = "Move", ["RotationButton"] = "Rotate",
            ["World Button"] = "World", ["Local Button"] = "Local",
            ["GroupRotationCenter"] = "Group", ["GroupRotationLocal"] = "Single",
            ["CameraClippingButton"] = "Clip", ["TerrainFollowButton"] = "Follow ground",
            ["PositionSnapButton"] = "Snap", ["AngleSnapbutton"] = "Angle", ["HintToggle"] = "Help"
        };

        private static readonly Dictionary<Component, TextMeshProUGUI> words = new Dictionary<Component, TextMeshProUGUI>();

        public static void Apply(Transform editor)
        {
            words.Clear();
            if (editor.Find("Handle Settings/Transform Mode Panel") is Transform row) Tools(editor, row);
            if (editor.GetComponentInChildren<UnitBrowser>(true) is UnitBrowser browser) BrowserRow(browser);
        }

        private static void Light(Component of, bool on)
        {
            if (of != null && words.TryGetValue(of, out TextMeshProUGUI word) && word != null) word.color = on ? S.White : S.Dim;
        }

        /// <summary>Turns a switch into its word, as wide as the word; what else it showed goes, its click area stays.</summary>
        private static void Word(Selectable s, string say, float height)
        {
            foreach (Transform child in s.transform) child.gameObject.SetActive(false);
            TextMeshProUGUI label = S.Label(s.transform, "NOWT.Word", Fc.TextMedium, TextSize, S.Dim, 0f, 0f, 0f, 0f, 0f, TextAlignmentOptions.Center);
            Ui.Fill(label.rectTransform);
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            label.text = say;
            if (s.TryGetComponent(out Image plate)) plate.color = Color.clear;
            s.targetGraphic = label;
            words[s] = label;
            var box = (RectTransform)s.transform;
            box.sizeDelta = new Vector2(box.sizeDelta.x, height);
            if (!s.TryGetComponent(out LayoutElement size)) size = s.gameObject.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = Mathf.Ceil(S.Width(label)) + 2f;
            size.minHeight = height;
            size.flexibleWidth = 0f;
        }

        // ---------- the tools ----------

        private static void Tools(Transform editor, Transform row)
        {
            if (row.parent.TryGetComponent(out LayoutGroup panel)) panel.padding = new RectOffset(16, 16, 6, 6);
            if (row.TryGetComponent(out HorizontalLayoutGroup line)) { line.spacing = Gap; line.childAlignment = TextAnchor.MiddleLeft; }
            var fields = new List<(Transform field, Transform after)>();
            foreach (Transform child in row)
            {
                if (child.name.StartsWith("Spacer"))
                {
                    if (child.TryGetComponent(out LayoutElement space)) { space.minWidth = Gap; space.minHeight = LineH; }
                    ((RectTransform)child).sizeDelta = new Vector2(0f, LineH);
                    continue;
                }
                if (!tools.TryGetValue(child.name, out string say) || !child.TryGetComponent(out Selectable s)) continue;
                foreach (Transform part in child)
                    if (part.Find("Fields") != null || part.name.StartsWith("FIeld")) fields.Add((part, child)); // the game's spelling
                if (child.Find("keybindHint") is Transform hint && hint.TryGetComponent(out TextMeshProUGUI key) && key.text.Trim().Length > 0)
                    say += $" {S.DimTag}{key.text.Trim()}</color>";
                bool on = s.TryGetComponent(out Image plate) && plate.color.a > 0f && plate.color == S.ButtonOn;
                Word(s, say, LineH);
                Light(s, on);
            }
            foreach ((Transform field, Transform after) in fields) Beside(field, after);
            if (row.Find("HintToggle") is Transform help && help.TryGetComponent(out Toggle toggle))
            {
                Light(toggle, toggle.isOn);
                toggle.onValueChanged.AddListener(open => Light(toggle, open));
            }
            if (editor.TryGetComponent(out MissionEditor game)) { Clip(game); Follow(game); }
            if (editor.GetComponentInChildren<EditorHandle>(true) is EditorHandle handle) Refresh(handle);
        }

        /// <summary>The step of a snap hung below its button, over the help; now it follows the word while the snap is on.</summary>
        private static void Beside(Transform field, Transform after)
        {
            bool open = field.gameObject.activeSelf;
            field.SetParent(after.parent, false);
            field.SetSiblingIndex(after.GetSiblingIndex() + 1);
            ((RectTransform)field).sizeDelta = new Vector2(0f, 26f);
            if (!field.TryGetComponent(out LayoutElement size)) size = field.gameObject.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = 56f;
            size.flexibleWidth = 0f;
            field.gameObject.SetActive(open);
        }

        private static readonly AccessTools.FieldRef<EditorHandle, Button> SelectMode = AccessTools.FieldRefAccess<EditorHandle, Button>("selectMode");
        private static readonly AccessTools.FieldRef<EditorHandle, Button> MoveMode = AccessTools.FieldRefAccess<EditorHandle, Button>("positionMode");
        private static readonly AccessTools.FieldRef<EditorHandle, Button> TurnMode = AccessTools.FieldRefAccess<EditorHandle, Button>("rotationMode");
        private static readonly AccessTools.FieldRef<EditorHandle, Button> World = AccessTools.FieldRefAccess<EditorHandle, Button>("worldMode");
        private static readonly AccessTools.FieldRef<EditorHandle, Button> Local = AccessTools.FieldRefAccess<EditorHandle, Button>("localMode");
        private static readonly AccessTools.FieldRef<EditorHandle, Button> AsGroup = AccessTools.FieldRefAccess<EditorHandle, Button>("groupCenterMode");
        private static readonly AccessTools.FieldRef<EditorHandle, Button> Alone = AccessTools.FieldRefAccess<EditorHandle, Button>("groupLocalMode");
        private static readonly AccessTools.FieldRef<EditorHandle, Button> Snap = AccessTools.FieldRefAccess<EditorHandle, Button>("positionSnappingButton");
        private static readonly AccessTools.FieldRef<EditorHandle, Button> SnapAngle = AccessTools.FieldRefAccess<EditorHandle, Button>("angleSnappingButton");
        private static readonly AccessTools.FieldRef<MissionEditor, Button> ClipButton = AccessTools.FieldRefAccess<MissionEditor, Button>("cameraClipToggleButton");
        private static readonly AccessTools.FieldRef<MissionEditor, Button> FollowButton = AccessTools.FieldRefAccess<MissionEditor, Button>("terrainFollowToggleButton");

        private static void Clip(MissionEditor e) => Light(ClipButton(e), e.allowCameraClip);
        private static void Follow(MissionEditor e) => Light(FollowButton(e), e.allowTerrainFollowing);

        /// <summary>What is on when the words are made: the game said so before, in colours.</summary>
        private static void Refresh(EditorHandle h)
        {
            int mode = System.Convert.ToInt32(AccessTools.Field(typeof(EditorHandle), "typeLastSelected").GetValue(h));
            int space = System.Convert.ToInt32(AccessTools.Field(typeof(EditorHandle), "space").GetValue(h));
            Light(SelectMode(h), mode == 3);
            Light(MoveMode(h), mode == 0);
            Light(TurnMode(h), mode == 1);
            Light(World(h), space == 0);
            Light(Local(h), space == 1);
            bool group = MultiSelectSelectionDetails.RotationMode == GroupRotationMode.Center;
            Light(AsGroup(h), group);
            Light(Alone(h), !group);
            Light(Snap(h), h.PositionSnapStep > 0f);
            Light(SnapAngle(h), h.AngleSnapStep > 0f);
        }

        [HarmonyPatch(typeof(EditorHandle), "SetButtonColor")]
        private static class TogglePatch
        {
            private static void Postfix(Button button, bool active) { if (EditorLook.On) Light(button, active); }
        }

        [HarmonyPatch(typeof(MissionEditor), nameof(MissionEditor.SetCameraClip))]
        private static class ClipPatch
        {
            private static void Postfix(MissionEditor __instance) { if (EditorLook.On) Clip(__instance); }
        }

        [HarmonyPatch(typeof(MissionEditor), nameof(MissionEditor.SetTerrainFollow))]
        private static class FollowPatch
        {
            private static void Postfix(MissionEditor __instance) { if (EditorLook.On) Follow(__instance); }
        }

        // ---------- the list of placed units ----------

        private static readonly AccessTools.FieldRef<UnitBrowser, Toggle> ShowAll = AccessTools.FieldRefAccess<UnitBrowser, Toggle>("allUnitsToggle");
        private static readonly AccessTools.FieldRef<UnitBrowser, TMP_InputField> Search = AccessTools.FieldRefAccess<UnitBrowser, TMP_InputField>("searchField");
        private static readonly AccessTools.FieldRef<UnitBrowser, TMP_Text> Total = AccessTools.FieldRefAccess<UnitBrowser, TMP_Text>("totalCountText");
        private static readonly AccessTools.FieldRef<UnitBrowser, TMP_Text> Visible = AccessTools.FieldRefAccess<UnitBrowser, TMP_Text>("visibleCountText");
        private static readonly AccessTools.FieldRef<UnitBrowser, Transform> Window = AccessTools.FieldRefAccess<UnitBrowser, Transform>("unitBrowserWindow");
        private static readonly AccessTools.FieldRef<UnitBrowser, Transform> GroundKinds = AccessTools.FieldRefAccess<UnitBrowser, Transform>("vehicleTypeFilterContainer");
        private static readonly AccessTools.FieldRef<UnitBrowser, UnitBrowserRow> RowPrefab = AccessTools.FieldRefAccess<UnitBrowser, UnitBrowserRow>("rowPrefab");

        private static readonly Dictionary<string, string> filters = new Dictionary<string, string>
        {
            ["ResetFiltersButton"] = "Reset", ["SelectFilteredButton"] = "Select all",
            ["AllUnitsToggle"] = "All units", ["MapUnitsToggle"] = "Map units", ["BDFToggle"] = "BDF", ["PALAToggle"] = "PALA", ["NeutralToggle"] = "No side",
            ["AircraftToggle"] = "Aircraft", ["MissileToggle"] = "Missiles", ["VehicleToggle"] = Ground, ["BuildingToggle"] = "Buildings",
            ["ShipToggle"] = "Ships", ["SceneryToggle"] = "Scenery", ["MiscToggle"] = "Other"
        };
        private const string Ground = "Vehicles";

        private static UnitBrowser tidied;

        /// <summary>
        /// The window when it first opens (its texts can't be measured before): a search over its whole width, then the
        /// filters in lines of words. It starts with every unit in the list; the game's starts with only the selected ones,
        /// which is none.
        /// </summary>
        private static void Browser(UnitBrowser browser)
        {
            tidied = browser;
            Transform window = Window(browser);
            if (window.TryGetComponent(out LayoutGroup edge)) edge.padding = new RectOffset((int)BrowserPad, (int)BrowserPad, 12, 12);
            if (window.TryGetComponent(out VerticalLayoutGroup parts)) parts.spacing = 8f;
            if (window.Find("Buttons") is Transform lines)
            {
                if (lines.TryGetComponent(out LayoutElement size)) size.minWidth = BrowserIn;
                if (lines.TryGetComponent(out VerticalLayoutGroup column)) column.spacing = 2f;
                foreach (HorizontalLayoutGroup line in lines.GetComponentsInChildren<HorizontalLayoutGroup>(true))
                {
                    line.spacing = line.transform == GroundKinds(browser) ? 8f : 10f; // ten words there
                    line.childForceExpandWidth = false;
                    line.childAlignment = TextAnchor.MiddleLeft;
                }
                foreach (Selectable s in lines.GetComponentsInChildren<Selectable>(true))
                    if (filters.TryGetValue(s.name, out string say)) Word(s, say, LineH);
            }
            foreach (Transform kind in GroundKinds(browser))
                if (kind.TryGetComponent(out Selectable s)) Word(s, kind.name.Replace("VehicleType_", "").Replace('_', ' '), LineH);

            TMP_InputField search = Search(browser);
            var field = (RectTransform)search.transform;
            field.SetAsFirstSibling();
            field.sizeDelta = new Vector2(field.sizeDelta.x, LineH);
            if (search.TryGetComponent(out LayoutElement wide)) wide.flexibleWidth = 1f;
            if (search.placeholder is TextMeshProUGUI hint) hint.text = "Search name";

            // one line of its own for both counts, see Counts
            Total(browser).gameObject.SetActive(false);
            TMP_Text count = Visible(browser);
            count.transform.SetParent(field.parent.parent, false);
            count.transform.SetAsLastSibling();
            count.color = S.Dim;
            if (window.Find("Unit List/Scroll View") is RectTransform list)
            {
                list.anchorMin = Vector2.zero;
                list.anchorMax = Vector2.one;
                list.offsetMin = list.offsetMax = Vector2.zero;
                if (list.TryGetComponent(out Image box)) box.color = Color.clear;
            }
            ShowAll(browser).isOn = true;
        }

        /// <summary>A row of the list, before any is made.</summary>
        private static void BrowserRow(UnitBrowser browser)
        {
            UnitBrowserRow row = RowPrefab(browser);
            if (row == null) return;
            var rt = (RectTransform)row.transform;
            rt.sizeDelta = new Vector2(BrowserIn, RowH);
            if (row.TryGetComponent(out Image plate)) plate.color = Color.clear;
            if (row.transform.Find("label-focus-button") is RectTransform name) name.sizeDelta = new Vector2(BrowserIn - 80f, RowH);
            if (!(row.transform.Find("selection-toggle") is RectTransform tick)) return;
            tick.sizeDelta = new Vector2(18f, 18f);
            foreach (Image part in tick.GetComponentsInChildren<Image>(true)) part.color = part.transform == tick ? S.Dim : S.White; // both were green
        }

        /// <summary>What the game's rebuild of the list leaves to show: which filters are on, and how many units they leave.</summary>
        private static void Filters(UnitBrowser browser, int shown, int all)
        {
            bool others = false, ground = false, partly = false;
            foreach (Toggle t in Window(browser).GetComponentsInChildren<Toggle>(true))
            {
                if (!words.ContainsKey(t)) continue;
                Light(t, t.isOn);
                bool isKind = t.transform.parent.name == "row3";
                if (isKind && filters.TryGetValue(t.name, out string word) && word == Ground) ground = t.isOn;
                else if (isKind) others |= t.isOn;
                else if (t.transform.parent == GroundKinds(browser)) partly |= !t.isOn;
            }
            foreach (Button b in Window(browser).GetComponentsInChildren<Button>(true))
                if (words.ContainsKey(b)) Light(b, true);
            GroundKinds(browser).gameObject.SetActive(ground && (!others || partly)); // ten more words only when they are asked for
            Visible(browser).text = $"{shown} of {all} units";
        }

        /// <summary>The game's reset goes back to showing only the selected units, which looks like an empty list.</summary>
        [HarmonyPatch(typeof(UnitBrowser), nameof(UnitBrowser.ResetFilters))]
        private static class ResetPatch
        {
            private static void Postfix(UnitBrowser __instance) { if (EditorLook.On) ShowAll(__instance).isOn = true; }
        }

        [HarmonyPatch(typeof(UnitBrowser), nameof(UnitBrowser.Rebuild))]
        private static class BrowserPatch
        {
            private static void Postfix(UnitBrowser __instance, List<SavedUnit> ___visibleSavedUnits, List<SavedUnit> ___allSavedUnits)
            {
                if (!EditorLook.On || !Window(__instance).gameObject.activeInHierarchy) return;
                if (tidied != __instance) Browser(__instance); // ends with a rebuild of its own
                Filters(__instance, ___visibleSavedUnits.Count, ___allSavedUnits.Count);
            }
        }
    }
}

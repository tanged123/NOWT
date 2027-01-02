using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Undertow, the submarine mod, has a page for a mission's water (sea state, the layer that bends sonar, regions of the
    /// map). It brings a big button of its own over the editor's lower right corner. Here the page is one of the editor's
    /// windows: opened by the word "Water" in the strip, at the left like the others, in the same look, and closed when
    /// another window opens. What it does stays Undertow's. Without Undertow nothing of this happens.
    /// </summary>
    internal static class EditorWater
    {
        // Undertow's own two button colours tell which choice is on, so they are what is translated
        private static readonly Color theirs = new Color(0.15f, 0.22f, 0.26f, 1f), theirsOn = new Color(0.12f, 0.43f, 0.47f, 1f);

        private static readonly Type page = AccessTools.TypeByName("Undertow.Ocean.MissionWaterEditor");
        private static readonly FieldInfo canvasField = page == null ? null : AccessTools.Field(page, "canvas");
        private static readonly FieldInfo launcherField = page == null ? null : AccessTools.Field(page, "launcher");

        private static MissionEditor editor;
        private static GameObject canvas;
        private static Button launcher;
        private static GameObject main, regions;
        private static TextMeshProUGUI word;
        private static readonly List<Image> buttons = new List<Image>();
        private static float nextLook;
        private static bool failed, wasOpen;

        private static bool IsOpen => canvas != null && ((main != null && main.activeSelf) || (regions != null && regions.activeSelf));

        public static void LateUpdate(MissionEditor now)
        {
            if (failed || canvasField == null || launcherField == null) return;
            try
            {
                if (editor != now || canvas == null)
                {
                    if (Time.unscaledTime < nextLook) return;
                    nextLook = Time.unscaledTime + 0.5f; // Undertow makes its page a moment after the mission is there
                    if (!Find()) return;
                    editor = now;
                    AddWord(now.transform);
                }
                bool open = IsOpen;
                if (open != wasOpen && word != null) word.color = open ? S.White : S.Dim;
                wasOpen = open;
                if (open) Recolour();
            }
            catch (Exception e)
            {
                failed = true;
                if (launcher != null) launcher.gameObject.SetActive(true);
                Plugin.Log.LogError($"Mission editor water page error, using Undertow's button: {e}");
            }
        }

        private static bool Find()
        {
            UnityEngine.Object owner = UnityEngine.Object.FindFirstObjectByType(page);
            if (owner == null) return false;
            var found = canvasField.GetValue(owner) as GameObject;
            if (found == null) return false;
            if (found == canvas) return true;
            launcher = launcherField.GetValue(owner) as Button;
            if (!(found.transform.Find("Tools") is RectTransform tools) || launcher == null) return false;
            canvas = found;
            main = tools.Find("Panel")?.gameObject;
            regions = tools.Find("RegionPanel")?.gameObject;
            Dress(tools);
            return true;
        }

        private static void Dress(RectTransform tools)
        {
            if (canvas.TryGetComponent(out CanvasScaler size)) // as large as the editor's own windows
            {
                size.referenceResolution = new Vector2(WideLayout.BaseHeight * 16f / 9f, WideLayout.BaseHeight);
                size.matchWidthOrHeight = 1f;
            }
            Canvas over = SceneSingleton<MissionEditor>.i.GetComponentInParent<Canvas>();
            if (over != null && canvas.TryGetComponent(out Canvas own)) own.sortingOrder = over.rootCanvas.sortingOrder + 1;
            tools.anchorMin = tools.anchorMax = tools.pivot = new Vector2(0f, 1f);
            tools.anchoredPosition = new Vector2(EditorLayout.Edge, -EditorLayout.Strip - EditorLayout.Edge);
            launcher.gameObject.SetActive(false);
            buttons.Clear();
            foreach (GameObject window in new[] { main, regions })
            {
                if (window == null) continue;
                ((RectTransform)window.transform).anchoredPosition = Vector2.zero;
                if (window.TryGetComponent(out Image back)) back.color = S.Panel;
                foreach (Button b in window.GetComponentsInChildren<Button>(true))
                    if (b.image != null) buttons.Add(b.image);
                foreach (Text t in window.GetComponentsInChildren<Text>(true))
                {
                    bool title = t.name == "Title", note = t.name == "Status" || t.name == "Instruction";
                    S.SetFace(t, title || t.GetComponentInParent<Button>(true) != null ? Fc.TextMedium : Fc.Text);
                    if (title) t.fontSize = 18;
                    else if (!note) t.fontSize = Mathf.Min(t.fontSize, 16);
                    t.color = note ? S.Dim : S.White;
                }
            }
        }

        /// <summary>Undertow writes its colours whenever a choice changes.</summary>
        private static void Recolour()
        {
            foreach (Image plate in buttons)
            {
                if (plate == null) continue;
                if (plate.color == theirs) plate.color = S.Button;
                else if (plate.color == theirsOn) plate.color = S.ButtonOn;
            }
        }

        private static void AddWord(Transform of)
        {
            if (!(of.Find("TopBar/SubmenuIcons") is Transform strip) || strip.Find("NOWT.Water") != null) return;
            RectTransform rt = Ui.Rect("NOWT.Water", strip);
            word = S.Label(rt, "Word", Fc.TextMedium, 17f, S.Dim, 0f, 0f, 0f, 0f, 0f, TextAlignmentOptions.Center);
            word.text = "Water";
            word.raycastTarget = true;
            float w = Mathf.Ceil(S.Width(word)) + 2f;
            rt.sizeDelta = new Vector2(w + 12f, EditorLayout.Strip); // 6 at both sides, like the game's words
            Ui.Fill(word.rectTransform);
            Button b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = word;
            b.onClick.AddListener(Toggle);
            wasOpen = false;
        }

        private static void Toggle()
        {
            if (launcher == null) return;
            if (!IsOpen) editor.Tabs.HideTab(clearUnit: false); // one window at a time
            launcher.onClick.Invoke();
        }

        /// <summary>Another of the editor's windows has opened.</summary>
        [HarmonyPatch(typeof(EditorTabs), "SetLeftPanelVisible")]
        private static class OtherWindowPatch
        {
            private static void Postfix(bool visible) { if (visible && !failed && IsOpen && launcher != null) launcher.onClick.Invoke(); }
        }
    }
}

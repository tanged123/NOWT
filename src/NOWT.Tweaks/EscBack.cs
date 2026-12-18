using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using NuclearOption.Networking.Lobbies;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Esc goes back one step in menus: it clicks the visible Back / Close / Cancel / Return button
    /// that sits on top (one that isn't covered by a modal), else closes an open modal popup, else
    /// closes the settings menu. In a mission the game's own Esc (pause / resume) is left alone;
    /// this only acts there while the settings menu is open, which the game's Esc ignores.
    /// Off in the mission editor, while a text field has focus, and while the key-binding screen
    /// (Rewired) is open, since those handle Esc themselves.
    /// </summary>
    internal static class EscBack
    {
        private static bool inputFocusedLastFrame;

        private static readonly Regex LabelBack = new Regex(@"^[<←‹«\s]*(back|close|cancel|return)\b", RegexOptions.IgnoreCase);
        private static readonly Regex NameBack = new Regex(@"close|cancel|return|back", RegexOptions.IgnoreCase);
        private static readonly Regex NameNotBack = new Regex(@"background|backdrop|feedback|playback", RegexOptions.IgnoreCase);
        private static readonly Regex Never = new Regex(@"quit|desktop|exit game|delete|restart|disconnect|leave|remove|reset", RegexOptions.IgnoreCase);
        private static readonly HashSet<string> CrossLabels = new HashSet<string> { "x", "×", "✕", "✖", "✗" };

        private static readonly List<RaycastResult> hits = new List<RaycastResult>();

        public static void LateUpdate()
        {
            try
            {
                // Esc in a focused text field only leaves the field (the field has already
                // dropped focus by now, so use last frame's state).
                if (Input.GetKeyDown(KeyCode.Escape) && Plugin.Cfg.EscClosesMenus.Value && !inputFocusedLastFrame)
                    Handle();
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Esc back: {e}");
            }
            inputFocusedLastFrame = InputFocused();
        }

        private static void Handle()
        {
            var state = GameManager.gameState;
            if (state == GameState.Editor || state == GameState.ServerWaiting || state == GameState.Uninitialized) return;
            if (GameManager.controlMapper != null && GameManager.controlMapper.isOpen) return;
            if (NowtCore.EscOwned) return; // a NOWT screen (Controls) handles its own Esc
            if (ModCompat.GroundControl.CommanderActive) return; // Ground Control's Commander view handles its own Esc

            var settings = Object.FindObjectOfType<SettingsMenu>();
            bool inMission = state == GameState.SinglePlayer || state == GameState.Multiplayer;
            if (inMission && settings == null) return; // the game's pause menu owns Esc here

            var button = FindBackButton();
            if (button != null)
            {
                Plugin.Log.LogInfo($"Esc: clicking {Describe(button)}");
                button.onClick.Invoke();
                return;
            }

            var modal = FindTopmost(Object.FindObjectsOfType<ModalBackground>());
            if (modal != null)
            {
                Plugin.Log.LogInfo($"Esc: closing modal {modal.gameObject.name}");
                modal.OnPointerClick(null);
                return;
            }

            if (settings != null)
            {
                Plugin.Log.LogInfo("Esc: closing settings");
                settings.CloseSettingsMenu();
                return;
            }

            if (state == GameState.Menu || state == GameState.Encyclopedia)
                Plugin.Log.LogInfo("Esc: no back/close button found. Visible buttons: " + ListVisibleButtons());
        }

        private static Button FindBackButton()
        {
            var es = EventSystem.current;
            var found = new List<Button>();
            foreach (var b in Object.FindObjectsOfType<Button>())
                if (Usable(b, es) && LooksLikeBack(b)) found.Add(b);
            return FindTopmost(found);
        }

        private static bool Usable(Button b, EventSystem es)
        {
            if (!b.IsActive() || !b.IsInteractable()) return false;
            var canvas = b.GetComponentInParent<Canvas>();
            if (canvas == null || !canvas.isActiveAndEnabled) return false;
            return OnTop(b.transform as RectTransform, canvas, es);
        }

        /// <summary>True if a click at the button's centre would land on the button (nothing covers it).</summary>
        private static bool OnTop(RectTransform rt, Canvas canvas, EventSystem es)
        {
            if (rt == null) return false;
            var root = canvas.rootCanvas;
            var cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            Vector2 p = RectTransformUtility.WorldToScreenPoint(cam, rt.TransformPoint(rt.rect.center));
            if (p.x < 0 || p.y < 0 || p.x > Screen.width || p.y > Screen.height) return false;
            if (es == null) return true;
            hits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = p }, hits);
            return hits.Count > 0 && hits[0].gameObject != null && hits[0].gameObject.transform.IsChildOf(rt);
        }

        private static bool LooksLikeBack(Button b)
        {
            if (b.GetComponent<ReturnToMenuSceneButton>() != null) return true;
            string label = Label(b);
            string name = b.gameObject.name;
            if (Never.IsMatch(label) || Never.IsMatch(name)) return false;
            if (label.Length > 0)
                return LabelBack.IsMatch(label) || CrossLabels.Contains(label.ToLowerInvariant());
            // Icon-only buttons: go by the object name.
            return NameBack.IsMatch(name) && !NameNotBack.IsMatch(name);
        }

        private static string Label(Button b)
        {
            var tmp = b.GetComponentInChildren<TMP_Text>();
            if (tmp != null) return (tmp.text ?? "").Trim();
            var text = b.GetComponentInChildren<Text>();
            return text != null ? (text.text ?? "").Trim() : "";
        }

        /// <summary>The one drawn last: highest canvas sorting order, then latest in the hierarchy.</summary>
        private static T FindTopmost<T>(IEnumerable<T> items) where T : Component
        {
            T best = null;
            foreach (var c in items)
            {
                if (c == null || !c.gameObject.activeInHierarchy) continue;
                if (best == null || Compare(c.transform, best.transform) > 0) best = c;
            }
            return best;
        }

        private static int Compare(Transform a, Transform b)
        {
            int oa = SortOrder(a), ob = SortOrder(b);
            if (oa != ob) return oa.CompareTo(ob);
            var pa = Path(a);
            var pb = Path(b);
            for (int i = 0; i < Math.Min(pa.Count, pb.Count); i++)
                if (pa[i] != pb[i]) return pa[i].CompareTo(pb[i]);
            return pa.Count.CompareTo(pb.Count); // a child draws over its parent
        }

        private static int SortOrder(Transform t)
        {
            var canvas = t.GetComponentInParent<Canvas>();
            return canvas != null ? canvas.rootCanvas.sortingOrder : int.MinValue;
        }

        private static List<int> Path(Transform t)
        {
            var path = new List<int>();
            for (; t != null; t = t.parent) path.Insert(0, t.GetSiblingIndex());
            return path;
        }

        private static string Describe(Button b)
        {
            string label = Label(b);
            return label.Length > 0 ? $"\"{label}\" ({b.gameObject.name})" : b.gameObject.name;
        }

        private static string ListVisibleButtons()
        {
            var es = EventSystem.current;
            var sb = new StringBuilder();
            foreach (var b in Object.FindObjectsOfType<Button>())
            {
                if (!Usable(b, es)) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(b.gameObject.name);
                string label = Label(b);
                if (label.Length > 0) sb.Append(" [").Append(label).Append(']');
            }
            return sb.Length > 0 ? sb.ToString() : "(none)";
        }

        private static bool InputFocused()
        {
            var es = EventSystem.current;
            var go = es != null ? es.currentSelectedGameObject : null;
            if (go == null) return false;
            var tmp = go.GetComponent<TMP_InputField>();
            if (tmp != null && tmp.isFocused) return true;
            var field = go.GetComponent<InputField>();
            return field != null && field.isFocused;
        }
    }
}

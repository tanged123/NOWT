using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>Marks a NOWT menu's canvas, so the menus that are up can be told from the game's UI.</summary>
    internal sealed class MenuMark : MonoBehaviour
    {
        internal static readonly List<Canvas> Open = new List<Canvas>();
        private Canvas canvas;
        private void OnEnable() { if (canvas == null) canvas = GetComponent<Canvas>(); Open.Add(canvas); }
        private void OnDisable() => Open.Remove(canvas);
    }

    /// <summary>
    /// A NOWT menu's clear layer (<see cref="MenuKit.Clicks"/>) takes every click beside the menu's boxes. This opens it
    /// while the pointer is on a button of the game or another mod that can be seen there, so what shows can be used.
    /// It runs once a frame, so the layer is already open when a click comes.
    /// </summary>
    internal static class MenuClicks
    {
        private const float Seen = 0.1f; // less opaque than this counts as invisible

        private static readonly List<Image> layers = new List<Image>();
        private static readonly List<RaycastResult> hits = new List<RaycastResult>();
        private static PointerEventData pointer;
        private static EventSystem pointerFor;
        private static bool failed;

        internal static bool MenuOpen => MenuMark.Open.Count > 0;

        internal static void Register(Image layer)
        {
            layers.RemoveAll(l => l == null); // of pages built again for another screen
            layers.Add(layer);
        }

        public static void LateUpdate()
        {
            if (failed || !MenuOpen) return;
            try
            {
                bool open = Cursor.visible && ForeignButtonAt(Input.mousePosition);
                foreach (Image l in layers)
                    if (l != null && l.raycastTarget == open) l.raycastTarget = !open;
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Menu clicks error, the menus take every click again: {e}");
                foreach (Image l in layers) if (l != null) l.raycastTarget = true;
            }
        }

        /// <summary>The topmost thing at this point, our clear layers aside, is a visible control that isn't NOWT's.</summary>
        private static bool ForeignButtonAt(Vector2 at)
        {
            EventSystem es = EventSystem.current;
            if (es == null) return false;
            if (pointer == null || pointerFor != es) { pointer = new PointerEventData(es); pointerFor = es; }
            pointer.position = at;
            hits.Clear();
            es.RaycastAll(pointer, hits);
            foreach (RaycastResult h in hits)
            {
                if (h.gameObject == null || IsLayer(h.gameObject)) continue;
                Canvas c = h.gameObject.GetComponentInParent<Canvas>();
                if (c == null || MenuMark.Open.Contains(c.rootCanvas)) return false;
                var control = h.gameObject.GetComponentInParent<Selectable>();
                return control != null && control.IsInteractable() && CanSee(control) && !Covered(at);
            }
            return false;
        }

        /// <summary>Nothing of a menu, ours or the game's, is at this point: only the world behind it.</summary>
        internal static bool OverWorld(Vector2 at)
        {
            EventSystem es = EventSystem.current;
            if (es == null) return false;
            hits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = at }, hits);
            foreach (RaycastResult h in hits) if (h.gameObject != null && !IsLayer(h.gameObject)) return false;
            return !Covered(at);
        }

        private static bool IsLayer(GameObject go)
        {
            foreach (Image l in layers) if (l != null && l.gameObject == go) return true;
            return false;
        }

        private static bool Visible(Graphic g) =>
            g.isActiveAndEnabled && !g.canvasRenderer.cull && g.color.a * g.canvasRenderer.GetInheritedAlpha() > Seen;

        private static bool CanSee(Selectable control)
        {
            foreach (Graphic g in control.GetComponentsInChildren<Graphic>()) if (Visible(g)) return true;
            return false;
        }

        /// <summary>One of our menus draws something here. Its boxes don't all take clicks, so a raycast doesn't tell.</summary>
        private static bool Covered(Vector2 at)
        {
            foreach (Canvas c in MenuMark.Open)
                foreach (Graphic g in c.GetComponentsInChildren<Graphic>())
                    if (Visible(g) && RectTransformUtility.RectangleContainsScreenPoint(g.rectTransform, at, null)) return true;
            return false;
        }
    }
}

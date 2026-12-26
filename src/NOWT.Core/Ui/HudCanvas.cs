using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT
{
    /// <summary>
    /// The one screen-space canvas NOWT draws its HUD on, designed on a 1920x1080 board. Each module gets its
    /// own full-size layer and shows or hides it on its own; layers stack by order (higher on top).
    ///
    /// Any aspect ratio works: the canvas is scaled so the whole board always fits (see HudLayoutMath), and the
    /// layers sit in a centred area that can be held narrower than the screen ("Max HUD Aspect") so ultrawide
    /// players can keep the corner panels near the centre of view. The canvas and the area share their centre,
    /// so a point from WorldToCanvas is in the same place for the root and for every layer.
    /// </summary>
    internal static class HudCanvas
    {
        /// <summary>The whole canvas (full screen). Use it for world-to-canvas conversion.</summary>
        public static RectTransform Rect { get; private set; }
        /// <summary>The centred area the layers fill: the full canvas unless the width is limited.</summary>
        public static RectTransform Area { get; private set; }

        private static CanvasScaler scaler;
        private static readonly List<(int order, RectTransform layer)> layers = new List<(int, RectTransform)>();
        private static int lastW, lastH;
        private static float lastScale = float.NaN, lastAspect = float.NaN;

        private static CanvasGroup group;
        private static bool hidden;

        /// <summary>
        /// Every layer is invisible (NOWT-UI's Hide HUD key). Only the drawing stops: the modules keep running, so what
        /// they do besides drawing (aiming, locks) goes on.
        /// </summary>
        public static bool Hidden
        {
            get => hidden;
            set
            {
                hidden = value;
                if (group != null) group.alpha = value ? 0f : 1f;
            }
        }

        /// <summary>A full-area layer on the HUD canvas, built on first use. Starts hidden.</summary>
        public static RectTransform Layer(string name, int order)
        {
            if (Rect == null) Build();
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(Area, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            go.SetActive(false);

            layers.Add((order, rt));
            layers.Sort((a, b) => a.order.CompareTo(b.order));
            for (int i = 0; i < layers.Count; i++)
                if (layers[i].layer != null) layers[i].layer.SetSiblingIndex(i);
            return rt;
        }

        private static void Build()
        {
            var root = new GameObject("NOWT.HUD");
            Object.DontDestroyOnLoad(root);
            root.layer = 5; // UI
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5;
            scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; // the factor is ours, set in Refresh
            Rect = (RectTransform)root.transform;
            group = root.AddComponent<CanvasGroup>();
            Hidden = hidden;

            var area = new GameObject("Area", typeof(RectTransform));
            area.layer = 5;
            Area = (RectTransform)area.transform;
            Area.SetParent(Rect, false);
            Area.anchorMin = new Vector2(0.5f, 0f);
            Area.anchorMax = new Vector2(0.5f, 1f);
            Area.pivot = new Vector2(0.5f, 0.5f);
            Area.anchoredPosition = Vector2.zero;

            Refresh();
        }

        /// <summary>
        /// Applies the screen size and the HUD scale / width settings. Cheap when nothing changed; Core calls it
        /// every frame before the modules lay out their HUDs.
        /// </summary>
        public static void Refresh()
        {
            if (Rect == null) return;
            float hudScale = NowtCore.Cfg.HudScale.Value;
            float maxAspect = NowtCore.Cfg.LimitHudWidth.Value ? NowtCore.Cfg.MaxHudAspect.Value : 0f;
            int w = Screen.width, h = Screen.height;
            if (w == lastW && h == lastH && hudScale.Equals(lastScale) && maxAspect.Equals(lastAspect)) return;
            lastW = w; lastH = h; lastScale = hudScale; lastAspect = maxAspect;

            float factor = HudLayoutMath.ScaleFactor(w, h, hudScale);
            scaler.scaleFactor = factor;
            (float cw, float ch) = HudLayoutMath.CanvasSize(w, h, hudScale);
            float aw = HudLayoutMath.AreaWidth(cw, ch, maxAspect);
            Area.sizeDelta = new Vector2(aw, 0f); // full height (anchors span it), limited width
            NowtCore.Log.LogInfo($"HUD canvas: screen {w}x{h}, scale {factor:F3}, canvas {cw:F0}x{ch:F0}, HUD area {aw:F0} wide.");
        }

        /// <summary>World point → position on the HUD canvas, relative to its centre. False if behind the camera.</summary>
        public static bool WorldToCanvas(Camera cam, Vector3 world, out Vector2 local)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            local = default;
            if (sp.z <= 0f || Rect == null) return false;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(Rect, sp, null, out local);
        }
    }
}

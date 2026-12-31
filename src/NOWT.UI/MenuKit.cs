using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Building blocks for the Style C menu screens (design canvas "NOWT Main Menu"): a 1920x1080 canvas,
    /// boxes and labels placed by their top-left corner as in the design, and pointer targets. Controls are
    /// not UnityEngine.UI.Button on purpose: NOWT-Tweaks' Esc handler clicks visible "Back" buttons, and these
    /// screens handle Esc themselves.
    /// </summary>
    internal static class MenuKit
    {
        public static Color A(Color c, float a) { c.a = a; return c; }

        /// <summary>
        /// The menu canvas's width at scale 1: 1920 on 16:9, more on an ultrawide screen and less on a 4:3 one, so the
        /// menus reach its sides and text keeps its size. It changes with the screen (<see cref="Tick"/>), never within a
        /// frame. A page is built for one width: <see cref="Outdated"/> tells it when to build itself again.
        /// </summary>
        public static float Wide
        {
            get
            {
                if (width.Current <= 0f) Tick();
                return width.Current;
            }
        }
        private static readonly LayoutWidth width = new LayoutWidth();

        /// <summary>Once a frame, before the menus: takes the width of a screen that has changed.</summary>
        public static void Tick()
        {
            if (width.Follow(Screen.width, Screen.height, Time.unscaledTime))
                Plugin.Log.LogInfo($"Menus laid out {width.Current:0} wide for a {Screen.width}x{Screen.height} screen.");
        }

        /// <summary>
        /// True when a page has to be built: it never was, or it was for another width. The old one is thrown away, so
        /// its Build has to forget every piece it kept in a list.
        /// </summary>
        public static bool Outdated(ref GameObject root)
        {
            if (root == null) return true;
            if (root.GetComponent<AspectFit>().builtFor == Wide) return false;
            root.SetActive(false); // Destroy waits for the end of the frame
            UnityEngine.Object.Destroy(root);
            root = null;
            return true;
        }

        /// <summary>What the screen has over 16:9, in canvas units.</summary>
        public static float Extra => Wide - WideLayout.BaseWidth;

        /// <summary>Right edge of the menu screens' content: 80 from the side, like the left.</summary>
        public static float Right => Wide - 80f;

        /// <summary>
        /// A menu canvas, as wide as the screen; wide: false keeps it 1920 (built before the resolution is settled).
        /// menu: false for one that isn't a menu itself, so the game's popups aren't handled for it (MenuMark).
        /// follow: for a canvas that holds the game's own window, which can't be built again: it takes each new width.
        /// </summary>
        public static GameObject Canvas(string name, int order, float scale = 1f, bool wide = true, bool menu = true, bool follow = false)
        {
            var root = new GameObject(name);
            UnityEngine.Object.DontDestroyOnLoad(root);
            root.layer = 5;
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2((wide ? Wide : WideLayout.BaseWidth) / scale, WideLayout.BaseHeight / scale);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            var fit = root.AddComponent<AspectFit>();
            fit.builtFor = Wide;
            fit.follow = follow;
            root.AddComponent<GraphicRaycaster>();
            if (menu) root.AddComponent<MenuMark>();
            return root;
        }

        /// <summary>Scales by height, or by width on a screen narrower than the canvas was built for (nothing is cut off).</summary>
        internal sealed class AspectFit : MonoBehaviour
        {
            internal float builtFor; // MenuKit.Wide when the canvas was made
            internal bool follow;
            private CanvasScaler scaler;
            private void Awake() { scaler = GetComponent<CanvasScaler>(); Fit(); }
            private void LateUpdate() => Fit();
            private void Fit()
            {
                if (scaler == null) return;
                if (follow && builtFor != Wide)
                {
                    Vector2 was = scaler.referenceResolution;
                    scaler.referenceResolution = new Vector2(was.x * Wide / builtFor, was.y);
                    builtFor = Wide;
                }
                float m = MatchFor(scaler.referenceResolution);
                if (scaler.matchWidthOrHeight != m) scaler.matchWidthOrHeight = m;
            }
        }

        /// <summary>CanvasScaler.matchWidthOrHeight that keeps a canvas of this size whole on the current screen.</summary>
        public static float MatchFor(Vector2 size) => WideLayout.MatchHeight(Screen.width, Screen.height, size.x, size.y) ? 1f : 0f;

        public static RectTransform TL(Transform parent, string name, float x, float y, float w, float h)
        {
            Vector2 tl = new Vector2(0, 1);
            return Ui.Place(Ui.Rect(name, parent), tl, tl, new Vector2(x, -y), new Vector2(w, h));
        }

        public static void Move(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        public static Image Box(Transform parent, string name, float x, float y, float w, float h, Color c)
        {
            Image img = Ui.Image(parent, name, c);
            Vector2 tl = new Vector2(0, 1);
            Ui.Place(img.rectTransform, tl, tl, new Vector2(x, -y), new Vector2(w, h));
            img.raycastTarget = false;
            return img;
        }

        /// <summary>
        /// A picture in the middle of a box, in its own proportions. Unity keeps those by shrinking towards the pivot, so
        /// it has to be the box's middle; with <see cref="Box"/>'s the picture would stand in the top left corner.
        /// </summary>
        public static Image Picture(Transform parent, string name, float x, float y, float w, float h, Color c)
        {
            Image img = Box(parent, name, x, y, w, h, c);
            img.preserveAspect = true;
            img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            img.rectTransform.anchoredPosition = new Vector2(x + w / 2f, -y - h / 2f);
            return img;
        }

        /// <summary>
        /// What a full-screen menu has behind it: the world, untouched, with a clear layer over it that takes the clicks
        /// (except on a game or mod button that can be seen there: MenuClicks).
        /// </summary>
        public static Image Clicks(Transform root)
        {
            Image img = Ui.Image(root, "Clicks", Color.clear);
            Ui.Fill(img.rectTransform);
            img.raycastTarget = true;
            MenuClicks.Register(img);
            return img;
        }

        /// <summary>
        /// Solid strips behind a menu's header (down to headH) and footer (from footY), like the main menu's bands: the
        /// text there has no box of its own and has to read over a bright world. They run past the screen's edges, so
        /// they fit any aspect ratio. Build them before what sits on them.
        /// </summary>
        public static void Strips(Transform parent, float headH, float footY)
        {
            HeadStrip(parent, headH);
            FootStrip(parent, footY);
        }

        private const float Far = 4000f; // past the screen's edges, whatever its shape

        public static void HeadStrip(Transform parent, float h)
        {
            Box(parent, "HeadStrip", -Far, -Far, 3 * Far, Far + h, SortieKit.Panel);
        }

        public static RectTransform FootStrip(Transform parent, float y)
        {
            Image img = Box(parent, "FootStrip", -Far, y, 3 * Far, Far, SortieKit.Panel);
            return img.rectTransform;
        }

        /// <summary>Moves a footer strip's top edge.</summary>
        public static void MoveFootStrip(RectTransform strip, float y) => strip.anchoredPosition = new Vector2(-Far, -y);

        /// <summary>Saira's line height as a share of the font size (its ascent and descent).</summary>
        private const float SairaLine = 1.574f;

        /// <summary>A Saira label placed by its top-left corner. bold: a name or a value, in the medium weight.</summary>
        public static TextMeshProUGUI Label(Transform parent, string name, float size, Color c, float x, float y, float w, float h,
            TextAlignmentOptions a = TextAlignmentOptions.MidlineLeft, bool bold = true)
        {
            var t = Ui.Label(parent, name, size, c, a, false);
            t.font = SortieKit.FontFor(bold ? SortieKit.Face.TextMedium : SortieKit.Face.Text);
            Vector2 tl = new Vector2(0, 1);
            Ui.Place(t.rectTransform, tl, tl, new Vector2(x, -y), new Vector2(w, h));
            // TextMeshPro drops the whole text when one line is taller than its box: Saira's is 1.57 em
            float missing = size * SairaLine + 1f - h;
            if (missing > 0f) t.margin = new Vector4(0f, -missing / 2f, 0f, -missing / 2f);
            return t;
        }

        /// <summary>A wrapping label (descriptions).</summary>
        public static TextMeshProUGUI Para(Transform parent, string name, float size, Color c, float x, float y, float w, float h)
        {
            var t = Label(parent, name, size, c, x, y, w, h, TextAlignmentOptions.TopLeft, false);
            t.enableWordWrapping = true;
            t.overflowMode = TextOverflowModes.Overflow;
            t.lineSpacing = -8f;
            return t;
        }

        /// <summary>Height a wrapping label needs at width w.</summary>
        public static float Height(TextMeshProUGUI t, string s, float w) => string.IsNullOrEmpty(s) ? 0f : t.GetPreferredValues(s, w, 0f).y;

        public static Hit Hit(Graphic g, Action click)
        {
            g.raycastTarget = true;
            var h = g.gameObject.AddComponent<Hit>();
            h.click = click;
            return h;
        }

        /// <summary>A 2-pixel frame drawn inside a rect (selection / listening / conflict outlines).</summary>
        public static GameObject Frame(Transform parent, Color c, float w = 2f)
        {
            var go = Ui.Rect("frame", parent).gameObject;
            Ui.Fill((RectTransform)go.transform);
            Ui.Border((RectTransform)go.transform, c, w);
            foreach (Graphic g in go.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            return go;
        }

        public static void Recolor(GameObject frame, Color c)
        {
            foreach (Image i in frame.GetComponentsInChildren<Image>(true)) i.color = c;
        }

        /// <summary>A one-line text field (search box).</summary>
        public static TMP_InputField Field(Transform parent, float x, float y, float w, float h, string placeholder)
        {
            Image bg = Box(parent, "Field", x, y, w, h, SortieKit.Field);
            bg.raycastTarget = true;
            RectTransform area = Ui.Rect("Text Area", bg.transform);
            Ui.Fill(area, 40, 4, 12, 4);
            area.gameObject.AddComponent<RectMask2D>();
            var ph = Label(area, "Placeholder", 19, SortieKit.Dim, 0, 0, w, h, bold: false);
            Ui.Fill(ph.rectTransform);
            ph.text = placeholder;
            var txt = Label(area, "Text", 19, SortieKit.White, 0, 0, w, h, bold: false);
            Ui.Fill(txt.rectTransform);
            txt.overflowMode = TextOverflowModes.Overflow;
            var f = bg.gameObject.AddComponent<TMP_InputField>();
            f.textViewport = area;
            f.textComponent = txt;
            f.placeholder = ph;
            f.fontAsset = SortieKit.FontFor(SortieKit.Face.Text);
            f.pointSize = 19;
            f.caretColor = SortieKit.White;
            f.selectionColor = A(SortieKit.White, 0.25f);
            f.lineType = TMP_InputField.LineType.SingleLine;
            return f;
        }
    }

    /// <summary>Hover, click and drag for any control on the menu screens.</summary>
    internal class Hit : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, IPointerDownHandler, IDragHandler
    {
        public bool hover;
        public Action click;
        public Action<PointerEventData> rightClick;
        public Action<PointerEventData> drag; // also called on pointer down
        public bool eitherButton; // the right button drags too (things that turn, as the game's cameras do)
        public void OnPointerEnter(PointerEventData e) => hover = true;
        public void OnPointerExit(PointerEventData e) => hover = false;
        public void OnPointerClick(PointerEventData e) 
        {
            if (e.button == PointerEventData.InputButton.Left) click?.Invoke();
            else if (e.button == PointerEventData.InputButton.Right) rightClick?.Invoke(e);
        }
        public void OnPointerDown(PointerEventData e) { if (Drags(e)) drag?.Invoke(e); }
        public void OnDrag(PointerEventData e) { if (Drags(e)) drag?.Invoke(e); }
        private bool Drags(PointerEventData e) => e.button == PointerEventData.InputButton.Left || (eitherButton && e.button == PointerEventData.InputButton.Right);
        private void OnDisable() => hover = false;
    }
}

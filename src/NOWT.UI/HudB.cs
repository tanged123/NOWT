using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The flight HUD's look, style B "Collimated" (design canvas NOWT Screens, boards "Flight HUD · B Collimated"
    /// and "Heli HUD · B Collimated"): no panels, one phosphor green for everything, Saira like the menus, thin stroked shapes
    /// with a soft green glow. Selected or warning items show in inverse (green block, dark text).
    /// Positions are the boards' 1920x1080 pixels, top-left origin.
    ///
    /// GREEN GAUGES, WHITE WORDS. Green is for what the aircraft measures and for the map: <see cref="Label"/> and
    /// <see cref="Tag"/>. What somebody says and what something is called (radio, messages, kills, objective names) is
    /// white and written as a sentence, in every view: <see cref="Words"/>. No panels while you fly.
    /// </summary>
    internal static class HudB
    {
        // Fork: every shade comes from the game's HUD green (Ui.HudInk, the theme's "All Clear"), so the whole HUD
        // retints with it. Dark (inverse text) and Tint (backing) are the same hue near black.
        public static Color Ink => Ui.HudInk;
        public static Color InkDim => WithAlpha(Ink, 0.45f);
        public static Color InkFaint => WithAlpha(Ink, 0.3f);
        public static Color Dark => Shade(Ink, 0.09f, 1f);
        public static Color Tint => Shade(Ink, 0.07f, 0.45f);
        private static Color GlowColor => WithAlpha(Ink, 0.45f);

        private static Color Shade(Color c, float k, float a) => new Color(c.r * k, c.g * k, c.b * k, a);

        /// <summary>The colour with another alpha.</summary>
        public static Color WithAlpha(Color c, float a) { c.a = a; return c; }

        public static TMP_FontAsset Font => SortieKit.FontFor(SortieKit.Face.Hud);

        /// <summary>Place a rect by its top-left corner in board pixels.</summary>
        public static RectTransform At(RectTransform rt, float x, float y, float w, float h)
            => Ui.Place(rt, new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -y), new Vector2(w, h));

        /// <summary>An empty rect placed by its top-left corner (inside another HUD part).</summary>
        public static RectTransform Box(Transform parent, string name, float x, float y, float w, float h)
            => At(Ui.Rect(name, parent), x, y, w, h);

        /// <summary>
        /// A top-level HUD part placed by its board top-left corner, anchored to the side of the screen it sits on
        /// (left third, centre, right third) so it keeps its place on screens wider than 16:9. Bottom: anchored
        /// to the bottom edge instead of the top (parts in the bottom dock, which rises to clear other mods).
        /// anchorX: pin to this screen fraction instead (0.5 keeps a part beside the sight on any width).
        /// </summary>
        public static RectTransform ScreenBox(Transform parent, string name, float x, float y, float w, float h, bool bottom = false, float? anchorX = null)
        {
            RectTransform rt = Ui.Rect(name, parent);
            float cx = x + w / 2f;
            float ax = anchorX ?? (cx < 640f ? 0f : cx > 1280f ? 1f : 0.5f);
            float ay = bottom ? 0f : 1f;
            rt.anchorMin = rt.anchorMax = new Vector2(ax, ay);
            rt.pivot = new Vector2(0, 1);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x - ax * 1920f, bottom ? 1080f - y : -y);
            return rt;
        }

        /// <summary>Green label with a dark edge and a faint glow.</summary>
        public static TextMeshProUGUI Label(Transform parent, string name, float size,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, float alpha = 1f)
        {
            var t = Ui.Label(parent, name, size, new Color(Ink.r, Ink.g, Ink.b, alpha), align);
            t.font = Font;
            t.overflowMode = TextOverflowModes.Overflow;
            Glow(t);
            return t;
        }

        /// <summary>Label placed by its top-left corner (height = one line).</summary>
        public static TextMeshProUGUI LabelAt(Transform parent, string name, float size, float x, float y, float w,
            TextAlignmentOptions align = TextAlignmentOptions.TopLeft, float alpha = 1f)
        {
            var t = Label(parent, name, size, align, alpha);
            At(t.rectTransform, x, y, w, size * 1.4f);
            return t;
        }

        /// <summary>What the game reports as an alert, in words: its alert colour, light enough to read over the sky.</summary>
        public static Color AlertWords => Color.Lerp(Ui.HudAlert, SortieKit.White, 0.3f);

        /// <summary>A side's colour for the name of who speaks.</summary>
        public static Color SideInk(bool enemy) => enemy ? Ui.HudHostile : Ink;

        /// <summary>White label for words over the view: the menus' font with a dark edge, no glow.</summary>
        public static TextMeshProUGUI Words(Transform parent, string name, float size,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
        {
            var t = Ui.Label(parent, name, size, SortieKit.White, align);
            t.font = SortieKit.FontFor(SortieKit.Face.TextMedium);
            t.overflowMode = TextOverflowModes.Overflow;
            Edge(t);
            return t;
        }

        /// <summary>Gives a label, also one of the game's, the font and edge of <see cref="Words"/>. Its colour stays.</summary>
        public static void AsWords(TextMeshProUGUI t)
        {
            TMP_FontAsset font = SortieKit.FontFor(SortieKit.Face.TextMedium);
            if (t.font == font) return;
            t.font = font;
            t.fontStyle = FontStyles.Normal;
            Edge(t);
        }

        /// <summary>
        /// The same for a label of the game's that names a place, in white. For every frame: the font is only set once.
        /// </summary>
        public static void AsWhiteWords(TextMeshProUGUI t)
        {
            if (t == null) return;
            AsWords(t);
            Color white = WithAlpha(SortieKit.White, t.color.a);
            if (t.color != white) t.color = white;
        }

        /// <summary>Thin dark outline for legibility over bright sky.</summary>
        private static void Edge(TextMeshProUGUI t)
        {
            try
            {
                t.extraPadding = true;
                t.outlineColor = new Color32(0, 0, 0, 200);
                t.outlineWidth = 0.12f;
                t.UpdateMeshPadding();
            }
            catch { }
        }

        /// <summary>The dark outline, and the TMP glow if the shader has it.</summary>
        public static void Glow(TextMeshProUGUI t)
        {
            Edge(t);
            try
            {
                Material m = t.fontMaterial; // the label's own instance
                if (m.HasProperty(ShaderUtilities.ID_GlowColor))
                {
                    m.EnableKeyword(ShaderUtilities.Keyword_Glow);
                    m.SetColor(ShaderUtilities.ID_GlowColor, GlowColor);
                    m.SetFloat(ShaderUtilities.ID_GlowOuter, 0.35f);
                    m.SetFloat(ShaderUtilities.ID_GlowPower, 0.6f);
                }
                t.UpdateMeshPadding();
            }
            catch { }
        }

        /// <summary>Solid green rect (lines, ticks, fills).</summary>
        public static Image Fill(Transform parent, string name, float x, float y, float w, float h, Color? c = null)
        {
            Image i = Ui.Image(parent, name, c ?? Ink);
            At(i.rectTransform, x, y, w, h);
            return i;
        }

        /// <summary>Inverse tag: a green block with dark text (selected / warning).</summary>
        public sealed class Tag
        {
            public readonly Image Back;
            public readonly TextMeshProUGUI Text;
            private bool inverse;

            public Tag(Transform parent, string name, float size, TextAlignmentOptions align = TextAlignmentOptions.Center)
            {
                Back = Ui.Image(parent, name, Color.clear);
                Text = Label(Back.rectTransform, "Text", size, align);
                Ui.Fill(Text.rectTransform, 6, 0, 6, 0);
                SetInverse(false, true);
            }

            public RectTransform Rect => Back.rectTransform;

            public void SetInverse(bool on, bool force = false)
            {
                if (on == inverse && !force) return;
                inverse = on;
                Back.color = on ? Ink : Color.clear;
                Text.color = on ? Dark : Ink;
                Text.outlineWidth = on ? 0f : 0.12f;
                // Inverse: no glow at all. Zeroing only the outer glow left the inner glow painting green
                // into the dark letters' strokes.
                Material m = Text.fontMaterial;
                if (m.HasProperty(ShaderUtilities.ID_GlowColor))
                {
                    if (on) m.DisableKeyword(ShaderUtilities.Keyword_Glow);
                    else m.EnableKeyword(ShaderUtilities.Keyword_Glow);
                    m.SetFloat(ShaderUtilities.ID_GlowOuter, on ? 0f : 0.35f);
                }
                Text.UpdateMeshPadding();
                Text.SetMaterialDirty();
            }

            private bool dim, stale;

            /// <summary>Text, inverse and dim (empty / off: faded ink) at once; refits when the text changes. Returns the width.</summary>
            public float Set(string text, bool inverse, bool faded = false, float padX = 6f)
            {
                bool refit = Text.text != text;
                if (refit) Text.text = text;
                bool changed = inverse != this.inverse || faded != dim;
                SetInverse(inverse);
                if (changed || refit)
                {
                    dim = faded;
                    Color c = inverse ? Dark : Ink;
                    if (faded && !inverse) c.a = InkDim.a;
                    Text.color = c;
                }
                return refit || stale || Rect.sizeDelta.x <= 0f ? Fit(padX) : Rect.sizeDelta.x;
            }

            /// <summary>Size the block to the text plus padding (call after setting the text).</summary>
            public float Fit(float padX = 6f)
            {
                float w = Text.GetPreferredValues(Text.text).x + padX * 2f;
                Rect.sizeDelta = new Vector2(w, Rect.sizeDelta.y);
                // Measured while hidden (parts are built inactive), TMP can come out too narrow: the inverse block
                // was thinner than "CAP". Measure again on the next Set once it shows.
                stale = !Text.isActiveAndEnabled;
                return w;
            }
        }

        /// <summary>
        /// Lines through points given in board pixels relative to the graphic's top-left, drawn as quads of the
        /// given width (corners mitred loosely: fine at HUD line widths). Closed: the last point joins the first.
        /// </summary>
        public sealed class Lines : MaskableGraphic
        {
            private readonly List<Vector2[]> paths = new List<Vector2[]>();
            private readonly List<bool> closed = new List<bool>();
            public float Width = 1.5f;

            public bool IsEmpty => paths.Count == 0;

            public void Clear() { paths.Clear(); closed.Clear(); SetVerticesDirty(); }

            public void Add(bool close, params Vector2[] pts)
            {
                paths.Add(pts);
                closed.Add(close);
                SetVerticesDirty();
            }

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                Rect r = GetPixelAdjustedRect();
                float h = Width / 2f;
                for (int p = 0; p < paths.Count; p++)
                {
                    Vector2[] pts = paths[p];
                    int n = closed[p] ? pts.Length : pts.Length - 1;
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 a = Map(r, pts[i]), b = Map(r, pts[(i + 1) % pts.Length]);
                        Vector2 d = b - a;
                        if (d.sqrMagnitude < 1e-6f) continue;
                        d.Normalize();
                        Vector2 nrm = new Vector2(-d.y, d.x) * h;
                        a -= d * h; b += d * h; // overlap the joins
                        int v = vh.currentVertCount;
                        vh.AddVert(a + nrm, color, Vector2.zero);
                        vh.AddVert(a - nrm, color, Vector2.zero);
                        vh.AddVert(b - nrm, color, Vector2.zero);
                        vh.AddVert(b + nrm, color, Vector2.zero);
                        vh.AddTriangle(v, v + 1, v + 2);
                        vh.AddTriangle(v, v + 2, v + 3);
                    }
                }
            }

            private static Vector2 Map(Rect r, Vector2 p) => new Vector2(r.xMin + p.x, r.yMax - p.y);
        }

        public static Lines LinesAt(Transform parent, string name, float x, float y, float w, float h, float width = 1.5f)
        {
            var l = Ui.Rect(name, parent).gameObject.AddComponent<Lines>();
            l.raycastTarget = false;
            l.color = Ink;
            l.Width = width;
            At(l.rectTransform, x, y, w, h);
            return l;
        }

        /// <summary>Solid triangle filling its rect, pointing right (rotate the rect for other ways).</summary>
        public sealed class Caret : MaskableGraphic
        {
            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                Rect r = GetPixelAdjustedRect();
                vh.AddVert(new Vector3(r.xMin, r.yMin), color, Vector2.zero);
                vh.AddVert(new Vector3(r.xMin, r.yMax), color, Vector2.zero);
                vh.AddVert(new Vector3(r.xMax, r.center.y), color, Vector2.zero);
                vh.AddTriangle(0, 1, 2);
            }
        }

        public static Caret CaretAt(Transform parent, string name, float x, float y, float w, float h)
        {
            var c = Ui.Rect(name, parent).gameObject.AddComponent<Caret>();
            c.raycastTarget = false;
            c.color = Ink;
            At(c.rectTransform, x, y, w, h);
            return c;
        }

        /// <summary>
        /// Readout box with one pointed end, like the boards' speed (point right) and altitude (point left) boxes:
        /// a faint tint, a green outline, the value inside.
        /// </summary>
        public static TextMeshProUGUI PointerBox(Transform parent, string name, float x, float y, float w, float h,
            bool pointRight, float size, out RectTransform box)
        {
            box = Box(parent, name, x, y, w, h);
            float tip = Mathf.Min(h * 0.5f, w * 0.12f);
            var back = box.gameObject.AddComponent<Poly>();
            back.raycastTarget = false;
            back.color = Tint;
            Vector2[] pts = pointRight
                ? new[] { new Vector2(0, 0), new Vector2(w - tip, 0), new Vector2(w, h / 2), new Vector2(w - tip, h), new Vector2(0, h) }
                : new[] { new Vector2(tip, 0), new Vector2(w, 0), new Vector2(w, h), new Vector2(tip, h), new Vector2(0, h / 2) };
            back.Points = pts;
            Lines edge = LinesAt(box, "Edge", 0, 0, w, h, 1.5f);
            edge.Add(true, pts);
            var t = Label(box, "Value", size, pointRight ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight);
            Ui.Fill(t.rectTransform, pointRight ? 12 : tip + 4, 0, pointRight ? tip + 4 : 12, 0);
            return t;
        }

        /// <summary>Filled convex polygon through points in board pixels relative to the top-left.</summary>
        public sealed class Poly : MaskableGraphic
        {
            private Vector2[] points = new Vector2[0];
            public Vector2[] Points { get => points; set { points = value; SetVerticesDirty(); } }

            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear();
                if (points.Length < 3) return;
                Rect r = GetPixelAdjustedRect();
                foreach (Vector2 p in points) vh.AddVert(new Vector3(r.xMin + p.x, r.yMax - p.y), color, Vector2.zero);
                for (int i = 1; i < points.Length - 1; i++) vh.AddTriangle(0, i, i + 1);
            }
        }

        /// <summary>Thin green ring (circle outline) of the given diameter, placed by its top-left.</summary>
        public static Image Ring(Transform parent, string name, float x, float y, float d, float alpha = 1f)
        {
            Image i = Ui.Image(parent, name, new Color(Ink.r, Ink.g, Ink.b, alpha));
            i.sprite = Ui.Ring;
            At(i.rectTransform, x, y, d, d);
            return i;
        }
    }
}

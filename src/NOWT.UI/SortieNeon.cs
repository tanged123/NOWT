using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// A flat frame around a box (the boards' flat look): an optional fill and a 1 px line on its inside edge, grey
    /// or gold, no glow. The box may have its bottom-right and bottom-left corners cut (hardpoint cards, the TYPE
    /// menu, NEXT / back buttons). One mesh, rebuilt only when something changes. Sizes are in canvas units (twice
    /// the board's pixels). (Named for the neon tube it used to draw.)
    /// </summary>
    internal class Neon : MaskableGraphic
    {
        public static readonly Color Green = new Color32(0x8F, 0xF0, 0xA4, 255);
        public static readonly Color GreenCore = new Color32(0xE4, 0xFF, 0xEA, 255);
        public static readonly Color Gold = new Color32(0xF2, 0xC1, 0x4E, 255);
        public static readonly Color GoldCore = new Color32(0xFF, 0xF3, 0xD2, 255);
        public static readonly Color Dark = new Color32(0x4A, 0x4D, 0x52, 255);
        /// <summary>The boards' panel line (#3A3D42).</summary>
        public static readonly Color Line = new Color32(0x3A, 0x3D, 0x42, 255);
        /// <summary>The faint line the boards use where the green ones were: white at half the alpha.</summary>
        public static Color Faint(float a) => new Color(1f, 1f, 1f, a * 0.5f);

        private Color tube = Line, core = Line, fill = Color.clear;
        /// <summary>The line's width (1 px on the board).</summary>
        private const float W = 2f;

        private float cutRX, cutRY, cutLX, cutLY, glow = 1f;

        /// <summary>Puts a neon frame over (or, with behind, under) everything else in parent, filling it.</summary>
        public static Neon Add(Transform parent, bool gold = false, bool behind = false)
        {
            var rt = Ui.Rect("Neon", parent);
            Ui.Fill(rt);
            var n = rt.gameObject.AddComponent<Neon>();
            n.raycastTarget = false;
            n.SetGold(gold);
            if (behind) rt.SetAsFirstSibling();
            return n;
        }

        public void SetGold(bool gold) => SetTube(gold ? Gold : Line, gold ? Gold : Line);

        public void SetTube(Color t, Color c, float glowStrength = 1f)
        {
            if (t == tube && c == core && glowStrength == glow) return;
            tube = t; core = c; glow = glowStrength;
            SetVerticesDirty();
        }

        public void SetFill(Color f)
        {
            if (f == fill) return;
            fill = f;
            SetVerticesDirty();
        }

        /// <summary>Cuts: the bottom-right corner (dx along the bottom, dy up the side), and the bottom-left one.</summary>
        public void SetCuts(float rightX, float rightY, float leftX = 0f, float leftY = 0f)
        {
            if (rightX == cutRX && rightY == cutRY && leftX == cutLX && leftY == cutLY) return;
            cutRX = rightX; cutRY = rightY; cutLX = leftX; cutLY = leftY;
            SetVerticesDirty();
        }

        private readonly Vector2[] pts = new Vector2[8];
        private readonly Vector2[] miters = new Vector2[8];
        private int n;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            if (r.width < 1f || r.height < 1f) return;
            BuildShape(r);

            if (fill.a > 0f) Fan(vh, 0f, fill);
            Color a = Flat(tube);
            if (a.a > 0f) Ring(vh, -W, 0f, a, a); // the line, inside the box
        }

        /// <summary>Screens still ask for the old green tube in places: full green is the panel line, faded green a faint white.</summary>
        private static Color Flat(Color c)
        {
            bool green = Mathf.Abs(c.r - Green.r) < 0.01f && Mathf.Abs(c.g - Green.g) < 0.01f && Mathf.Abs(c.b - Green.b) < 0.01f;
            if (!green) return c;
            return c.a >= 0.999f ? Line : Faint(c.a);
        }

        /// <summary>The outline, counter-clockwise (y up), with each corner's miter direction.</summary>
        private void BuildShape(Rect r)
        {
            float w = r.width, h = r.height;
            float rx = Mathf.Min(cutRX, w * 0.9f), ry = Mathf.Min(cutRY, h), lx = Mathf.Min(cutLX, w * 0.9f), ly = Mathf.Min(cutLY, h);
            n = 0;
            Push(new Vector2(r.xMin, r.yMax));
            if (lx > 0f && ly > 0f) { Push(new Vector2(r.xMin, r.yMin + ly)); Push(new Vector2(r.xMin + lx, r.yMin)); }
            else Push(new Vector2(r.xMin, r.yMin));
            if (rx > 0f && ry > 0f) { Push(new Vector2(r.xMax - rx, r.yMin)); Push(new Vector2(r.xMax, r.yMin + ry)); }
            else Push(new Vector2(r.xMax, r.yMin));
            Push(new Vector2(r.xMax, r.yMax));
            // the first point may meet the last (back button cut to the top)
            if (n > 3 && (pts[n - 1] - pts[0]).sqrMagnitude < 0.01f) n--;

            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = pts[(i + n - 1) % n], p1 = pts[i], p2 = pts[(i + 1) % n];
                Vector2 n0 = Normal(p0, p1), n1 = Normal(p1, p2);
                Vector2 m = (n0 + n1) / Mathf.Max(0.2f, 1f + Vector2.Dot(n0, n1));
                if (m.magnitude > 2.2f) m = m.normalized * 2.2f; // sharp corners: keep the line from spiking
                miters[i] = m;
            }
        }

        private void Push(Vector2 p)
        {
            if (n > 0 && (pts[n - 1] - p).sqrMagnitude < 0.01f) return;
            pts[n++] = p;
        }

        private static Vector2 Normal(Vector2 a, Vector2 b)
        {
            Vector2 d = (b - a).normalized;
            return new Vector2(d.y, -d.x); // outward for a counter-clockwise outline
        }

        private Vector2 At(int i, float d) => pts[i] + miters[i] * d;

        private static void Quad(VertexHelper vh, Vector2 in0, Vector2 out0, Vector2 out1, Vector2 in1, Color cin, Color cout)
        {
            int s = vh.currentVertCount;
            vh.AddVert(in0, cin, Vector2.zero);
            vh.AddVert(out0, cout, Vector2.zero);
            vh.AddVert(out1, cout, Vector2.zero);
            vh.AddVert(in1, cin, Vector2.zero);
            vh.AddTriangle(s, s + 1, s + 2);
            vh.AddTriangle(s, s + 2, s + 3);
        }

        private void Fan(VertexHelper vh, float d, Color c)
        {
            int start = vh.currentVertCount;
            for (int i = 0; i < n; i++) vh.AddVert(At(i, d), c, Vector2.zero);
            for (int i = 1; i < n - 1; i++) vh.AddTriangle(start, start + i, start + i + 1);
        }

        private void Ring(VertexHelper vh, float d0, float d1, Color c0, Color c1)
        {
            int start = vh.currentVertCount;
            for (int i = 0; i < n; i++)
            {
                vh.AddVert(At(i, d0), c0, Vector2.zero);
                vh.AddVert(At(i, d1), c1, Vector2.zero);
            }
            for (int i = 0; i < n; i++)
            {
                int a = start + 2 * i, b = start + 2 * ((i + 1) % n);
                vh.AddTriangle(a, a + 1, b + 1);
                vh.AddTriangle(a, b + 1, b);
            }
        }
    }

    /// <summary>A plain horizontal rule (the boards' 1 px #3A3D42 dividers), at the top of its box (or the bottom).</summary>
    internal class NeonRule : MaskableGraphic
    {
        public bool glowDown = true;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            Color line = Neon.Line;
            float y = glowDown ? r.yMax : r.yMin, s = glowDown ? -1f : 1f;
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(r.xMin, y), line, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, y), line, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, y + s * 2f), line, Vector2.zero);
            vh.AddVert(new Vector3(r.xMin, y + s * 2f), line, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i, i + 2, i + 3);
        }

        /// <summary>A rule at the top-left corner (x, y) of parent, w wide (with glowDown false, its bottom edge at y).</summary>
        public static NeonRule Add(Transform parent, float x, float y, float w, bool glowDown = true)
        {
            var rt = MenuKit.TL(parent, "Rule", x, glowDown ? y : y - 10f, w, 12f);
            var g = rt.gameObject.AddComponent<NeonRule>();
            g.glowDown = glowDown;
            g.raycastTarget = false;
            return g;
        }
    }
}

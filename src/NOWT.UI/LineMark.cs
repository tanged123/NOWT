using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The small line icons of the menus: a magnifier, a cross, a chevron and a star. One mesh each, with an edge that fades over
    /// a pixel of the screen, so round and slanted lines are smooth at any size. (Boxes turned on their corner show steps.)
    /// </summary>
    internal sealed class LineMark : MaskableGraphic
    {
        private enum Shape { Lens, Cross, Left, Right, Down, Star }

        private Shape shape;
        private float width;
        private bool filled;

        /// <summary>A star drawn solid, not only its outline.</summary>
        public bool Filled { get => filled; set { if (filled != value) { filled = value; SetVerticesDirty(); } } }

        /// <summary>A magnifier centred at (cx, cy) in the parent's top-left space, size high and wide.</summary>
        public static LineMark Lens(Transform parent, float cx, float cy, float size, Color c) => Make(parent, "Magnifier", Shape.Lens, cx, cy, size, size * 0.115f, c);

        /// <summary>A ✕.</summary>
        public static LineMark Cross(Transform parent, float cx, float cy, float size, Color c) => Make(parent, "Cross", Shape.Cross, cx, cy, size, size * 0.18f, c);

        /// <summary>A chevron, 6 x 12 at scale 1.</summary>
        public static LineMark Chevron(Transform parent, float cx, float cy, Color c, bool left, float scale = 1f) =>
            Make(parent, "Chevron", left ? Shape.Left : Shape.Right, cx, cy, 12f * scale, 2.6f * scale, c);

        /// <summary>A five-pointed star.</summary>
        public static LineMark Star(Transform parent, float cx, float cy, float size, Color c) => Make(parent, "Star", Shape.Star, cx, cy, size, size * 0.075f, c);

        /// <summary>The same chevron pointing down: this opens a list.</summary>
        public static LineMark Down(Transform parent, float cx, float cy, Color c, float scale = 1f) =>
            Make(parent, "Chevron", Shape.Down, cx, cy, 12f * scale, 2.6f * scale, c);

        private static LineMark Make(Transform parent, string name, Shape shape, float cx, float cy, float size, float width, Color c)
        {
            LineMark m = MenuKit.TL(parent, name, cx - size / 2f, cy - size / 2f, size, size).gameObject.AddComponent<LineMark>();
            m.shape = shape;
            m.width = width;
            m.color = c;
            m.raycastTarget = false;
            return m;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            Vector2 mid = r.center;
            float s = r.width;
            Vector2 P(float x, float y) => mid + new Vector2(x, y) * s;
            switch (shape)
            {
                case Shape.Lens:
                    const int n = 28;
                    const float radius = 0.33f, off = 0.11f; // the ring stands up and left of the middle, the handle fills the corner
                    var ring = new Vector2[n];
                    for (int i = 0; i < n; i++)
                    {
                        float a = 2f * Mathf.PI * i / n;
                        ring[i] = P(-off + radius * Mathf.Cos(a), off + radius * Mathf.Sin(a));
                    }
                    Stroke(vh, ring, true);
                    float from = -off + radius * 0.7071f;
                    Stroke(vh, new[] { P(from, -from), P(0.45f, -0.45f) }, false);
                    break;
                case Shape.Cross:
                    Stroke(vh, new[] { P(-0.42f, -0.42f), P(0.42f, 0.42f) }, false);
                    Stroke(vh, new[] { P(-0.42f, 0.42f), P(0.42f, -0.42f) }, false);
                    break;
                case Shape.Star:
                    var star = new Vector2[10];
                    for (int i = 0; i < star.Length; i++)
                    {
                        float a = Mathf.PI * (0.5f + i / 5f), far = i % 2 == 0 ? 0.46f : 0.2f;
                        star[i] = P(far * Mathf.Cos(a), far * Mathf.Sin(a) - 0.04f);
                    }
                    if (filled)
                    {
                        int hub = vh.currentVertCount;
                        vh.AddVert(P(0f, -0.04f), color, Vector2.zero);
                        foreach (Vector2 p in star) vh.AddVert(p, color, Vector2.zero);
                        for (int i = 0; i < star.Length; i++) vh.AddTriangle(hub, hub + 1 + i, hub + 1 + (i + 1) % star.Length);
                    }
                    Stroke(vh, star, true);
                    break;
                case Shape.Down:
                    Stroke(vh, new[] { P(-0.5f, 0.25f), P(0f, -0.25f), P(0.5f, 0.25f) }, false);
                    break;
                default:
                    float tip = shape == Shape.Left ? -0.25f : 0.25f;
                    Stroke(vh, new[] { P(-tip, 0.5f), P(tip, 0f), P(-tip, -0.5f) }, false);
                    break;
            }
        }

        /// <summary>A line through the points, solid in the middle and fading out over one pixel at its sides and ends.</summary>
        private void Stroke(VertexHelper vh, Vector2[] p, bool closed)
        {
            float pixel = canvas != null && canvas.scaleFactor > 0f ? 1f / canvas.scaleFactor : 1f;
            float outer = (width + pixel) / 2f, inner = Mathf.Max(0f, (width - pixel) / 2f);
            Color solid = color, clear = color;
            clear.a = 0f;
            int first = vh.currentVertCount, count = p.Length;

            void Across(Vector2 at, Vector2 side, Color middle)
            {
                vh.AddVert(at - side * outer, clear, Vector2.zero);
                vh.AddVert(at - side * inner, middle, Vector2.zero);
                vh.AddVert(at + side * inner, middle, Vector2.zero);
                vh.AddVert(at + side * outer, clear, Vector2.zero);
            }

            int rows = 0;
            for (int i = 0; i < count; i++)
            {
                Vector2 before = i > 0 ? p[i - 1] : closed ? p[count - 1] : p[0] * 2f - p[1];
                Vector2 after = i < count - 1 ? p[i + 1] : closed ? p[0] : p[i] * 2f - p[i - 1];
                Vector2 d0 = (p[i] - before).normalized, d1 = (after - p[i]).normalized;
                Vector2 n0 = new Vector2(-d0.y, d0.x), n1 = new Vector2(-d1.y, d1.x);
                Vector2 side = (n0 + n1) / (1f + Vector2.Dot(n0, n1)); // the miter
                if (!closed && i == 0) { Across(p[i] - d1 * pixel, side, clear); rows++; }
                Across(p[i], side, solid);
                rows++;
                if (!closed && i == count - 1) { Across(p[i] + d0 * pixel, side, clear); rows++; }
            }
            for (int i = 0; i < (closed ? rows : rows - 1); i++)
            {
                int a = first + i * 4, b = first + (i + 1) % rows * 4;
                for (int k = 0; k < 3; k++)
                {
                    vh.AddTriangle(a + k, a + k + 1, b + k + 1);
                    vh.AddTriangle(a + k, b + k + 1, b + k);
                }
            }
        }
    }
}

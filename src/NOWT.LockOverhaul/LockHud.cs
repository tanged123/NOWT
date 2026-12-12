using UnityEngine;
using UnityEngine.UI;

namespace NOWT.LockOverhaul
{
    /// <summary>
    /// The seeker circles on their own HUD layer: the big circle (the seeker's field of view, round the
    /// nose) and the small lock circle that slides onto the target.
    /// </summary>
    internal static class LockHud
    {
        private const float SmallR = 16f;

        private static RectTransform layer;
        private static RingGraphic big, small;

        public static void Hide()
        {
            if (layer != null && layer.gameObject.activeSelf) layer.gameObject.SetActive(false);
        }

        /// <summary>Show the big circle at a canvas position (relative to the canvas centre).</summary>
        public static void Big(Vector2 center, float radius, Color color)
        {
            if (layer == null) Build();
            if (!layer.gameObject.activeSelf) layer.gameObject.SetActive(true);
            big.rectTransform.anchoredPosition = center;
            big.Set(radius, 1.6f, color);
        }

        public static void Small(bool on, Vector2 pos, Color color, float scale = 1f)
        {
            if (layer == null) Build();
            if (small.gameObject.activeSelf != on) small.gameObject.SetActive(on);
            if (!on) return;
            small.rectTransform.anchoredPosition = pos;
            small.Set(SmallR * scale, 2.4f, color);
        }

        private static void Build()
        {
            layer = HudCanvas.Layer("NOWT.LockOverhaul", 60);
            big = Ring("SeekerCircle");
            small = Ring("LockCircle");
            small.gameObject.SetActive(false);
        }

        private static RingGraphic Ring(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(layer, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = Vector2.zero;
            var g = go.AddComponent<RingGraphic>();
            g.raycastTarget = false;
            return g;
        }
    }

    /// <summary>
    /// An anti-aliased ring drawn as a mesh (any size, no texture): a coloured band with one-screen-pixel
    /// soft edges over a faint dark halo, so it reads on bright sky and dark ground alike.
    /// </summary>
    internal class RingGraphic : MaskableGraphic
    {
        private const int Segments = 96;
        private float radius = 50f, width = 2f;

        public void Set(float r, float w, Color c)
        {
            if (color != c) color = c;
            if (Mathf.Abs(r - radius) < 0.05f && w == width) return;
            radius = r; width = w;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            float aa = 1f / SpriteBaker.ScreenPxPerRef(1f); // one screen pixel in canvas units
            float hw = width / 2f;
            Color c = color;
            var halo = new Color(0.04f, 0.05f, 0.06f, 0.35f * c.a);
            var clear = new Color(c.r, c.g, c.b, 0f);
            var haloClear = new Color(halo.r, halo.g, halo.b, 0f);

            // Halo: a dark band one pixel wider on each side, under the colour.
            Band(vh, radius - hw - 1.5f - aa, radius - hw - 1.5f, haloClear, halo);
            Band(vh, radius - hw - 1.5f, radius + hw + 1.5f, halo, halo);
            Band(vh, radius + hw + 1.5f, radius + hw + 1.5f + aa, halo, haloClear);
            // Colour band with soft edges.
            Band(vh, radius - hw - aa, radius - hw, clear, c);
            Band(vh, radius - hw, radius + hw, c, c);
            Band(vh, radius + hw, radius + hw + aa, c, clear);
        }

        private static void Band(VertexHelper vh, float r0, float r1, Color c0, Color c1)
        {
            r0 = Mathf.Max(r0, 0f);
            int start = vh.currentVertCount;
            for (int i = 0; i <= Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                vh.AddVert(d * r0, c0, Vector2.zero);
                vh.AddVert(d * r1, c1, Vector2.zero);
            }
            for (int i = 0; i < Segments; i++)
            {
                int v = start + i * 2;
                vh.AddTriangle(v, v + 1, v + 3);
                vh.AddTriangle(v, v + 3, v + 2);
            }
        }
    }
}

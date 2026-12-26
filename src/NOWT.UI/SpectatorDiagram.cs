using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The watched unit from above in a ring: each part in the colour of its health, lost parts as a broken outline, and
    /// on the ring a red mark for every missile on its way, on the side it comes from. While a unit's shape is being
    /// made, or if it can't be, its map symbol stands in, coloured by its condition.
    /// </summary>
    internal sealed class SpectatorDiagram
    {
        private const float Room = 0.8f; // of the ring's width: what the unit may fill, corner to corner in a square

        private readonly RawImage picture;
        private readonly Image symbol;
        private readonly SpectatorRing ring;
        private readonly Texture2D texture;

        private Unit unit;
        private SpectatorShapes.Shape shape;
        private UnitPart[] parts;   // the unit's own, by the shape's numbers; null where it has none by that name
        private bool[] lost;
        private float[] health, painted;
        private Task<byte[]> painting;
        private Unit paintingFor;

        public SpectatorDiagram(Transform parent, float x, float y, float size)
        {
            RectTransform root = MenuKit.TL(parent, "Diagram", x, y, size, size);
            ring = Ui.Rect("Ring", root).gameObject.AddComponent<SpectatorRing>();
            ring.raycastTarget = false;
            Ui.Fill(ring.rectTransform);

            float side = size * Room, off = (size - side) / 2f;
            texture = new Texture2D(TopView.PictureSize, TopView.PictureSize, TextureFormat.RGBA32, false) { name = "NOWT.SpectatorDiagram", wrapMode = TextureWrapMode.Clamp };
            picture = MenuKit.TL(root, "Unit", off, off, side, side).gameObject.AddComponent<RawImage>();
            picture.raycastTarget = false;
            picture.texture = texture;
            picture.enabled = false;

            symbol = MenuKit.TL(root, "Symbol", size * 0.3f, size * 0.3f, size * 0.4f, size * 0.4f).gameObject.AddComponent<Image>();
            symbol.raycastTarget = false;
            symbol.preserveAspect = true;
        }

        public void Watch(Unit u)
        {
            unit = u;
            shape = null;
            parts = null;
            painted = null;
            picture.enabled = false;
            symbol.sprite = u.definition != null ? u.definition.mapIcon : null;
            symbol.enabled = symbol.sprite != null;
        }

        /// <summary>condition: what is left of the whole unit, 0 to 1. threats: bearings of the missiles, from the nose.</summary>
        public void Update(float condition, bool gone, List<float> threats)
        {
            ring.Set(threats);
            TopView.Fill(gone ? 0f : condition, out byte r, out byte g, out byte b);
            symbol.color = condition >= 0.995f && !gone ? Ui.HudInk : (Color)new Color32(r, g, b, 255);
            Show();

            if (parts == null)
            {
                shape = SpectatorShapes.Of(unit.definition);
                if (shape == null || shape.View == null) return;
                Match();
            }
            for (int i = 0; i < health.Length; i++) health[i] = Health(i, gone);
            if (painting != null || !Changed()) return;
            painted = (float[])health.Clone();
            float[] now = painted;
            TopView view = shape.View;
            Color32 ink = Ui.HudInk;
            paintingFor = unit;
            painting = Task.Run(() => view.Paint(now, ink.r, ink.g, ink.b));
        }

        private void Show()
        {
            if (painting == null || !painting.IsCompleted) return;
            Task<byte[]> done = painting;
            painting = null;
            if (done.IsFaulted) throw done.Exception;
            if (paintingFor != unit) return; // the camera moved on meanwhile
            texture.LoadRawTextureData(done.Result);
            texture.Apply(false);
            picture.enabled = true;
            symbol.enabled = false;
        }

        /// <summary>
        /// Finds the unit's own part for each part of the shape. They go by name, as in the game's damage diagram; parts
        /// that share a name are taken in the order both lists have.
        /// </summary>
        private void Match()
        {
            int n = shape.Parts.Count;
            parts = new UnitPart[n];
            lost = new bool[n];
            health = new float[n + 1]; // the last is for what belongs to no part
            var free = new Dictionary<string, Queue<UnitPart>>();
            bool someGone = false;
            foreach (UnitPart p in unit.partLookup)
            {
                if (p == null) { someGone = true; continue; }
                if (shape.Root >= 0 && p.transform == unit.transform) { parts[shape.Root] = p; continue; }
                if (!free.TryGetValue(p.name, out Queue<UnitPart> q)) free[p.name] = q = new Queue<UnitPart>();
                q.Enqueue(p);
            }
            for (int i = 0; i < n; i++)
            {
                if (parts[i] == null && free.TryGetValue(shape.Parts[i], out Queue<UnitPart> q) && q.Count > 0) parts[i] = q.Dequeue();
                // no such part: shot off and cleared away, if the unit misses any; otherwise it never counted as one
                if (parts[i] == null) lost[i] = someGone;
                else lost[i] = false;
            }
        }

        private float Health(int i, bool gone)
        {
            if (i >= parts.Length) return gone ? 0f : 1f;
            if (lost[i]) return TopView.Lost;
            UnitPart p = parts[i];
            if (ReferenceEquals(p, null)) return gone ? 0f : 1f;
            if (p == null || p.IsDetached()) { lost[i] = true; return TopView.Lost; }
            return Mathf.Clamp01(p.hitPoints / 100f);
        }

        /// <summary>By enough to see; a ship on fire loses a little every frame.</summary>
        private bool Changed()
        {
            if (painted == null) return true;
            for (int i = 0; i < health.Length; i++)
                if (Mathf.Abs(health[i] - painted[i]) > 0.03f || (health[i] < 0f) != (painted[i] < 0f) || (health[i] >= 0.995f) != (painted[i] >= 0.995f)) return true;
            return false;
        }
    }

    /// <summary>A thin ring with a tick every 30 degrees, and a red arc with an arrowhead where a missile comes from.</summary>
    internal sealed class SpectatorRing : MaskableGraphic
    {
        private const int Steps = 72;
        private readonly List<float> threats = new List<float>();

        public void Set(List<float> bearings)
        {
            bool same = bearings.Count == threats.Count;
            for (int i = 0; same && i < threats.Count; i++) same = Mathf.Abs(Mathf.DeltaAngle(threats[i], bearings[i])) < 1f;
            if (same) return;
            threats.Clear();
            threats.AddRange(bearings);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            Vector2 mid = r.center;
            float radius = Mathf.Min(r.width, r.height) / 2f - 14f;
            Color line = Neon.Dark;
            for (int i = 0; i < Steps; i++) Arc(vh, mid, radius, i * 360f / Steps, (i + 1) * 360f / Steps, 1.5f, line);
            for (int i = 0; i < 12; i++)
            {
                Vector2 d = Dir(i * 30f), side = new Vector2(d.y, -d.x) * 0.75f;
                Quad(vh, mid + d * (radius - 5f) - side, mid + d * (radius - 5f) + side, mid + d * radius + side, mid + d * radius - side, line);
            }
            foreach (float b in threats)
            {
                for (int i = -2; i < 2; i++) Arc(vh, mid, radius, b + i * 4f, b + (i + 1) * 4f, 5f, Ui.HudAlert);
                Vector2 d = Dir(b), side = new Vector2(d.y, -d.x);
                int v = vh.currentVertCount;
                vh.AddVert(mid + d * (radius + 4f), Ui.HudAlert, Vector2.zero);
                vh.AddVert(mid + d * (radius + 14f) + side * 6f, Ui.HudAlert, Vector2.zero);
                vh.AddVert(mid + d * (radius + 14f) - side * 6f, Ui.HudAlert, Vector2.zero);
                vh.AddTriangle(v, v + 1, v + 2);
            }
        }

        private static Vector2 Dir(float bearing) => new Vector2(Mathf.Sin(bearing * Mathf.Deg2Rad), Mathf.Cos(bearing * Mathf.Deg2Rad));

        private static void Arc(VertexHelper vh, Vector2 mid, float radius, float from, float to, float width, Color c)
        {
            Vector2 a = Dir(from), b = Dir(to);
            Quad(vh, mid + a * (radius - width / 2f), mid + a * (radius + width / 2f), mid + b * (radius + width / 2f), mid + b * (radius - width / 2f), c);
        }

        internal static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            int v = vh.currentVertCount;
            vh.AddVert(a, color, Vector2.zero);
            vh.AddVert(b, color, Vector2.zero);
            vh.AddVert(c, color, Vector2.zero);
            vh.AddVert(d, color, Vector2.zero);
            vh.AddTriangle(v, v + 1, v + 2);
            vh.AddTriangle(v, v + 2, v + 3);
        }
    }

    /// <summary>The last half minute of a figure as a line over a faint fill, the newest reading at the right edge.</summary>
    internal sealed class SpectatorGraph : MaskableGraphic
    {
        private Trace trace;
        private float[] heights;

        public void Set(Trace t)
        {
            trace = t;
            if (heights == null || heights.Length != t.Room) heights = new float[t.Room];
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            int n = trace != null ? trace.Heights(heights) : 0;
            if (n < 2) return;
            Rect r = rectTransform.rect;
            float step = r.width / (trace.Room - 1), x0 = r.xMax - (n - 1) * step;
            Color fill = color;
            fill.a *= 0.1f;
            for (int i = 0; i + 1 < n; i++)
            {
                Vector2 a = new Vector2(x0 + i * step, r.yMin + heights[i] * r.height), b = new Vector2(a.x + step, r.yMin + heights[i + 1] * r.height);
                SpectatorRing.Quad(vh, new Vector2(a.x, r.yMin), a, b, new Vector2(b.x, r.yMin), fill);
                Vector2 d = (b - a).normalized, side = new Vector2(-d.y, d.x) * 1f;
                SpectatorRing.Quad(vh, a - side, a + side, b + side, b - side, color);
            }
        }
    }
}

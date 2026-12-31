using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The watched unit from above in a ring, each part in the colour of its health. An aircraft shows the damage picture
    /// its own pilot has (<see cref="SpectatorGlyph"/>); any other unit is drawn from its model
    /// (<see cref="SpectatorShapes"/>), and the ring stays empty until that is ready. On the ring is a red mark for every
    /// missile on its way, on the side it comes from and brighter the nearer it is, and for an aircraft the radars on it (<see cref="SpectatorRadars"/>):
    /// faint when one only sweeps past, green when it sees the aircraft, amber when it has it targeted or locked, red when
    /// it guides a missile.
    /// </summary>
    internal sealed class SpectatorDiagram
    {
        private const float Room = 0.6f; // of the ring's width: what the unit may fill, so that the radars' names stand clear of it
        private const int Names = 8;     // radars named at once, the most dangerous first

        internal struct Threat
        {
            public float Bearing; // from the nose, clockwise
            public float Urgency; // 0 far off, 1 about to hit
        }

        private readonly RectTransform root;
        private readonly float full; // the size it is built in
        private float scale = 1f;
        private readonly RawImage picture;
        private readonly RectTransform middle; // where an aircraft's own picture goes
        private readonly float side;
        private readonly SpectatorRing ring;
        private readonly Texture2D texture;
        private readonly TextMeshProUGUI[] names = new TextMeshProUGUI[Names];
        private readonly Image[] plates = new Image[Names]; // behind each name, so that no line of a wide unit runs through it
        private readonly List<RingMarks.Name> groups = new List<RingMarks.Name>();

        private Unit unit;
        private SpectatorGlyph glyph;
        private SpectatorShapes.Shape shape;
        private UnitPart[] parts;   // the unit's own, by the shape's numbers; null where it has none by that name
        private bool[] lost;
        private float[] health, painted;
        private Task<byte[]> painting;
        private Unit paintingFor;

        public SpectatorDiagram(Transform parent, float x, float y, float size)
        {
            full = size;
            root = MenuKit.TL(parent, "Diagram", x, y, size, size);
            ring = Ui.Rect("Ring", root).gameObject.AddComponent<SpectatorRing>();
            ring.raycastTarget = false;
            Ui.Fill(ring.rectTransform);

            side = size * Room;
            float off = (size - side) / 2f;
            texture = new Texture2D(TopView.PictureSize, TopView.PictureSize, TextureFormat.RGBA32, false) { name = "NOWT.SpectatorDiagram", wrapMode = TextureWrapMode.Clamp };
            picture = MenuKit.TL(root, "Unit", off, off, side, side).gameObject.AddComponent<RawImage>();
            picture.raycastTarget = false;
            picture.texture = texture;
            picture.enabled = false;

            middle = MenuKit.TL(root, "Own", off, off, side, side);

            for (int i = 0; i < Names; i++)
            {
                plates[i] = MenuKit.Box(root, "RadarPlate", 0, 0, 10, 10, SortieKit.BoxBg);
                plates[i].rectTransform.anchorMin = plates[i].rectTransform.anchorMax = plates[i].rectTransform.pivot = new Vector2(0.5f, 0.5f);
                plates[i].gameObject.SetActive(false);
                names[i] = SortieKit.Label(root, "Radar", SortieKit.Face.TextMedium, 12, Ui.HudInk, 0, 0, 120, 40, 0f, TextAlignmentOptions.Center);
                names[i].lineSpacing = -30f;
                names[i].rectTransform.anchorMin = names[i].rectTransform.anchorMax = names[i].rectTransform.pivot = new Vector2(0.5f, 0.5f);
                names[i].gameObject.SetActive(false);
            }
        }

        /// <summary>Moves it and makes it smaller or larger. The radars' names stay as large as they were, to be read.</summary>
        public void Place(float x, float y, float size)
        {
            scale = size / full;
            root.anchoredPosition = new Vector2(x, -y);
            root.localScale = new Vector3(scale, scale, 1f);
            for (int i = 0; i < Names; i++) names[i].rectTransform.localScale = plates[i].rectTransform.localScale = new Vector3(1f / scale, 1f / scale, 1f);
        }

        /// <summary>A unit without a picture of its own has no ring either.</summary>
        public void Show(bool on)
        {
            if (root.gameObject.activeSelf != on) root.gameObject.SetActive(on);
        }

        public void Watch(Unit u)
        {
            unit = u;
            shape = null;
            parts = null;
            painted = null;
            picture.enabled = false;
            glyph?.Hide();
            glyph = SpectatorGlyph.Of(u.definition, middle, side);
            glyph?.Show(u);
        }

        /// <summary>
        /// threats: the missiles on their way. hull: what is left of a unit that is one single part with a
        /// strength of its own (0 to 1), or NaN. known: false draws it whole, for a unit whose damage can't be seen.
        /// </summary>
        public void Update(bool gone, float hull, List<Threat> threats, List<SpectatorRadars.Mark> radars, bool known = true)
        {
            ring.Set(threats, radars);
            Name(radars);
            Show();
            if (glyph != null) { glyph.Paint(gone, known); return; }

            if (parts == null)
            {
                shape = SpectatorShapes.Of(unit.definition);
                if (shape == null || shape.View == null) return;
                Match();
            }
            for (int i = 0; i < health.Length; i++) health[i] = gone || float.IsNaN(hull) ? Health(i, gone) : hull;
            if (painting != null || !Changed()) return;
            painted = (float[])health.Clone();
            float[] now = painted;
            TopView view = shape.View;
            Color32 ink = Ui.HudInk;
            paintingFor = unit;
            painting = Task.Run(() => view.Paint(now, ink.r, ink.g, ink.b));
        }

        /// <summary>What the radars are, just inside the ring at their bearing; those that point the same way, or would lie over each other, share a name.</summary>
        private void Name(List<SpectatorRadars.Mark> radars)
        {
            groups.Clear();
            foreach (SpectatorRadars.Mark m in radars) RingMarks.Add(groups, m.Label, m.Bearing);
            RingMarks.Place(groups, ring.Radius * scale);
            for (int i = 0; i < Names; i++)
            {
                bool used = i < groups.Count;
                if (names[i].gameObject.activeSelf != used) { names[i].gameObject.SetActive(used); plates[i].gameObject.SetActive(used); }
                if (!used) continue;
                RingMarks.Name g = groups[i];
                Ui.SetText(names[i], g.Text);
                names[i].color = SpectatorRing.ColorOf(radars[g.First]);
                names[i].rectTransform.anchoredPosition = plates[i].rectTransform.anchoredPosition = new Vector2(g.X, g.Y) / scale;
                plates[i].rectTransform.sizeDelta = new Vector2(2f * g.HalfW, 2f * g.HalfH);
            }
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

    /// <summary>
    /// A thin ring with a tick every 30 degrees, a red arc with an arrowhead where a missile comes from, and a bar
    /// across it at the bearing of each radar.
    /// </summary>
    internal sealed class SpectatorRing : MaskableGraphic
    {
        private const int Steps = 72;
        private readonly List<SpectatorDiagram.Threat> threats = new List<SpectatorDiagram.Threat>();
        private readonly List<SpectatorRadars.Mark> radars = new List<SpectatorRadars.Mark>();

        public float Radius => Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) / 2f - 14f;

        public static Color ColorOf(SpectatorRadars.Mark m)
        {
            Color c = m.Tier == RwrMath.Tier.Lethal ? Ui.HudAlert : m.Tier == RwrMath.Tier.Critical ? Ui.Amber : m.Detected ? HudB.Ink : HudB.InkDim;
            c.a *= 1f - 0.8f * m.Age;
            return c;
        }

        public void Set(List<SpectatorDiagram.Threat> missiles, List<SpectatorRadars.Mark> marks)
        {
            // a radar's mark fades, so while there are any it is drawn anew
            bool same = marks.Count == 0 && radars.Count == 0 && missiles.Count == threats.Count;
            for (int i = 0; same && i < threats.Count; i++) 
                same = Mathf.Abs(Mathf.DeltaAngle(threats[i].Bearing, missiles[i].Bearing)) < 1f && Mathf.Abs(threats[i].Urgency - missiles[i].Urgency) < 0.02f;
            if (same) return;
            threats.Clear();
            threats.AddRange(missiles);
            radars.Clear();
            radars.AddRange(marks);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = rectTransform.rect;
            Vector2 mid = r.center;
            float radius = Radius;
            Color line = SortieKit.Edge;
            for (int i = 0; i < Steps; i++) Arc(vh, mid, radius, i * 360f / Steps, (i + 1) * 360f / Steps, 1.5f, line);
            for (int i = 0; i < 12; i++)
            {
                Vector2 d = Dir(i * 30f), side = new Vector2(d.y, -d.x) * 0.75f;
                Quad(vh, mid + d * (radius - 5f) - side, mid + d * (radius - 5f) + side, mid + d * radius + side, mid + d * radius - side, line);
            }
            for (int i = 0; i < radars.Count; i++)
            {
                SpectatorRadars.Mark m = radars[i];
                bool covered = false; // by the bar of a more dangerous radar in nearly the same place
                for (int j = 0; j < i && !covered; j++) covered = Mathf.Abs(Mathf.DeltaAngle(m.Bearing, radars[j].Bearing)) < RingMarks.BarsApart;
                if (covered) continue;
                Vector2 d = Dir(m.Bearing), side = new Vector2(d.y, -d.x) * (m.Tier == RwrMath.Tier.Aware ? 1.5f : 2.5f);
                Quad(vh, mid + d * (radius - 7f) - side, mid + d * (radius - 7f) + side, mid + d * (radius + 5f) + side, mid + d * (radius + 5f) - side, ColorOf(m));
            }
            foreach (SpectatorDiagram.Threat t in threats)
            {
                float b = t.Bearing;
                Color red = Ui.HudAlert;
                red.a *= Mathf.Lerp(0.4f, 1f, t.Urgency);
                for (int i = -2; i < 2; i++) Arc(vh, mid, radius, b + i * 4f, b + (i + 1) * 4f, 5f, red);
                Vector2 d = Dir(b), side = new Vector2(d.y, -d.x);
                int v = vh.currentVertCount;
                vh.AddVert(mid + d * (radius + 4f), red, Vector2.zero);
                vh.AddVert(mid + d * (radius + 14f) + side * 6f, red, Vector2.zero);
                vh.AddVert(mid + d * (radius + 14f) - side * 6f, red, Vector2.zero);
                vh.AddTriangle(v, v + 1, v + 2);
            }
        }

        internal static Vector2 Dir(float bearing) => new Vector2(Mathf.Sin(bearing * Mathf.Deg2Rad), Mathf.Cos(bearing * Mathf.Deg2Rad));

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
            // The whole half minute has a base line, so that a graph which has just begun doesn't look cut off.
            Rect r = rectTransform.rect;
            Color ground = color;
            ground.a *= 0.25f;
            SpectatorRing.Quad(vh, new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMin + 1f), new Vector2(r.xMax, r.yMin + 1f), new Vector2(r.xMax, r.yMin), ground);
            int n = trace != null ? trace.Heights(heights) : 0;
            if (n < 2) return;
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

using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// A moving piece of the damage diagram: the pixels of its texture, turned by a flat map, and faded out where they
    /// pass over the parts that stay put (a swept wing goes under the fuselage). Drawn as a grid of small cells so the
    /// fade can follow the outline.
    /// </summary>
    internal sealed class GlyphLayer : MaskableGraphic
    {
        private const int Cell = 8; // texture pixels

        private Texture2D texture;
        private bool[] cover;     // the parts that stay, texture sized; null: nothing hides this piece
        private RectInt area;     // where the piece is on the texture
        private Rect drawn;       // where the whole texture goes, in this rect's own units
        private FlatMap map = FlatMap.Identity;

        public override Texture mainTexture => texture != null ? texture : s_WhiteTexture;

        public void Setup(Texture2D tex, RectInt used, Rect target, bool[] coverMask)
        {
            texture = tex;
            area = used;
            drawn = target;
            cover = coverMask;
            SetAllDirty();
        }

        public void Turn(FlatMap m)
        {
            map = m;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (texture == null || area.width <= 0 || area.height <= 0) return;
            int w = texture.width, h = texture.height;
            int nx = Mathf.CeilToInt(area.width / (float)Cell), ny = Mathf.CeilToInt(area.height / (float)Cell);
            for (int j = 0; j <= ny; j++)
                for (int i = 0; i <= nx; i++)
                {
                    float px = Mathf.Min(area.xMin + i * Cell, area.xMax), py = Mathf.Min(area.yMin + j * Cell, area.yMax);
                    float x = drawn.xMin + px / w * drawn.width, y = drawn.yMin + py / h * drawn.height;
                    var at = new Vector2(map.X(x, y), map.Y(x, y));
                    Color32 c = color;
                    if (Covered(at, w, h)) c.a = 0;
                    vh.AddVert(at, c, new Vector2(px / w, py / h));
                }
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int v = j * (nx + 1) + i;
                    vh.AddTriangle(v, v + nx + 1, v + nx + 2);
                    vh.AddTriangle(v, v + nx + 2, v + 1);
                }
        }

        private bool Covered(Vector2 at, int w, int h)
        {
            if (cover == null) return false;
            int x = (int)((at.x - drawn.xMin) / drawn.width * w), y = (int)((at.y - drawn.yMin) / drawn.height * h);
            return x >= 0 && y >= 0 && x < w && y < h && cover[y * w + x];
        }
    }

    /// <summary>Turns a damage picture (the red patch of a hit part) with the piece it belongs to.</summary>
    internal sealed class GlyphTurn : BaseMeshEffect
    {
        private RectTransform diagram;
        private FlatMap map = FlatMap.Identity;

        public void Turn(RectTransform on, FlatMap m)
        {
            diagram = on;
            map = m;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || diagram == null) return;
            Matrix4x4 to = diagram.worldToLocalMatrix * transform.localToWorldMatrix, back = to.inverse;
            UIVertex v = default;
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                Vector3 p = to.MultiplyPoint3x4(v.position);
                v.position = back.MultiplyPoint3x4(new Vector3(map.X(p.x, p.y), map.Y(p.x, p.y), p.z));
                vh.SetUIVertex(v, i);
            }
        }
    }
}

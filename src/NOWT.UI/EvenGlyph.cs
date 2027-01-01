using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The outline of an aircraft's damage picture with its lines at the strength and weight all aircraft share
    /// (<see cref="EvenLines"/>). One that is only an outline gets the seams between the aircraft's parts as well
    /// (<see cref="PartLines"/>). Made once per picture. The redrawing takes 30 to 500 ms, so it happens on
    /// another thread, and the old picture shows until then.
    /// </summary>
    internal sealed class EvenGlyph
    {
        private static readonly Dictionary<Sprite, EvenGlyph> glyphs = new Dictionary<Sprite, EvenGlyph>();

        private readonly Sprite original;
        private readonly int width, height;
        private Task<Redrawn> work;
        private Sprite result; // the original's own when it can't be redrawn

        private sealed class Redrawn
        {
            public byte[] Pixels; // null: as it was
            public int Width, Height;
            public byte[] Empty;  // the picture as it was, when its parts are needed to draw it
        }

        private EvenGlyph(Sprite sprite)
        {
            original = sprite;
            Rect whole = sprite.rect;
            width = Mathf.RoundToInt(whole.width);
            height = Mathf.RoundToInt(whole.height);
            byte[] pixels = Read(sprite, width, height);
            work = Task.Run(() =>
            {
                if (PartLines.Empty(pixels, width, height)) return new Redrawn { Empty = pixels };
                byte[] made = EvenLines.Redraw(pixels, width, height, out int w, out int h);
                return new Redrawn { Pixels = made, Width = w, Height = h };
            });
        }

        /// <summary>The redrawn picture, or null while it is being made.</summary>
        /// <param name="picture">Shows the damage picture.</param>
        /// <param name="parts">Show the filled pictures of the aircraft's parts, laid out over it.</param>
        public static Sprite WhenReady(Image picture, IEnumerable<Image> parts)
        {
            EvenGlyph g = Of(picture.sprite);
            if (g == null) return picture.sprite;
            if (g.result != null) return g.result;
            if (!g.work.IsCompleted) return null;
            if (g.work.Status == TaskStatus.RanToCompletion && g.work.Result.Empty != null)
            {
                g.DrawParts(g.work.Result.Empty, picture, parts);
                return null;
            }
            return g.Finish();
        }

        private void DrawParts(byte[] pixels, Image picture, IEnumerable<Image> images)
        {
            var parts = new List<PartLines.Part>();
            try
            {
                foreach (Image i in images)
                    if (i != null && i.sprite != null && i.enabled) parts.Add(PartOf(i, picture));
            }
            catch (Exception e)
            {
                parts.Clear(); // the outline alone
                Plugin.Log.LogWarning($"HUD: the damage picture {original.name} gets no lines between its parts: {e.Message}");
            }
            work = Task.Run(() =>
            {
                byte[] made = PartLines.Draw(pixels, width, height, parts, out int w, out int h);
                return new Redrawn { Pixels = made, Width = w, Height = h };
            });
        }

        /// <summary>A part's picture, and how to get from a point of the whole picture to one of its own.</summary>
        private static PartLines.Part PartOf(Image image, Image whole)
        {
            var part = new PartLines.Part();
            part.Lit = MovingGlyph.Filled(image.sprite, out part.Width, out part.Height);
            Rect all = MovingGlyph.Frame(whole), own = MovingGlyph.Drawn(image);
            Matrix4x4 to = image.rectTransform.worldToLocalMatrix * whole.rectTransform.localToWorldMatrix;
            Vector2 At(float x, float y)
            {
                Vector3 p = to.MultiplyPoint3x4(new Vector3(all.x + x * all.width, all.y + y * all.height, 0f));
                return new Vector2((p.x - own.x) / own.width, (p.y - own.y) / own.height);
            }
            Vector2 origin = At(0f, 0f), across = At(1f, 0f) - origin, up = At(0f, 1f) - origin;
            part.Ux = across.x; part.Uy = up.x; part.U0 = origin.x;
            part.Vx = across.y; part.Vy = up.y; part.V0 = origin.y;
            return part;
        }

        private static EvenGlyph Of(Sprite sprite)
        {
            if (sprite == null) return null;
            if (glyphs.TryGetValue(sprite, out EvenGlyph g)) return g;
            try { g = new EvenGlyph(sprite); }
            catch (Exception e)
            {
                g = null;
                Plugin.Log.LogWarning($"HUD: the damage picture {sprite.name} keeps its own lines: {e.Message}");
            }
            glyphs[sprite] = g;
            return g;
        }

        private Sprite Finish()
        {
            if (result != null) return result;
            try
            {
                Redrawn made = work.GetAwaiter().GetResult();
                result = made.Pixels == null ? original : Make(made.Pixels, made.Width, made.Height);
            }
            catch (Exception e)
            {
                result = original;
                Plugin.Log.LogWarning($"HUD: the damage picture {original.name} keeps its own lines: {e.Message}");
            }
            work = null;
            // Asked for again, for a diagram that already shows it, it stays as it is.
            if (!glyphs.ContainsKey(result)) glyphs[result] = this;
            return result;
        }

        private Sprite Make(byte[] pixels, int w, int h)
        {
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                name = original.name, hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear,
            };
            texture.SetPixelData(pixels, 0);
            texture.Apply(true, true);
            // As large as the original in the game's units, in case a layout asks for it.
            var pivot = new Vector2(original.pivot.x / original.rect.width, original.pivot.y / original.rect.height);
            Sprite made = Sprite.Create(texture, new Rect(0, 0, w, h), pivot, original.pixelsPerUnit * w / width, 0, SpriteMeshType.FullRect);
            made.name = original.name;
            made.hideFlags = HideFlags.HideAndDontSave;
            return made;
        }

        /// <summary>The whole picture, with the empty margins that Unity trims off some, through the graphics card.</summary>
        private static byte[] Read(Sprite sprite, int width, int height)
        {
            Texture2D source = sprite.texture;
            Rect part = sprite.textureRect;
            Vector2 margin = sprite.textureRectOffset;
            RenderTexture before = RenderTexture.active;
            RenderTexture all = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D copy = null;
            try
            {
                Graphics.Blit(source, all);
                RenderTexture.active = all;
                copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
                copy.SetPixelData(new byte[width * height * 4], 0);
                copy.ReadPixels(part, Mathf.RoundToInt(margin.x), Mathf.RoundToInt(margin.y), false);
                return copy.GetRawTextureData();
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(all);
                if (copy != null) UnityEngine.Object.Destroy(copy);
            }
        }
    }
}

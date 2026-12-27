using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The outline of an aircraft's damage picture with its lines at the strength and weight all aircraft share
    /// (<see cref="EvenLines"/>). Made once per picture. The redrawing takes some 30 ms, so a spectator who switches
    /// units gets it from another thread and sees the old lines until then.
    /// </summary>
    internal sealed class EvenGlyph
    {
        private static readonly Dictionary<Sprite, EvenGlyph> glyphs = new Dictionary<Sprite, EvenGlyph>();

        private readonly Sprite original;
        private readonly int width, height;
        private Task<(byte[] Pixels, int Width, int Height)> work;
        private Sprite result; // the original's own when it can't be redrawn

        private EvenGlyph(Sprite sprite)
        {
            original = sprite;
            Rect whole = sprite.rect;
            width = Mathf.RoundToInt(whole.width);
            height = Mathf.RoundToInt(whole.height);
            byte[] pixels = Read(sprite, width, height);
            work = Task.Run(() =>
            {
                byte[] made = EvenLines.Redraw(pixels, width, height, out int w, out int h);
                return (made, w, h);
            });
        }

        /// <summary>The redrawn picture. Waits for it if need be: for the moment the pilot's own aircraft appears.</summary>
        public static Sprite Now(Sprite sprite) => Of(sprite)?.Finish() ?? sprite;

        /// <summary>The redrawn picture, or null while it is being made.</summary>
        public static Sprite WhenReady(Sprite sprite)
        {
            EvenGlyph g = Of(sprite);
            if (g == null) return sprite;
            return g.result != null || g.work.IsCompleted ? g.Finish() : null;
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
                (byte[] pixels, int w, int h) = work.GetAwaiter().GetResult();
                result = pixels == null ? original : Make(pixels, w, h);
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

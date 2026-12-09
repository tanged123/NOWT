using System;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// Anti-aliased HUD shapes. The overlay canvas gets no MSAA, so every shape is a baked sprite whose
    /// edge ramps over exactly one *screen* pixel. Callers re-bake when the resolution or their scale
    /// changes, so the edge stays one pixel soft at any size.
    /// </summary>
    internal static class SpriteBaker
    {
        private static readonly Color Dark = new Color(0.04f, 0.05f, 0.06f);

        /// <summary>Screen pixels per reference pixel at this scale (the canvas scaler's factor times it).</summary>
        public static float ScreenPxPerRef(float scale)
        {
            float canvas = HudCanvas.Rect != null ? HudCanvas.Rect.localScale.x : 0f;
            if (canvas <= 0f) canvas = HudLayoutMath.ScaleFactor(Screen.width, Screen.height, NowtCore.Cfg.HudScale.Value); // before the first layout
            return Mathf.Max(canvas * scale, 0.05f);
        }

        public static void Free(Sprite sp)
        {
            if (sp == null) return;
            if (sp.texture != null) UnityEngine.Object.Destroy(sp.texture);
            UnityEngine.Object.Destroy(sp);
        }

        /// <summary>
        /// Bakes a white shape with a dark outline from a signed distance function (reference pixels,
        /// negative inside), for px screen pixels per reference pixel. Edges ramp over one screen pixel,
        /// sampled at about 2 texels per screen pixel (at least 2 per reference pixel), so the shape is
        /// smooth without relying on mipmaps.
        /// </summary>
        public static Sprite Bake(float px, float x0, float y0, float w, float h, Func<float, float, float> sd,
            float fillA, float outlineW, float outlineA)
        {
            int S = Mathf.Clamp(Mathf.CeilToInt(px * 2f), 2, 8);
            float aa = Mathf.Min(1f / px, 2f); // one screen pixel in reference pixels (capped by the sprites' 2px padding)
            int tw = Mathf.Max(1, Mathf.CeilToInt(w * S)), th = Mathf.Max(1, Mathf.CeilToInt(h * S));
            // Mipmapped: shown well below 4 texels per pixel once scaled down.
            var tex = new Texture2D(tw, th, TextureFormat.ARGB32, true)
            {
                hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp
            };
            var pix = new Color[tw * th];
            for (int j = 0; j < th; j++)
            for (int i = 0; i < tw; i++)
            {
                float d = sd(x0 + (i + 0.5f) / S, y0 + (j + 0.5f) / S);
                float fill = fillA * Mathf.Clamp01(0.5f - d / aa);
                float edge = outlineA * Mathf.Clamp01(0.5f - (d - outlineW) / aa) * (1f - fill);
                float a = fill + edge;
                Color col = a > 0f ? (Color.white * fill + Dark * edge) / a : Color.white;
                col.a = a;
                pix[j * tw + i] = col;
            }
            tex.SetPixels(pix, 0);
            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, tw, th), new Vector2(0.5f, 0.5f));
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }
    }
}

using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>Part of a screen left free by a menu, in canvas units from the top left.</summary>
    internal struct FreeArea
    {
        public float x, y, w, h;
        public FreeArea(float x, float y, float w, float h) { this.x = x; this.y = y; this.w = w; this.h = h; }
    }

    /// <summary>Where a view's subject goes: its centre on the screen (-1 to 1, right and up) and the picture's size (1 = as is).</summary>
    internal struct Framing
    {
        public float x, y, scale;
    }

    /// <summary>
    /// Fits an aircraft into the part of the screen a menu leaves free. Sizes of things in the world are in metres, sizes
    /// on the screen are tangents of half angles, as a camera's projection has them. No game or Unity types.
    /// </summary>
    internal static class ViewFraming
    {
        /// <summary>The picture is never made smaller than this, however little room there is.</summary>
        public const float MinScale = 0.5f;
        /// <summary>Share of a free area the aircraft may take.</summary>
        public const float Fill = 0.95f;

        /// <summary>
        /// Half the room an aircraft needs whichever way it is turned, so the view doesn't pump while it turns: the
        /// circle its length or span sweeps, seen from a distance and a height above it, and its own height.
        /// </summary>
        public static void Need(float length, float width, float height, float distance, float cameraUp, out float halfW, out float halfH)
        {
            float r = 0.5f * Math.Max(length, width);
            float d = Math.Max(distance, r * 1.2f + 0.1f);
            halfW = r / (float)Math.Sqrt(d * d - r * r);
            float tilt = Math.Min(1f, Math.Abs(cameraUp) / d);
            halfH = (0.6f * height + r * tilt) / (d - 0.5f * r);
        }

        /// <summary>
        /// Takes the free area that shows the aircraft largest, centres it there and makes the picture smaller only if
        /// it wouldn't fit. The canvas is canvasW x canvasH; tanV is the camera's vertical half angle.
        /// </summary>
        public static Framing Fit(IEnumerable<FreeArea> areas, float canvasW, float canvasH, float tanV, float halfW, float halfH)
        {
            var best = new Framing { scale = 1f };
            float bestFit = 0f, perUnit = 2f * tanV / canvasH; // pixels are square: one canvas unit is this much tangent both ways
            foreach (FreeArea a in areas)
            {
                if (a.w <= 0f || a.h <= 0f) continue;
                float fit = Math.Min(a.w * 0.5f * perUnit / halfW, a.h * 0.5f * perUnit / halfH) * Fill;
                if (fit <= bestFit) continue;
                bestFit = fit;
                best.x = (a.x + a.w * 0.5f) / canvasW * 2f - 1f;
                best.y = 1f - (a.y + a.h * 0.5f) / canvasH * 2f;
                best.scale = Math.Max(MinScale, Math.Min(1f, fit));
            }
            return best;
        }
    }
}

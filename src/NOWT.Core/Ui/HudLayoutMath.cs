using System;

namespace NOWT
{
    /// <summary>
    /// The arithmetic behind the HUD canvas.
    ///
    /// The HUD is designed on a 1920x1080 board. On any screen the canvas is scaled so that the whole board fits
    /// in both directions (Unity calls this "Expand"): a 16:9 screen shows exactly the board, a wider screen
    /// (21:9, 32:9) gets extra width and a taller one (16:10, 4:3) gets extra height, but never less than the
    /// board in either direction. So nothing designed for 1920x1080 is ever pushed off screen or squashed, and
    /// elements pinned to an edge stay the designed distance from it.
    /// </summary>
    internal static class HudLayoutMath
    {
        /// <summary>The design board, in reference pixels.</summary>
        public const float RefWidth = 1920f, RefHeight = 1080f;
        /// <summary>The design board's aspect ratio (16:9). The HUD area is never narrower than this.</summary>
        public const float RefAspect = RefWidth / RefHeight;
        /// <summary>Limits of the player's HUD scale setting.</summary>
        public const float MinHudScale = 0.5f, MaxHudScale = 2f;

        /// <summary>
        /// Screen pixels per reference pixel: the largest factor at which the whole 1920x1080 board still fits
        /// the screen, times the player's HUD scale (clamped to 0.5..2). A HUD scale below 1 makes everything
        /// smaller and gives the canvas more room; above 1 makes it larger. Returns 1 for an empty screen.
        /// </summary>
        public static float ScaleFactor(float screenWidth, float screenHeight, float hudScale)
        {
            if (!(screenWidth > 0f) || !(screenHeight > 0f)) return 1f;
            float fit = Math.Min(screenWidth / RefWidth, screenHeight / RefHeight);
            return fit * Clamp(hudScale, MinHudScale, MaxHudScale);
        }

        /// <summary>Size of the canvas in reference pixels for this screen and HUD scale.</summary>
        public static (float width, float height) CanvasSize(float screenWidth, float screenHeight, float hudScale)
        {
            float f = ScaleFactor(screenWidth, screenHeight, hudScale);
            return (Math.Max(screenWidth, 0f) / f, Math.Max(screenHeight, 0f) / f);
        }

        /// <summary>
        /// Width of the centred area the HUD is laid out in, in reference pixels. With maxAspect 0 or less the
        /// HUD uses the whole canvas. Otherwise it is held to canvasHeight * maxAspect, so on a very wide screen
        /// the corner panels stay near the centre of view instead of at the far edges. The limit is never
        /// narrower than 16:9 (the design board) and never wider than the canvas.
        /// </summary>
        public static float AreaWidth(float canvasWidth, float canvasHeight, float maxAspect)
        {
            if (!(maxAspect > 0f)) return canvasWidth;
            float limit = canvasHeight * Math.Max(maxAspect, RefAspect);
            return Math.Min(canvasWidth, limit);
        }

        /// <summary>
        /// Converts a box from the design board (top-left corner x, y in reference pixels, y down, and its size)
        /// to the RectTransform anchoredPosition that puts it in the same spot on a 1920x1080 canvas when it is
        /// pinned to the given anchor and pivot (both 0..1, y up, as Unity has them). On a canvas of any other
        /// size the box then keeps its designed distance from that anchor: anchor (1, 1) keeps it the same
        /// distance from the top-right corner, (0.5, 0.5) the same offset from the centre, and so on.
        /// </summary>
        public static (float x, float y) DesignToAnchored(
            float anchorX, float anchorY, float pivotX, float pivotY,
            float designX, float designY, float width, float height)
        {
            // Both points measured from the board's top-left corner, y down.
            float pivotPointX = designX + pivotX * width;
            float pivotPointY = designY + (1f - pivotY) * height;
            float anchorPointX = anchorX * RefWidth;
            float anchorPointY = (1f - anchorY) * RefHeight;
            // anchoredPosition is the pivot relative to the anchor, y up.
            return (pivotPointX - anchorPointX, anchorPointY - pivotPointY);
        }

        /// <summary>
        /// Right inset for a panel pinned to the top-right corner that shares the right edge with a panel pinned
        /// to the bottom-right corner (the missile radar above the minimap). When the canvas is tall enough for
        /// both plus the gap, the top panel keeps its designed inset. When it is too short, as at a large HUD
        /// scale, the top panel moves left so it clears the bottom panel by the gap instead of covering it.
        /// All values are in canvas units.
        /// </summary>
        public static float TopRightInsetClearOf(
            float canvasHeight, float topInset, float topHeight, float topRightInset,
            float bottomInset, float bottomHeight, float bottomRightInset, float bottomWidth, float gap)
        {
            bool stacks = topInset + topHeight + gap + bottomHeight + bottomInset <= canvasHeight;
            if (stacks) return topRightInset;
            return Math.Max(topRightInset, bottomRightInset + bottomWidth + gap);
        }

        private static float Clamp(float v, float min, float max)
        {
            if (float.IsNaN(v)) return 1f;
            return v < min ? min : v > max ? max : v;
        }

        /// <summary>
        /// Font size that makes a text fit a width: maxSize if it fits there, else scaled down in proportion,
        /// but never below minSize. preferredWidthAtMax is the text's width drawn at maxSize.
        /// </summary>
        public static float FitFontSize(float maxSize, float minSize, float preferredWidthAtMax, float width)
        {
            if (preferredWidthAtMax <= width || preferredWidthAtMax <= 0f) return maxSize;
            float size = maxSize * Math.Max(0f, width) / preferredWidthAtMax;
            return size < minSize ? minSize : size;
        }

        /// <summary>
        /// Where a box's bottom edge has to go so it clears every block it overlaps, moving only up. Boxes and
        /// blocks are { left, right, bottom, top } in one space. A block the box clears already is ignored;
        /// moving above one block can land the box on another, so it repeats until nothing overlaps.
        /// Returns the new bottom (the old one if nothing overlapped).
        /// </summary>
        public static float ClearAbove(float left, float right, float bottom, float top, float[][] blocks, float gap)
        {
            float h = top - bottom;
            for (int pass = 0; pass <= (blocks?.Length ?? 0); pass++)
            {
                bool moved = false;
                foreach (float[] b in blocks ?? Array.Empty<float[]>())
                {
                    if (b == null || b.Length < 4) continue;
                    bool overlaps = left < b[1] && right > b[0] && bottom < b[3] + gap && bottom + h > b[2];
                    if (!overlaps) continue;
                    bottom = b[3] + gap;
                    moved = true;
                }
                if (!moved) break;
            }
            return bottom;
        }
    }
}

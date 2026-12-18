using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class HudLayoutMathTests
    {
        private const float Eps = 0.01f;

        [Theory]
        [InlineData(1920, 1080, 1.0)]       // 16:9 1080p: the design board exactly
        [InlineData(2560, 1440, 1.3333)]    // 16:9 1440p
        [InlineData(3840, 2160, 2.0)]       // 16:9 4K
        [InlineData(2560, 1080, 1.0)]       // 21:9 (2560x1080): fit by height
        [InlineData(3440, 1440, 1.3333)]    // 21:9 (3440x1440): fit by height
        [InlineData(5120, 1440, 1.3333)]    // 32:9: fit by height
        [InlineData(1920, 1200, 1.0)]       // 16:10: fit by width
        [InlineData(1024, 768, 0.5333)]     // 4:3: fit by width
        public void ScaleFactor_FitsTheWholeBoard(float w, float h, float expected)
        {
            Assert.Equal(expected, HudLayoutMath.ScaleFactor(w, h, 1f), 3);
        }

        [Theory]
        [InlineData(1920, 1080)]
        [InlineData(2560, 1080)]
        [InlineData(3440, 1440)]
        [InlineData(5120, 1440)]
        [InlineData(1920, 1200)]
        [InlineData(1280, 1024)]
        [InlineData(1366, 768)]
        [InlineData(3840, 1600)]
        public void CanvasSize_IsNeverSmallerThanTheBoard(float w, float h)
        {
            (float cw, float ch) = HudLayoutMath.CanvasSize(w, h, 1f);
            Assert.True(cw >= HudLayoutMath.RefWidth - Eps, $"canvas width {cw}");
            Assert.True(ch >= HudLayoutMath.RefHeight - Eps, $"canvas height {ch}");
            // and matches the board exactly in at least one direction
            Assert.True(System.Math.Abs(cw - HudLayoutMath.RefWidth) < Eps || System.Math.Abs(ch - HudLayoutMath.RefHeight) < Eps);
        }

        [Fact]
        public void CanvasSize_Ultrawide_GetsExtraWidthAtFullHeight()
        {
            (float cw, float ch) = HudLayoutMath.CanvasSize(3440, 1440, 1f);
            Assert.Equal(2580f, cw, 1);
            Assert.Equal(1080f, ch, 1);
        }

        [Fact]
        public void HudScale_BelowOne_GivesMoreRoom_AboveOne_Less()
        {
            (float smallW, float smallH) = HudLayoutMath.CanvasSize(1920, 1080, 0.8f);
            Assert.Equal(2400f, smallW, 1);
            Assert.Equal(1350f, smallH, 1);
            Assert.Equal(1.25f * 1.0f, HudLayoutMath.ScaleFactor(1920, 1080, 1.25f), 3);
        }

        [Theory]
        [InlineData(0.1f, 0.5f)]
        [InlineData(5f, 2f)]
        [InlineData(float.NaN, 1f)]
        public void HudScale_IsClamped(float setting, float applied)
        {
            Assert.Equal(applied, HudLayoutMath.ScaleFactor(1920, 1080, setting), 3);
        }

        [Theory]
        [InlineData(0, 1080)]
        [InlineData(1920, 0)]
        [InlineData(-5, -5)]
        public void ScaleFactor_EmptyScreen_IsOne(float w, float h)
        {
            Assert.Equal(1f, HudLayoutMath.ScaleFactor(w, h, 1f));
        }

        [Fact]
        public void AreaWidth_NoLimit_IsTheCanvas()
        {
            Assert.Equal(3640f, HudLayoutMath.AreaWidth(3640f, 1080f, 0f));
            Assert.Equal(3640f, HudLayoutMath.AreaWidth(3640f, 1080f, -1f));
        }

        [Fact]
        public void AreaWidth_LimitsUltrawideToTheChosenShape()
        {
            // 32:9 canvas held to 21:9 (43:18)
            float w = HudLayoutMath.AreaWidth(3640f, 1080f, 43f / 18f);
            Assert.Equal(1080f * 43f / 18f, w, 1);
        }

        [Fact]
        public void AreaWidth_NeverNarrowerThanTheBoard_NorWiderThanTheCanvas()
        {
            Assert.Equal(1920f, HudLayoutMath.AreaWidth(2580f, 1080f, 1.2f), 1); // limit below 16:9 is raised to 16:9
            Assert.Equal(1920f, HudLayoutMath.AreaWidth(1920f, 1200f, 3f), 1);   // 16:10 canvas: limit wider than the canvas
        }

        [Theory]
        // anchor, pivot, design box -> expected anchoredPosition
        [InlineData(0f, 1f, 0f, 1f, 32f, 32f, 100f, 50f, 32f, -32f)]           // top-left, as Ui.Place had it
        [InlineData(1f, 1f, 0f, 1f, 1616.5f, 285f, 320f, 62f, -303.5f, -285f)] // top-right pinned
        [InlineData(0f, 0f, 0f, 1f, 381f, 894f, 120f, 60f, 381f, 186f)]       // bottom-left pinned, pivot top-left
        [InlineData(0.5f, 0.5f, 0f, 1f, 1087f, 496f, 900f, 200f, 127f, 44f)]   // centre pinned
        [InlineData(0.5f, 1f, 0.5f, 1f, 910f, 0f, 100f, 40f, 0f, 0f)]           // top-centre, centred pivot
        [InlineData(1f, 0f, 1f, 0f, 1788f, 948f, 100f, 100f, -32f, 32f)]       // bottom-right corner box
        public void DesignToAnchored_MatchesTheDesignOnA1080pCanvas(
            float ax, float ay, float px, float py, float x, float y, float w, float h, float ex, float ey)
        {
            (float rx, float ry) = HudLayoutMath.DesignToAnchored(ax, ay, px, py, x, y, w, h);
            Assert.Equal(ex, rx, 2);
            Assert.Equal(ey, ry, 2);
        }

        [Theory]
        [InlineData(0f, 0f)]
        [InlineData(1f, 1f)]
        [InlineData(0.5f, 0.5f)]
        [InlineData(1f, 0f)]
        [InlineData(0.3f, 0.7f)]
        public void DesignToAnchored_RoundTripsToTheDesignedTopLeft(float ax, float ay)
        {
            // Rebuild the box's top-left corner on the 1920x1080 board from the anchored position, as Unity would.
            const float x = 700f, y = 300f, w = 240f, h = 90f, px = 0.25f, py = 0.75f;
            (float rx, float ry) = HudLayoutMath.DesignToAnchored(ax, ay, px, py, x, y, w, h);
            float pivotX = ax * HudLayoutMath.RefWidth + rx;                  // from the left
            float pivotYUp = ay * HudLayoutMath.RefHeight + ry;               // from the bottom
            float left = pivotX - px * w;
            float top = HudLayoutMath.RefHeight - (pivotYUp + (1f - py) * h);
            Assert.Equal(x, left, 2);
            Assert.Equal(y, top, 2);
        }
    
        [Theory]
        [InlineData(1080f, 73f)]   // HUD scale 1: radar (16..276 from top) sits well above the minimap
        [InlineData(720f, 73f)]    // HUD scale 1.5: still room for both and the gap
        [InlineData(540f, 348f)]   // HUD scale 2: too short, radar moves left of the minimap (32 + 300 + 16)
        public void TopRightInsetClearOf_MovesTheRadarBesideTheMinimapOnlyWhenTheyWouldOverlap(float canvasH, float expected)
        {
            float inset = HudLayoutMath.TopRightInsetClearOf(canvasH, 16f, 260f, 73f, 32f, 340f, 32f, 300f, 16f);
            Assert.Equal(expected, inset, 2);
        }

        [Fact]
        public void TopRightInsetClearOf_KeepsTheDesignedInsetWhenItIsAlreadyClear()
        {
            // A top panel already further left than the bottom panel never moves back toward the edge.
            Assert.Equal(500f, HudLayoutMath.TopRightInsetClearOf(300f, 16f, 260f, 500f, 32f, 340f, 32f, 300f, 16f), 2);
        }

        [Fact]
        public void FitCentered_ScalesASquarePanelToFillASquareSlot()
        {
            // KaceyTronic RWR's 260 scope panel (bottom-left pivot) into a 216 slot at (100, 200).
            var (s, x, y) = HudLayoutMath.FitCentered(100f, 200f, 216f, 216f, 260f, 260f, 0f, 0f);
            Assert.Equal(216f / 260f, s, 4);
            Assert.Equal(100f, x, 3);
            Assert.Equal(200f, y, 3);
        }

        [Fact]
        public void FitCentered_KeepsTheShapeAndCentresAWidePanelInATallSlot()
        {
            // A 260 x 110 billboard into a 100 x 100 slot: width limits, so it is centred vertically.
            var (s, x, y) = HudLayoutMath.FitCentered(0f, 0f, 100f, 100f, 260f, 110f, 0f, 0f);
            Assert.Equal(100f / 260f, s, 4);
            Assert.Equal(0f, x, 3);
            Assert.Equal((100f - 110f * s) / 2f, y, 3);
        }

        [Fact]
        public void FitCentered_PlacesTheGivenPivot()
        {
            // Centre pivot lands at the slot's centre whatever the scale; the canvas scale is folded into the sizes.
            var (_, x, y) = HudLayoutMath.FitCentered(10f, 20f, 300f, 200f, 90f * 1.5f, 136f * 1.5f, 0.5f, 0.5f);
            Assert.Equal(160f, x, 3);
            Assert.Equal(120f, y, 3);
        }

        [Theory]
        [InlineData(0f, 100f, 260f, 260f)]
        [InlineData(100f, 100f, 0f, 260f)]
        [InlineData(float.NaN, 100f, 260f, 260f)]
        public void FitCentered_GivesScaleZeroWhenThereIsNoArea(float slotW, float slotH, float panelW, float panelH)
        {
            var (s, x, y) = HudLayoutMath.FitCentered(5f, 6f, slotW, slotH, panelW, panelH, 0f, 0f);
            Assert.Equal(0f, s);
            Assert.Equal(5f, x);
            Assert.Equal(6f, y);
        }
}
}

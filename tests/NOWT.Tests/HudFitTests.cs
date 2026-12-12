using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class HudFitTests
    {
        [Fact]
        public void TextThatFitsKeepsItsSize() => Assert.Equal(30f, HudLayoutMath.FitFontSize(30f, 14f, 60f, 66f));

        [Fact]
        public void WideTextShrinksToTheWidth()
        {
            // "1000+3000" at 30px is ~132px wide; the big card leaves 66px.
            float size = HudLayoutMath.FitFontSize(30f, 10f, 132f, 66f);
            Assert.Equal(15f, size, 3);
            Assert.True(132f * size / 30f <= 66f + 0.01f);
        }

        [Fact]
        public void ShrinkingStopsAtTheMinimum() => Assert.Equal(14f, HudLayoutMath.FitFontSize(30f, 14f, 300f, 66f));

        [Fact]
        public void EmptyTextKeepsItsSize() => Assert.Equal(30f, HudLayoutMath.FitFontSize(30f, 14f, 0f, 66f));

        private static readonly float[][] Panel = { new float[] { 32, 600, 32, 220 } }; // weapons panel, bottom left

        [Fact]
        public void BoxClearOfBlocksStays() => Assert.Equal(400f, HudLayoutMath.ClearAbove(100, 300, 400, 500, Panel, 8));

        [Fact]
        public void BoxOverAPanelMovesAboveIt() => Assert.Equal(228f, HudLayoutMath.ClearAbove(0, 200, 100, 200, Panel, 8));

        [Fact]
        public void BoxBesideAPanelStays() => Assert.Equal(100f, HudLayoutMath.ClearAbove(700, 900, 100, 200, Panel, 8));

        [Fact]
        public void BoxMovesPastStackedBlocks()
        {
            float[][] blocks = { new float[] { 0, 400, 0, 100 }, new float[] { 0, 400, 140, 200 } };
            // Above the first block (108) it would overlap the second, so it ends above that one.
            Assert.Equal(208f, HudLayoutMath.ClearAbove(50, 150, 20, 80, blocks, 8));
        }

        [Fact]
        public void NoBlocksMeansNoMove() => Assert.Equal(5f, HudLayoutMath.ClearAbove(0, 1, 5, 6, null, 8));
    }
}

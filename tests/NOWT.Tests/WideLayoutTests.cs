using Xunit;

namespace NOWT.Tests
{
    public class WideLayoutTests
    {
        [Theory]
        [InlineData(1920, 1080, 1920f)]
        [InlineData(2560, 1440, 1920f)]
        [InlineData(1920, 1200, 1728f)] // 16:10
        [InlineData(1024, 768, 1440f)]  // 4:3
        [InlineData(1280, 1024, 1440f)] // 5:4 shows the 4:3 layout
        [InlineData(1366, 768, 1920f)]  // a rounded 16:9
        [InlineData(3440, 1440, 2580f)]
        [InlineData(2560, 1080, 2560f)]
        [InlineData(5120, 1440, 3840f)]
        [InlineData(0, 0, 1920f)]
        public void WidthFollowsTheScreen(int w, int h, float expected) => Assert.Equal(expected, WideLayout.Width(w, h));

        [Theory]
        [InlineData(3440, 1440)]
        [InlineData(1920, 1080)]
        [InlineData(1280, 800)]
        [InlineData(1024, 768)]
        [InlineData(1280, 1024)]
        [InlineData(1080, 1920)]
        [InlineData(1366, 768)]
        [InlineData(5120, 1440)]
        public void TheLayoutFitsTheScreenItWasMadeFor(int w, int h) => AssertWhole(w, h, WideLayout.Width(w, h));

        [Theory]
        [InlineData(1920, 1080, 2580f)] // ultrawide layout, then a 16:9 resolution
        [InlineData(3440, 1440, 1920f)] // the other way round
        public void TheLayoutStaysWholeAfterAResolutionChange(int w, int h, float refW) => AssertWhole(w, h, refW);

        private static void AssertWhole(int w, int h, float refW)
        {
            float scale = WideLayout.MatchHeight(w, h, refW, WideLayout.BaseHeight) ? h / WideLayout.BaseHeight : w / refW;
            Assert.True(refW * scale <= w + 2f, $"{refW * scale} wide on {w}");
            Assert.True(WideLayout.BaseHeight * scale <= h + 2f, $"{WideLayout.BaseHeight * scale} high on {h}");
        }

        [Theory]
        [InlineData(1920f, 6)] // the hangar roster on 16:9, as designed
        [InlineData(2580f, 8)] // 3440x1440
        public void HangarRosterColumns(float wide, int expected) =>
            Assert.Equal(expected, WideLayout.Columns(wide / 0.595f * 0.355f, 177f, 10f, 6));

        [Fact]
        public void ColumnsCountTheGapsAndKeepTheMinimum()
        {
            Assert.Equal(3, WideLayout.Columns(320f, 100f, 10f, 1));
            Assert.Equal(2, WideLayout.Columns(319f, 100f, 10f, 1));
            Assert.Equal(4, WideLayout.Columns(100f, 100f, 10f, 4));
        }

        [Fact]
        public void SidePanelFillsAt16By9AndNarrowsBeyond()
        {
            Assert.Equal(2000f, WideLayout.SidePanel(2000f, 0f, 1280f));
            Assert.Equal(1800f, WideLayout.SidePanel(2000f, 100f, 1280f));
            Assert.Equal(1280f, WideLayout.SidePanel(2700f, 1100f, 1280f));
            Assert.Equal(1000f, WideLayout.SidePanel(1000f, 100f, 1280f)); // never wider than the room there is
        }
    }
}

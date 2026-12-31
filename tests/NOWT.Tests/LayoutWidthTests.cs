using Xunit;

namespace NOWT.Tests
{
    public class LayoutWidthTests
    {
        [Fact]
        public void TheFirstSizeCountsAtOnce()
        {
            var width = new LayoutWidth();
            Assert.Equal(0f, width.Current);
            Assert.True(width.Follow(1920, 1080, 0f));
            Assert.Equal(1920f, width.Current);
            Assert.False(width.Follow(1920, 1080, 1f));
        }

        [Fact]
        public void ANewResolutionIsTakenOnceItLasts()
        {
            var width = new LayoutWidth();
            width.Follow(1920, 1080, 0f);
            Assert.False(width.Follow(3440, 1440, 10f));
            Assert.Equal(1920f, width.Current);
            Assert.True(width.Follow(3440, 1440, 10f + LayoutWidth.Settle + 0.01f));
            Assert.Equal(2580f, width.Current);
        }

        [Fact]
        public void AWindowBeingDraggedChangesNothingUntilItStops()
        {
            var width = new LayoutWidth();
            width.Follow(1920, 1080, 0f);
            for (int i = 1; i <= 20; i++) Assert.False(width.Follow(1920 + 20 * i, 1080, i * 0.1f));
            Assert.True(width.Follow(2320, 1080, 2f + LayoutWidth.Settle + 0.01f));
            Assert.Equal(2320f, width.Current);
        }

        [Fact]
        public void ASizeThatComesBackChangesNothing()
        {
            var width = new LayoutWidth();
            width.Follow(1920, 1080, 0f);
            width.Follow(1024, 768, 1f);
            Assert.False(width.Follow(1920, 1080, 1.1f));
            Assert.False(width.Follow(1920, 1080, 5f));
            // and the short visit doesn't count towards a later one
            Assert.False(width.Follow(1024, 768, 6f));
            Assert.Equal(1920f, width.Current);
        }

        [Fact]
        public void AnotherSizeOfTheSameShapeIsTheSameWidth()
        {
            var width = new LayoutWidth();
            width.Follow(1920, 1080, 0f);
            Assert.False(width.Follow(2560, 1440, 1f));
            Assert.False(width.Follow(2560, 1440, 9f));
        }

        [Fact]
        public void AMinimizedWindowKeepsTheWidth()
        {
            var width = new LayoutWidth();
            width.Follow(3440, 1440, 0f);
            Assert.False(width.Follow(0, 0, 1f));
            Assert.False(width.Follow(0, 0, 9f));
            Assert.Equal(2580f, width.Current);
        }
    }
}

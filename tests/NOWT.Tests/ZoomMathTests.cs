using Xunit;

namespace NOWT.Tests
{
    public class ZoomMathTests
    {
        [Fact]
        public void TheWheelGoesInAndOutAndStopsAtBothEnds()
        {
            Assert.Equal(0.9f, ZoomMath.Step(1f, 1f), 4);
            Assert.Equal(1f, ZoomMath.Step(0.9f, 1f - 2f), 4);
            Assert.Equal(1f, ZoomMath.Step(1f, -3f), 4);
            Assert.Equal(0f, ZoomMath.Step(0.05f, 5f), 4);
        }

        [Theory]
        [InlineData(3f, 0.3f, 0.3f)]    // a missile
        [InlineData(20f, 5f, 14f)]      // an aircraft
        [InlineData(330f, 60f, 75f)]    // a carrier
        public void TheCameraStaysOutsideTheModelFromEverySide(float length, float height, float width)
        {
            float game = length * 1.3f; // maxRadius * 2.6
            float small = height < width ? height : width;
            foreach ((float x, float y, float z) in new[] { (1f, 0f, 0f), (0f, 1f, 0f), (0f, 0f, 1f), (1f, 0.3f, 1f), (0.2f, 0.5f, -1f) })
            {
                float surface = ZoomMath.Surface(x, y, z, width / 2, height / 2, length / 2);
                float closest = ZoomMath.Closest(surface, small, game);
                Assert.True(closest > surface);
                for (float zoom = 0f; zoom <= 1f; zoom += 0.1f)
                {
                    float d = ZoomMath.Distance(zoom, closest, game);
                    Assert.InRange(d, closest * 0.999f, game * 1.001f);
                    Assert.True(ZoomMath.Near(d - surface) < d - surface);
                }
            }
        }

        [Fact]
        public void TheSurfaceIsAtTheSizesAlongTheAxesAndInsideTheCorners()
        {
            Assert.Equal(7f, ZoomMath.Surface(1f, 0f, 0f, 7f, 2f, 10f), 3);
            Assert.Equal(10f, ZoomMath.Surface(0f, 0f, -5f, 7f, 2f, 10f), 3);
            Assert.InRange(ZoomMath.Surface(1f, 1f, 1f, 1f, 1f, 1f), 1.2f, 1.7320508f);
        }

        [Fact]
        public void FullZoomIsTheGamesDistance_EveryNotchTakesTheSameShare()
        {
            Assert.Equal(26f, ZoomMath.Distance(1f, 3f, 26f), 3);
            Assert.Equal(3f, ZoomMath.Distance(0f, 3f, 26f), 3);
            float first = ZoomMath.Distance(0.9f, 3f, 26f) / ZoomMath.Distance(1f, 3f, 26f);
            float later = ZoomMath.Distance(0.2f, 3f, 26f) / ZoomMath.Distance(0.3f, 3f, 26f);
            Assert.Equal(first, later, 3);
        }

        [Fact]
        public void TheNearPlaneIsTheGamesUntilTheModelIsClose()
        {
            Assert.Equal(1f, ZoomMath.Near(20f), 3);
            Assert.InRange(ZoomMath.Near(0.15f), 0.03f, 0.1f);
        }
    }
}

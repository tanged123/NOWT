using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class MissileArcMathTests
    {
        [Theory]
        [InlineData(20000f, 0f)]
        [InlineData(8000f, 0f)]
        [InlineData(4500f, 0.5f)]
        [InlineData(1000f, 1f)]
        [InlineData(0f, 1f)]
        public void ClosenessGrowsAsTheMissileComes(float distance, float closeness) =>
            Assert.Equal(closeness, MissileArcMath.Closeness(distance), 3);

        [Fact]
        public void ACloserMissileHasALongerThickerBrighterArc()
        {
            Assert.True(MissileArcMath.Span(1f) > MissileArcMath.Span(0.5f) && MissileArcMath.Span(0.5f) > MissileArcMath.Span(0f));
            Assert.True(MissileArcMath.Width(1f) > MissileArcMath.Width(0f));
            Assert.True(MissileArcMath.Alpha(1f) > MissileArcMath.Alpha(0f));
        }

        [Theory]
        [InlineData(0f, 1000f, 0f, 0f)]      // north, looking north: ahead
        [InlineData(1000f, 0f, 0f, 90f)]     // east: right
        [InlineData(0f, -1000f, 0f, 180f)]   // south: behind
        [InlineData(-1000f, 0f, 0f, 270f)]   // west: left
        [InlineData(1000f, 0f, 90f, 0f)]     // east, looking east: ahead
        [InlineData(0f, 1000f, 350f, 10f)]
        public void BearingIsFromTheView(float east, float north, float yaw, float expected) =>
            Assert.Equal(expected, MissileArcMath.Bearing(east, north, yaw), 2);

        [Theory]
        [InlineData(0f, 0f, 0f)]
        [InlineData(MissileArcMath.WarningAt, 1f, 0f)]
        [InlineData(1f, 1f, 1f)]
        public void DangerGoesThroughWarningToAlert(float closeness, float warning, float alert)
        {
            MissileArcMath.Danger(closeness, out float w, out float a);
            Assert.Equal(warning, w, 3);
            Assert.Equal(alert, a, 3);
        }

        [Fact]
        public void TheEndsFadeOut()
        {
            Assert.Equal(1f, MissileArcMath.Fade(0f));
            Assert.Equal(0f, MissileArcMath.Fade(1f));
            Assert.Equal(MissileArcMath.Fade(0.8f), MissileArcMath.Fade(-0.8f));
        }
    }
}

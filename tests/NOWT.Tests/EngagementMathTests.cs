using NOWT;
using Xunit;
using static NOWT.EngagementMath;

namespace NOWT.Tests
{
    public class EngagementMathTests
    {
        [Fact]
        public void LaserArcIsMinAlignmentAtLongRange() => Assert.Equal(30f, LaserArc(30f, 20000f, 500f), 3);

        [Fact]
        public void LaserArcNarrowsAtShortRange() => Assert.Equal(6f, LaserArc(30f, 3000f, 500f), 3);

        [Fact]
        public void LaserArcNeverNarrowerThanAtMinRange() => Assert.Equal(1f, LaserArc(30f, 100f, 500f), 3);

        [Theory]
        [InlineData(false, false, false, "OUT OF ARC")]
        [InlineData(true, false, false, "TOO SLOW")]
        [InlineData(true, true, false, "NOT LASED")]
        [InlineData(true, true, true, null)]
        public void BlockerFollowsTheGamesOrder(bool arc, bool speed, bool lased, string expected)
            => Assert.Equal(expected, Blocker(arc, speed, lased));
    }
}

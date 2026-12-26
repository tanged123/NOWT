using Xunit;

namespace NOWT.Tests
{
    public class MissionOptionMathTests
    {
        [Theory]
        [InlineData(12, 1f, 1f, 0, 1, 11)] // the player's own side, alone
        [InlineData(12, 1f, 1f, 1, 0, 13)] // the side against them
        [InlineData(0, 1f, 1f, 0, 1, 0)]   // never below none
        [InlineData(4, 0.5f, 0f, 1, 0, 5)] // the game launches while it has fewer than 4.5
        [InlineData(4, 1f, -2f, 0, 1, 6)]
        public void AircraftInTheAirFollowTheGamesCount(int limit, float add, float reduce, int enemies, int friends, int expected) =>
            Assert.Equal(expected, MissionOptionMath.InTheAir(limit, add, reduce, enemies, friends));

        [Theory]
        [InlineData(1034f, 1000f)]
        [InlineData(2.06f, 2.1f)]
        [InlineData(45.2f, 45f)]
        [InlineData(0f, 0f)]
        public void SumsAreRoundedToTwoDigits(float value, float expected) => Assert.Equal(expected, MissionOptionMath.Nice(value), 3);

        [Theory]
        [InlineData(0.5f, 0f, 64f, 1f, false, 32f)]
        [InlineData(0.503f, 0f, 6000f, 25f, false, 3025f)]
        [InlineData(1f, 0f, 10000f, 0f, true, 10000f)]
        [InlineData(0.5f, 0f, 10000f, 0f, true, 2500f)]
        [InlineData(-3f, -2f, 3f, 1f, false, -2f)]
        public void SliderPlacesGiveRoundValues(float at, float min, float max, float step, bool square, float expected) =>
            Assert.Equal(expected, MissionOptionMath.ValueAt(at, min, max, step, square), 3);

        [Theory]
        [InlineData(0f, 0f, 10000f, 0f, true)]
        [InlineData(1000f, 0f, 10000f, 0f, true)]
        [InlineData(0.2f, 0f, 2f, 0.05f, false)]
        [InlineData(657f, 0f, 6000f, 25f, false)] // a mission's own value between two steps
        public void ArrowKeysAlwaysMoveTheValue(float value, float min, float max, float step, bool square)
        {
            Assert.True(MissionOptionMath.Nudge(value, 1, min, max, step, square) > value);
            if (value > min) Assert.True(MissionOptionMath.Nudge(value, -1, min, max, step, square) < value);
        }

        [Theory]
        [InlineData(0f, 64f, 1f, false)]
        [InlineData(0f, 10000f, 0f, true)]
        public void ArrowKeysStopAtTheEnds(float min, float max, float step, bool square)
        {
            Assert.Equal(max, MissionOptionMath.Nudge(max, 1, min, max, step, square));
            Assert.Equal(min, MissionOptionMath.Nudge(min, -1, min, max, step, square));
        }

        [Theory]
        [InlineData(1000f, 0f, 10000f, true, 0.3162f)]
        [InlineData(20f, 0f, 16f, false, 1f)]
        public void PositionStaysOnTheSlider(float value, float min, float max, bool square, float expected) =>
            Assert.Equal(expected, MissionOptionMath.Position(value, min, max, square), 3);

        [Theory]
        [InlineData(91f, "91° E")]
        [InlineData(359.6f, "0° N")]
        [InlineData(340f, "340° N")]
        [InlineData(225f, "225° SW")]
        public void HeadingsNameTheirCompassPoint(float degrees, string expected) => Assert.Equal(expected, MissionOptionMath.Heading(degrees));

        [Theory]
        [InlineData(-1f, "No moon")]
        [InlineData(0f, "New moon")]
        [InlineData(14f, "Full moon")]
        [InlineData(28f, "New moon")]
        public void MoonNamesAreTheGames(float phase, string expected) => Assert.Equal(expected, MissionOptionMath.MoonName(phase));

        [Fact]
        public void DifferentSidesShowBothValues()
        {
            Assert.Equal("4", MissionOptionMath.Sides("4", "4"));
            Assert.Equal("4 / 6", MissionOptionMath.Sides("4", "6"));
        }
    }
}

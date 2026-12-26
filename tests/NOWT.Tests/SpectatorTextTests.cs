using Xunit;

namespace NOWT.Tests
{
    public class SpectatorTextTests
    {
        [Theory]
        [InlineData("Using Guns", "Using guns")]
        [InlineData("taxiing to runway", "Taxiing to runway")]
        [InlineData("No Target", "Looking for a target")]
        [InlineData("player controlled", "Flown by a player")]
        [InlineData("dead", "Pilot dead")]
        [InlineData("navigating", "Under way")]
        [InlineData("docked", "Docked")]
        [InlineData("null", "")]
        [InlineData("none", "")]
        [InlineData(" ", "")]
        [InlineData(null, "")]
        public void States_read_as_plain_phrases(string state, string expected) => Assert.Equal(expected, SpectatorText.Doing(state));

        [Theory]
        [InlineData(1f, false, "100%")]
        [InlineData(0.996f, false, "99%")]
        [InlineData(0f, false, "0%")]
        [InlineData(-0.2f, false, "0%")]
        [InlineData(0.4f, true, "Destroyed")]
        public void Condition_in_percent(float left, bool gone, string expected) => Assert.Equal(expected, SpectatorText.Condition(left, gone));

        [Theory]
        [InlineData(0, "1.0km", "")]
        [InlineData(1, "3.2km", "1 MISSILE INCOMING, 3.2km")]
        [InlineData(1, null, "1 MISSILE INCOMING")]
        [InlineData(3, "800m", "3 MISSILES INCOMING, NEAREST 800m")]
        public void Missile_warning(int missiles, string distance, string expected) => Assert.Equal(expected, SpectatorText.Incoming(missiles, distance));

        [Theory]
        [InlineData(0, -1, 1, -1)]
        [InlineData(3, 0, 1, 1)]
        [InlineData(3, 2, 1, 0)]
        [InlineData(3, 0, -1, 2)]
        [InlineData(3, -1, 1, 0)]
        [InlineData(3, -1, -1, 2)]
        [InlineData(1, 0, 1, 0)]
        public void Stepping_goes_round(int count, int current, int dir, int expected) => Assert.Equal(expected, SpectatorText.Step(count, current, dir));

        [Fact]
        public void Columns_share_the_width_among_the_cells_that_show()
        {
            float[] x = SpectatorText.Columns(100f, 1f, 0f, 3f, 1f);
            Assert.Equal(0f, x[0]);
            Assert.True(float.IsNaN(x[1]));
            Assert.Equal(20f, x[2], 3);
            Assert.Equal(80f, x[3], 3);
        }
    }
}

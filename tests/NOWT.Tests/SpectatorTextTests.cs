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
        public void Missile_warning_names_the_side_last() =>
            Assert.Equal("2 MISSILES INCOMING, NEAREST 800m, FROM BEHIND", SpectatorText.Incoming(2, "800m", "FROM BEHIND"));

        [Theory]
        [InlineData(0f, "FROM AHEAD")]
        [InlineData(22f, "FROM AHEAD")]
        [InlineData(-22f, "FROM AHEAD")]
        [InlineData(45f, "FROM AHEAD RIGHT")]
        [InlineData(90f, "FROM THE RIGHT")]
        [InlineData(-90f, "FROM THE LEFT")]
        [InlineData(-45f, "FROM AHEAD LEFT")]
        [InlineData(180f, "FROM BEHIND")]
        [InlineData(-180f, "FROM BEHIND")]
        [InlineData(-135f, "FROM BEHIND LEFT")]
        [InlineData(359f, "FROM AHEAD")]
        public void Bearings_read_as_sides(float bearing, string expected) => Assert.Equal(expected, SpectatorText.From(bearing));

        [Theory]
        [InlineData(1000f, 200f, "5.0 s")]
        [InlineData(6000f, 300f, "20 s")]
        [InlineData(1000f, 0f, "")]      // not closing in
        [InlineData(1000f, -50f, "")]    // falling behind
        [InlineData(100000f, 10f, "")]   // hours away: no figure
        [InlineData(1000f, float.NaN, "")]
        public void Time_to_impact(float distance, float closing, string expected) => Assert.Equal(expected, SpectatorText.Impact(distance, closing));

        [Theory]
        [InlineData("Vermilion Team", 3, 2, 4, "ACE, VERMILION TEAM, TIER 3, 2 OF 4 LEFT")]
        [InlineData("Lone Wolf", 5, 1, 1, "ACE, LONE WOLF, TIER 5")]
        [InlineData(null, 0, 0, 0, "ACE")]
        public void An_aces_line_leaves_out_what_is_not_known(string squadron, int tier, int left, int total, string expected) =>
            Assert.Equal(expected, SpectatorText.Ace(squadron, tier, left, total));

        [Theory]
        [InlineData("Patrol", true, false, 52f, "Patrolling")]
        [InlineData("Patrol", true, true, 52f, "Patrolling")]           // a leak never closes, but the pumps keep up
        [InlineData("Patrol", false, true, 30f, "Surfacing to pump")]
        [InlineData("Loiter", false, true, 0f, "Pumping out water")]
        [InlineData("SurfaceStrike", false, true, 30f, "Surfacing to attack")]
        [InlineData("SurfaceStrike", false, false, 0f, "Firing missiles")]
        [InlineData("Evade", true, true, 70f, "Evading")]
        [InlineData("HuntSearch", true, false, 80f, "Searching")]       // Undertow's
        [InlineData("SomethingNew", true, false, 80f, "")]
        public void What_a_submarine_is_doing(string state, bool submerge, bool holed, float depth, string expected)
        {
            Assert.Equal(expected, SpectatorText.Boat(state, submerge, holed, depth, sinking: false));
            Assert.Equal("Sinking", SpectatorText.Boat(state, submerge, holed, depth, sinking: true));
        }

        [Theory]
        [InlineData(0f, "Dry")]
        [InlineData(0.352f, "35%")]
        [InlineData(1.2f, "100%")]
        public void Water_in_a_submarine(float share, string expected) => Assert.Equal(expected, SpectatorText.Flooding(share));

        [Theory]
        [InlineData("Fuel Exchange 60%", "Fuel Exchange", 0.6f)]
        [InlineData("Radar: 100%", "Radar", 1f)]
        [InlineData("Waiting for funds", "Waiting for funds", -1f)]
        [InlineData("60%", "60%", -1f)]
        [InlineData("", "", -1f)]
        [InlineData(null, "", -1f)]
        public void Work_splits_off_its_percentage(string text, string expected, float expectedDone)
        {
            Assert.Equal(expected, SpectatorText.Work(text, out float done));
            Assert.Equal(expectedDone, done, 3);
        }
    }
}

using System.Linq;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class AceRosterTests
    {
        private static string[] Called(int size, int leader, params string[] own) =>
            AceRoster.Of(own, leader, size).Select(p => p.callsign).ToArray();

        [Fact]
        public void Smaller_KeepsTheLeaderAndTheFirstWingmen() =>
            Assert.Equal(new[] { "Lead", "A" }, Called(2, 1, "A", "Lead", "B"));

        [Fact]
        public void ItsOwnSize_IsItself() => Assert.Equal(new[] { "Heads", "Tails" }, Called(2, 0, "Heads", "Tails"));

        [Theory]
        [InlineData("Harbour 1", "Harbour 2", "Harbour 3")]
        [InlineData("Vermilion I", "Vermilion IV", "Vermilion V")]
        [InlineData("Cathedral One", "Cathedral Six", "Cathedral Seven")]
        [InlineData("Heads", "Tails", "Tails 2")]
        [InlineData("Old Man", "Red Fox", "Red Fox 2")]
        public void Larger_CountsOnInTheSameWay(string leader, string wingman, string next) =>
            Assert.Equal(new[] { leader, wingman, next }, Called(3, 0, leader, wingman));

        [Fact]
        public void Larger_RepeatsTheWingmenInTurnNeverTheLeader()
        {
            var roster = AceRoster.Of(new[] { "Lead 1", "Lead 2", "Lead 3" }, 0, 7);
            Assert.Equal(new[] { 0, 1, 2, 1, 2, 1, 2 }, roster.Select(p => p.pilot));
            Assert.Equal(new[] { false, false, false, true, true, true, true }, roster.Select(p => p.copy));
        }

        [Theory]
        [InlineData("MISTER X", "MISTER X 2", "MISTER X 3")]
        [InlineData("Sol 1", "Sol 2", "Sol 3")]
        public void Alone_TheLeaderIsRepeated(params string[] called) => Assert.Equal(called, Called(3, 0, called[0]));

        [Theory]
        [InlineData("Leviathan One", "Remora Two", "Siren Twenty")]
        [InlineData("Wolf 1", "Wolf 2", "Wolf 9")]
        [InlineData("Vic I", "Vic XIX", "Vic XX")]
        public void Largest_HasSixteenDifferentCallsigns(params string[] own)
        {
            string[] called = Called(99, 0, own);
            Assert.Equal(AceRoster.Most, called.Length);
            Assert.Equal(AceRoster.Most, called.Distinct().Count());
        }

        [Fact]
        public void WithoutCallsigns_TheyAreLeftToTheMod() => Assert.Equal(new string[] { null, null, null }, Called(3, 0, new string[] { null }));

        [Fact]
        public void WithoutPilots_ThereIsNoRoster() => Assert.Empty(AceRoster.Of(new string[0], 0, 4));
    }
}

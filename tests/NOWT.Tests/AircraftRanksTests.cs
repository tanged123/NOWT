using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class AircraftRanksTests
    {
        [Theory]
        [InlineData(-1, 0)]
        [InlineData(0, 0)]
        [InlineData(7, 7)]
        [InlineData(12, 9)]
        public void Group_KeepsToTheList(int rank, int group) => Assert.Equal(group, AircraftRanks.Group(rank));

        [Fact]
        public void Lowest_IsTheFirstOfTheLowest()
        {
            Assert.Equal(0, AircraftRanks.Lowest(new[] { 3, 4, 3 })); // the original stays the family's face
            Assert.Equal(2, AircraftRanks.Lowest(new[] { 5, 4, 3, 3 }));
        }

        [Theory]
        [InlineData(true, false, 3, 3, 0f, 58f, true)]   // rank reached
        [InlineData(true, false, 0, 3, 45f, 58f, false)]
        [InlineData(true, false, 0, 3, 60f, 58f, true)]  // bought without the rank
        [InlineData(true, false, 0, 3, 58f, 58f, false)] // the game wants more than the price
        [InlineData(true, true, 0, 3, 0f, 58f, true)]    // already owned
        [InlineData(false, true, 7, 0, 999f, 1f, false)] // not at this base
        public void InReach_ByRankMoneyOrOwning(bool atBase, bool owned, int playerRank, int rank, float funds, float price, bool expected) =>
            Assert.Equal(expected, AircraftRanks.InReach(atBase, owned, playerRank, rank, funds, price));

        [Theory]
        [InlineData(7.4f, "7.4M")]
        [InlineData(9.96f, "10M")]
        [InlineData(58f, "58M")]
        [InlineData(425.4f, "425M")]
        public void Price_IsShort(float price, string text) => Assert.Equal(text, AircraftRanks.Price(price));
    }
}

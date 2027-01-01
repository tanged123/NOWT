using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class StarredNamesTests
    {
        private static readonly string[] Liveries = { "Grey", "Desert", "Winter Grey", "Navy" };

        [Fact]
        public void StarredOnesComeFirst_EachPartInTheListsOrder()
        {
            var stars = new StarredNames();
            stars.Toggle("F-4", "Navy");
            stars.Toggle("F-4", "Desert");
            Assert.Equal(new[] { 1, 3, 0, 2 }, stars.Order("F-4", Liveries, ""));
        }

        [Fact]
        public void TheSearchLeavesOutStarredOnesToo()
        {
            var stars = new StarredNames();
            stars.Toggle("F-4", "Winter Grey");
            stars.Toggle("F-4", "Navy");
            Assert.Equal(new[] { 2, 0 }, stars.Order("F-4", Liveries, "grey"));
            Assert.Empty(stars.Order("F-4", Liveries, "jungle"));
        }

        [Fact]
        public void AStarCountsForItsOwnAircraftOnly_AndASecondClickTakesItAway()
        {
            var stars = new StarredNames();
            stars.Toggle("F-4", "Navy");
            Assert.True(stars.Has("F-4", "Navy"));
            Assert.False(stars.Has("Su-25", "Navy"));
            stars.Toggle("F-4", "Navy");
            Assert.False(stars.Has("F-4", "Navy"));
        }

        [Fact]
        public void WrittenAndReadBack_TheyAreTheSame()
        {
            var stars = new StarredNames();
            stars.Toggle("F-4", "Odd\tname\nhere");
            stars.Toggle("Su-25", "Navy");
            StarredNames read = StarredNames.Parse(stars.Lines());
            Assert.True(read.Has("F-4", "Odd\tname\nhere"));
            Assert.True(read.Has("Su-25", "Navy"));
            Assert.Equal(stars.Lines(), read.Lines());
        }

        [Fact]
        public void LinesThatAreNoStar_AreLeftOut()
        {
            Assert.Empty(StarredNames.Parse(new[] { "", "no tab", "\tno owner", "no name\t" }).Lines());
        }
    }
}

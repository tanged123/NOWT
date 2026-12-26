using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class RosterLayoutTests
    {
        private const float Head = 40f, Row = 106f, Gap = 10f;
        private static readonly RosterSizes Normal = new RosterSizes(Head, Row - Gap, Gap), Tight = new RosterSizes(30f, 84f, 6f);

        private static float[] Place(int columns, out float height, params int[] tiles)
        {
            var tops = new float[tiles.Length];
            height = RosterLayout.Place(tiles, columns, Normal, tops);
            return tops;
        }

        [Fact]
        public void EveryGroup_StartsALineOfItsOwn()
        {
            // two and three would fit on one line of eight
            Assert.Equal(new[] { 0f, Head + Row, 2 * (Head + Row), 3 * Head + 4 * Row }, Place(8, out float h, 2, 3, 9, 8));
            Assert.Equal(4 * Head + 5 * Row - Gap, h);
        }

        [Fact]
        public void EmptyGroups_TakeNoRoom()
        {
            Assert.Equal(new[] { 0f, 0f, Head + Row }, Place(8, out float h, 2, 0, 5));
            Assert.Equal(2 * (Head + Row) - Gap, h);
        }

        [Fact]
        public void NothingToShow_TakesNoHeight()
        {
            Place(6, out float h, 0, 0);
            Assert.Equal(0f, h);
        }

        // the hangar's list by rank, on Dec 26 and with ten more aircraft; 8 columns at 3440x1440, 6 at 16:9
        [Theory]
        [InlineData(8, 4, 9, 6, 10, 12, 9, 6, 8)]
        [InlineData(6, 4, 9, 6, 10, 12, 9, 6, 8)]
        [InlineData(8, 5, 10, 7, 12, 14, 10, 8, 8)]
        [InlineData(8, 4, 9, 6, 10, 12, 9, 11, 10)]
        [InlineData(8, 4, 9, 6, 10, 12, 9, 6, 9)]  // without the submarines, with the Courier family
        [InlineData(6, 4, 9, 6, 10, 12, 9, 6, 9)]
        [InlineData(8, 5, 10, 9, 10, 12, 9, 6, 9)] // and two helicopters, with rank 2 on a second line
        public void Fit_ShowsEveryRank(int columns, params int[] tiles)
        {
            RosterSizes normal = new RosterSizes(8f, 96f, 10f), tight = new RosterSizes(3f, 84f, 6f);
            RosterSizes s = RosterLayout.Fit(tiles, columns, normal, tight, 1203f, 1299f);
            var tops = new float[tiles.Length];
            Assert.InRange(RosterLayout.Place(tiles, columns, s, tops), 0f, 1299.01f);
        }

        [Fact]
        public void Fit_TightensOnlyAsFarAsNeeded_AndNotForAListThatScrollsAnyway()
        {
            int[] tiles = { 20, 10 }; // 3 + 2 rows
            Assert.Equal(Normal, RosterLayout.Fit(tiles, 8, Normal, Tight, 600f));
            RosterSizes s = RosterLayout.Fit(tiles, 8, Normal, Tight, 560f);
            Assert.Equal(560f, RosterLayout.Place(tiles, 8, s, new float[2]), 2);
            Assert.Equal(560f, RosterLayout.Place(tiles, 8, RosterLayout.Fit(tiles, 8, Normal, Tight, 400f, 560f), new float[2]), 2);
            Assert.Equal(Normal, RosterLayout.Fit(tiles, 8, Normal, Tight, 400f));
        }

        [Fact]
        public void Whole_IsFalseForARowTheEdgeCuts()
        {
            Assert.True(RosterLayout.Whole(100f, 196f, 100f, 96f));
            Assert.False(RosterLayout.Whole(90f, 186f, 100f, 300f));
            Assert.False(RosterLayout.Whole(350f, 446f, 100f, 300f));
        }
    }
}

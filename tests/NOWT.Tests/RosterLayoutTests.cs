using System.Collections.Generic;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class RosterLayoutTests
    {
        private const float Head = 40f, Row = 106f, Gap = 10f;
        private static readonly RosterSizes Normal = new RosterSizes(Head, Row - Gap, Gap), Tight = new RosterSizes(30f, 84f, 6f);

        private static GroupPlace[] Place(int columns, out float height, params int[] tiles)
        {
            var places = new GroupPlace[tiles.Length];
            height = RosterLayout.Place(tiles, columns, Normal, places);
            return places;
        }

        [Fact]
        public void LargeGroups_StackWithFullLines()
        {
            GroupPlace[] p = Place(8, out float h, 21, 10);
            Assert.Equal(0f, p[0].y);
            Assert.Equal(8, p[0].columns);
            Assert.Equal(Head + 3 * Row, p[1].y);
            Assert.Equal(2 * Head + 5 * Row - Gap, h);
        }

        [Fact]
        public void OneRowGroups_ShareALine_WhileTheyFit()
        {
            GroupPlace[] p = Place(8, out float h, 4, 3, 2);
            Assert.Equal((0, 0f), (p[0].column, p[0].y));
            Assert.Equal((4, 0f), (p[1].column, p[1].y));
            Assert.Equal((0, Head + Row), (p[2].column, p[2].y)); // 7 + 2 is too many
            Assert.Equal(2 * (Head + Row) - Gap, h);
        }

        [Fact]
        public void ASingleTile_GetsRoomForItsHeading()
        {
            GroupPlace[] p = Place(6, out _, 1, 1, 1, 1);
            Assert.Equal(new[] { 0, 2, 4, 0 }, System.Array.ConvertAll(p, x => x.column));
            Assert.Equal(Head + Row, p[3].y);
        }

        [Fact]
        public void ALargeGroup_StartsALineOfItsOwn_AndEmptyOnesTakeNone()
        {
            GroupPlace[] p = Place(8, out float h, 2, 0, 9, 7);
            Assert.Equal(0, p[1].columns);
            Assert.Equal((0, 8, Head + Row), (p[2].column, p[2].columns, p[2].y));
            Assert.Equal(2 * Head + 3 * Row, p[3].y);
            Assert.Equal(3 * Head + 4 * Row - Gap, h);
        }

        [Fact]
        public void AOneRowGroup_FillsAnEarlierLineWithRoom()
        {
            GroupPlace[] p = Place(8, out float h, 4, 8, 7, 4);
            Assert.Equal((4, 0f), (p[3].column, p[3].y));
            Assert.Equal(3 * (Head + Row) - Gap, h);
        }

        [Fact]
        public void NothingToShow_TakesNoHeight()
        {
            Place(6, out float h, 0, 0);
            Assert.Equal(0f, h);
        }

        [Theory]
        [InlineData(6)]
        [InlineData(8)]
        [InlineData(11)]
        public void Tiles_NeverOverlap(int columns)
        {
            int[] tiles = { 20, 10, 8, 4, 4, 5, 7, 7, 5 };
            GroupPlace[] p = Place(columns, out float h, tiles);
            var taken = new HashSet<(int, int)>();
            for (int g = 0; g < tiles.Length; g++)
                for (int i = 0; i < tiles[g]; i++)
                {
                    float y = p[g].y + Head + i / p[g].columns * Row;
                    int column = p[g].column + i % p[g].columns;
                    Assert.True(column < columns);
                    Assert.True(y + Row - Gap <= h);
                    Assert.True(taken.Add((column, (int)y)));
                }
        }

        // Eddie's list on Dec 26 (8 columns; 1299 high, 1203 over one saved loadout), and with the aircraft to come
        [Theory]
        [InlineData(20, 10, 8, 4, 4, 3, 8, 7, 0)]
        [InlineData(21, 10, 8, 4, 5, 5, 8, 7, 4)]
        [InlineData(24, 12, 8, 4, 5, 5, 8, 8, 4)]
        public void Fit_ShowsTheWholeList(params int[] tiles)
        {
            RosterSizes s = RosterLayout.Fit(tiles, 8, Normal, Tight, true, 1203f, 1299f);
            float h = RosterLayout.Place(tiles, 8, s, new GroupPlace[tiles.Length]);
            Assert.InRange(h, 0f, 1299.01f);
            Assert.InRange(s.tile, Tight.tile, Normal.tile);
        }

        // the hangar's list by rank, on Dec 26 and with ten more aircraft; 8 columns at 3440x1440, 6 at 16:9
        [Theory]
        [InlineData(8, 4, 9, 6, 10, 12, 9, 6, 8)]
        [InlineData(6, 4, 9, 6, 10, 12, 9, 6, 8)]
        [InlineData(8, 5, 10, 7, 12, 14, 10, 8, 8)]
        [InlineData(8, 4, 9, 6, 10, 12, 9, 11, 10)]
        public void Fit_ShowsEveryRank_InOrder(int columns, params int[] tiles)
        {
            RosterSizes normal = new RosterSizes(8f, 96f, 10f), tight = new RosterSizes(3f, 84f, 6f);
            RosterSizes s = RosterLayout.Fit(tiles, columns, normal, tight, false, 1203f, 1299f);
            var places = new GroupPlace[tiles.Length];
            Assert.InRange(RosterLayout.Place(tiles, columns, s, places, false), 0f, 1299.01f);
            for (int g = 1; g < places.Length; g++)
            {
                Assert.Equal((0, columns), (places[g].column, places[g].columns));
                Assert.True(places[g].y > places[g - 1].y);
            }
        }

        [Fact]
        public void Fit_TightensOnlyAsFarAsNeeded_AndNotForAListThatScrollsAnyway()
        {
            int[] tiles = { 20, 10 }; // 3 + 2 rows
            Assert.Equal(Normal, RosterLayout.Fit(tiles, 8, Normal, Tight, true, 600f));
            RosterSizes s = RosterLayout.Fit(tiles, 8, Normal, Tight, true, 560f);
            Assert.Equal(560f, RosterLayout.Place(tiles, 8, s, new GroupPlace[2]), 2);
            Assert.Equal(560f, RosterLayout.Place(tiles, 8, RosterLayout.Fit(tiles, 8, Normal, Tight, true, 400f, 560f), new GroupPlace[2]), 2);
            Assert.Equal(Normal, RosterLayout.Fit(tiles, 8, Normal, Tight, true, 400f));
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

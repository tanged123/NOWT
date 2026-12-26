using System.Collections.Generic;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class RosterLayoutTests
    {
        private const float Head = 40f, Row = 106f, Gap = 10f;

        private static GroupPlace[] Place(int columns, out float height, params int[] tiles)
        {
            var places = new GroupPlace[tiles.Length];
            height = RosterLayout.Place(tiles, columns, Head, Row, Gap, places);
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
        public void SmallGroups_ShareALine_WhileTheyFit()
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
            GroupPlace[] p = Place(8, out float h, 2, 0, 5, 1);
            Assert.Equal(0, p[1].columns);
            Assert.Equal((0, 8, Head + Row), (p[2].column, p[2].columns, p[2].y));
            Assert.Equal(2 * (Head + Row), p[3].y);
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
    }
}

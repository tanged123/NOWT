using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class MapSideTests
    {
        // The game's map on a 1080 high board: buttons end 505 from the centre, an open panel 955 from it.
        private const float Buttons = 505f, Panel = 955f;

        private static MapSide Place(float width, bool leftOpen, bool rightOpen) =>
            MapSide.Place(width, width / 2f - (leftOpen ? Panel : Buttons), width / 2f + (rightOpen ? Panel : Buttons));

        [Theory]
        [InlineData(1920f)] // 16:9
        [InlineData(2580f)] // 3440x1440
        [InlineData(3840f)] // 32:9
        public void MapAlone_TheColumnStaysInItsCorner(float width)
        {
            MapSide s = Place(width, false, false);
            Assert.True(s.Fits);
            Assert.Equal(0f, s.Shift);
            Assert.Equal(1f, s.Scale);
        }

        [Theory]
        [InlineData(1920f)]
        [InlineData(2580f)]
        public void PanelOpenOnTheLeft_TheColumnMovesRight(float width)
        {
            MapSide s = Place(width, true, false);
            Assert.Equal(1f, s.Scale);
            Assert.True(s.Shift > 0f);
        }

        [Fact]
        public void PanelsOpenOnBothSides_ItShrinksOnAWideScreen()
        {
            MapSide s = Place(2580f, true, true);
            Assert.True(s.Fits);
            Assert.Equal(0f, s.Shift);
            Assert.InRange(s.Scale, MapSide.MinScale, 0.99f);
        }

        [Fact]
        public void PanelsOpenOnBothSides_NoRoomOn16By9() => Assert.False(Place(1920f, true, true).Fits);

        [Fact]
        public void TheColumnNeverRunsIntoTheMapOrOffTheScreen()
        {
            for (float width = 1440f; width <= 3840f; width += 20f)
                for (int open = 0; open < 4; open++)
                {
                    bool l = (open & 1) != 0, r = (open & 2) != 0;
                    MapSide s = Place(width, l, r);
                    if (!s.Fits) continue;
                    float from = s.Shift + LeftColumn.X * s.Scale, to = from + System.Math.Max(s.Room, LeftColumn.W) * s.Scale;
                    float left = width / 2f - (l ? Panel : Buttons), right = width / 2f + (r ? Panel : Buttons);
                    Assert.True(from >= 0f && to <= width + 0.01f);
                    Assert.True(to <= left + 0.01f || from >= right - 0.01f, $"{width} wide, left {l}, right {r}: {from}..{to}");
                }
        }
    }
}

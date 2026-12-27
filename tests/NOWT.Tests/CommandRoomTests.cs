using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class CommandRoomTests
    {
        private const float Aces = 340f;

        [Theory]
        [InlineData(1920f, 1500f)]
        [InlineData(2580f, 2100f)]
        public void NoWindowOpen_CaptionsInTheCornerAndAcesInTheMiddle(float width, float map)
        {
            CommandRoom r = CommandRoom.Place(width, 12f, 52f, map, 1028f, Aces);
            Assert.True(r.Fits);
            Assert.True(r.FitsAces);
            Assert.Equal(12f, r.X);
            Assert.Equal(52f, r.Y);
            Assert.Equal((width - Aces) / 2f, r.AcesX);
        }

        [Fact]
        public void WindowOpen_BothMoveBesideIt()
        {
            CommandRoom r = CommandRoom.Place(2580f, 900f, 52f, 2100f, 1028f, Aces);
            Assert.Equal(900f, r.X);
            Assert.True(r.FitsAces);
            Assert.True(r.AcesX >= r.X + LeftColumn.W);
            Assert.True(r.AcesX + Aces <= 2100f);
        }

        [Fact]
        public void NarrowGap_KeepsOnlyTheCaptions()
        {
            CommandRoom r = CommandRoom.Place(1920f, 900f, 52f, 1400f, 1028f, Aces);
            Assert.True(r.Fits);
            Assert.False(r.FitsAces);
        }

        [Fact]
        public void UnderTheLargeMap_FewerLines()
        {
            CommandRoom under = CommandRoom.Place(2580f, 12f, 810f, 2568f, 1028f, Aces), open = CommandRoom.Place(2580f, 12f, 52f, 2100f, 1028f, Aces);
            Assert.True(under.Fits);
            Assert.InRange(under.Rows, 1, open.Rows);
            Assert.Equal(RadioText.HistoryRows, open.Rows);
        }

        [Fact]
        public void NoRoom_NothingShows() => Assert.False(default(CommandRoom).Fits || CommandRoom.Place(1920f, 0f, 0f, 0f, 0f, Aces).Fits);
    }
}

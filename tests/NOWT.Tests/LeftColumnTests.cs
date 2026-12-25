using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class LeftColumnTests
    {
        private const float Row = 25.5f;

        [Fact]
        public void WithoutARadio_TheKillFeedHasTheCorner()
        {
            Assert.Equal(LeftColumn.Top, LeftColumn.KillsTop(0f, 0f));
            Assert.Equal(LeftColumn.Top, LeftColumn.CaptionsTop(0f));
            Assert.Equal(7, LeftColumn.Rows(LeftColumn.Top, Row, 7));
        }

        [Theory]
        [InlineData(0f)]
        [InlineData(45f)]
        [InlineData(90f)]
        public void OrdinaryCaptions_DontMoveTheKillFeed(float captions) =>
            Assert.Equal(LeftColumn.KillsUnderRadio, LeftColumn.KillsTop(116f, captions));

        [Theory]
        [InlineData(116f, 170f)]
        [InlineData(152f, 255f)] // every line of the panel and three long captions
        [InlineData(0f, 100f)]   // captions with no panel
        public void LongCaptions_PushTheKillFeedDown(float panel, float captions)
        {
            float bottom = LeftColumn.CaptionsTop(panel) + captions;
            Assert.True(LeftColumn.KillsTop(panel, captions) > bottom);
        }

        [Fact]
        public void KillFeed_StopsAtTheEndOfTheColumn()
        {
            int rows = LeftColumn.Rows(LeftColumn.KillsUnderRadio, Row, 7);
            Assert.Equal(7, rows);
            Assert.True(LeftColumn.KillsUnderRadio + rows * Row <= LeftColumn.End + 1f);
            Assert.Equal(1, LeftColumn.Rows(500f, Row, 7)); // the newest kill always shows
        }
    }
}

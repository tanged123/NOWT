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

        [Fact]
        public void MarkerLabelInTheColumn_StartsPastIt()
        {
            // "Long Road 6.0km" across the radio panel's first line, as in play
            float shift = LeftColumn.ShiftClear(172f, 250f, 520f, 34f, 52f);
            Assert.True(250f + shift > LeftColumn.X + LeftColumn.W);
            Assert.Equal(0f, LeftColumn.ShiftClear(172f, 250f + shift, 520f + shift, 34f, 52f)); // and stays there
        }

        [Fact]
        public void MarkerLabelAcrossTheDiagram_StartsPastTheSpeed()
        {
            // "Bombing range: buildings, armour, guns 17km" from the screen's edge, as in play
            float shift = LeftColumn.ShiftClearFlight(674f, -120f, 270f, 545f, 565f);
            Assert.True(-120f + shift > LeftColumn.FlightRight);
            Assert.Equal(0f, LeftColumn.ShiftClearFlight(674f, -120f + shift, 270f + shift, 545f, 565f));
        }

        [Theory]
        [InlineData(674f, 100f, 760f)] // under it
        [InlineData(674f, 100f, 380f)] // over it
        [InlineData(674f, 900f, 545f)] // to the right of it
        [InlineData(0f, 100f, 545f)]   // the flight HUD is hidden
        public void MarkerLabelClearOfTheFlightBlock_StaysPut(float bottom, float left, float top) =>
            Assert.Equal(0f, LeftColumn.ShiftClearFlight(bottom, left, left + 200f, top, top + 18f));

        [Theory]
        [InlineData(172f, 600f, 34f)]  // to the right of it
        [InlineData(172f, 100f, 300f)] // under it
        [InlineData(0f, 100f, 40f)]    // nothing showing in the corner
        public void MarkerLabelClearOfTheColumn_StaysPut(float bottom, float left, float top) =>
            Assert.Equal(0f, LeftColumn.ShiftClear(bottom, left, left + 200f, top, top + 18f));
    }
}

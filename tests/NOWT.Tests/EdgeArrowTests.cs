using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class EdgeArrowTests
    {
        private static readonly ScreenRect Text = new ScreenRect(32f, 392f, 32f, 180f);

        private static ScreenRect Scaled(float x, float y, ScreenRect a, float by) =>
            new ScreenRect(x + (a.Left - x) * by, x + (a.Right - x) * by, y + (a.Top - y) * by, y + (a.Bottom - y) * by);

        [Theory]
        [InlineData(0f, 140f, 0f, 50f, 138f, 165f)]    // from the left edge into a caption's name, as in play
        [InlineData(200f, 0f, 185f, 215f, 0f, 50f)]    // from the top edge into the radio panel
        [InlineData(0f, 0f, 0f, 40f, 0f, 40f)]         // from the corner itself
        public void AnArrowInTheText_ShrinksUntilItIsClear(float x, float y, float left, float right, float top, float bottom)
        {
            var arrow = new ScreenRect(left, right, top, bottom);
            float fit = EdgeArrow.Fit(x, y, arrow, Text);
            Assert.InRange(fit, EdgeArrow.Smallest, 0.99f);
            Assert.False(Scaled(x, y, arrow, fit).Touches(Text, LabelRoom.Gap - 0.01f));
        }

        [Theory]
        [InlineData(0f, 400f, 0f, 50f, 385f, 415f)]      // further down the left edge
        [InlineData(900f, 0f, 885f, 915f, 0f, 50f)]      // along the top, past the text
        [InlineData(0f, 190f, 0f, 50f, 190f, 215f)]      // just under the text, pointing away from it
        public void AnArrowClearOfTheText_KeepsItsSize(float x, float y, float left, float right, float top, float bottom) =>
            Assert.Equal(1f, EdgeArrow.Fit(x, y, new ScreenRect(left, right, top, bottom), Text));

        [Fact]
        public void AnArrowPointingAtAPlaceInTheText_KeepsItsSize() =>
            Assert.Equal(1f, EdgeArrow.Fit(200f, 100f, new ScreenRect(185f, 215f, 100f, 150f), Text));

        [Fact]
        public void AnArrowRightBesideTheText_StaysReadable() =>
            Assert.Equal(EdgeArrow.Smallest, EdgeArrow.Fit(27f, 100f, new ScreenRect(27f, 77f, 90f, 110f), Text));
    }
}

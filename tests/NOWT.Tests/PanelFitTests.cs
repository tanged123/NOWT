using Xunit;

namespace NOWT.Tests
{
    public class PanelFitTests
    {
        [Fact]
        public void A_line_takes_as_many_buttons_as_fit_with_their_gaps() =>
            Assert.Equal(new[] { 3, 1 }, PanelFit.Lines(new[] { 30f, 30f, 30f, 30f }, 5f, 100f));

        [Fact]
        public void A_line_may_be_exactly_full() =>
            Assert.Equal(new[] { 2 }, PanelFit.Lines(new[] { 45f, 50f }, 5f, 100f));

        [Fact]
        public void A_button_wider_than_the_panel_stands_alone() =>
            Assert.Equal(new[] { 1, 1, 1 }, PanelFit.Lines(new[] { 20f, 200f, 20f }, 5f, 100f));

        [Fact]
        public void Nothing_takes_no_lines() => Assert.Empty(PanelFit.Lines(new float[0], 5f, 100f));

        [Theory]
        [InlineData(500f, 1000f)] // clear of the strip: down at the edge
        [InlineData(410f, 1000f)]
        [InlineData(409f, 890f)]  // would touch it: above
        [InlineData(100f, 890f)]
        public void A_box_stands_over_the_corner_strip_only_where_they_would_meet(float left, float bottom) =>
            Assert.Equal(bottom, PanelFit.Bottom(left, 400f, 900f, 1000f, 10f));

        [Theory]
        [InlineData(120f, 120f)]
        [InlineData(900f, 640f)]
        [InlineData(-5f, 0f)]
        public void A_panel_grows_with_its_content_up_to_the_limit(float content, float height) =>
            Assert.Equal(height, PanelFit.Height(content, 640f));

        [Theory]
        [InlineData(0, 2, 0)]
        [InlineData(2, 2, 1)]
        [InlineData(3, 3, 1)]
        [InlineData(4, 2, 2)]
        [InlineData(5, 3, 2)]
        [InlineData(11, 3, 4)]
        public void Buttons_to_choose_from_stand_two_or_three_on_a_line(int n, int columns, int rows)
        {
            Assert.Equal(columns, PanelFit.Columns(n));
            Assert.Equal(rows, PanelFit.Rows(n, columns));
        }
    }
}

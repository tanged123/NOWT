using Xunit;

namespace NOWT.Tests
{
    public class FrameCostTests
    {
        [Fact]
        public void Sums_up_average_and_worst()
        {
            var c = new FrameCost();
            foreach (double ms in new[] { 0.1, 0.2, 1.5 }) c.Add(ms);
            Assert.Equal("0.600 ms a frame on average, 1.5 ms at worst, over 3 frames", c.Summary());
        }

        [Fact]
        public void Starts_over_when_cleared()
        {
            var c = new FrameCost();
            c.Add(9);
            c.Clear();
            Assert.Equal(0, c.Frames);
            Assert.Equal("0.000 ms a frame on average, 0.0 ms at worst, over 0 frames", c.Summary());
        }
    }
}

using Xunit;

namespace NOWT.Tests
{
    public class SliderLineTests
    {
        [Theory]
        [InlineData(0f, 6f, 0f)]
        [InlineData(-2f, 3f, 0.4f)]
        [InlineData(-10f, 10f, 0.5f)]
        [InlineData(20f, 60f, 0f)]  // zero isn't on it
        [InlineData(-5f, 0f, 0f)]   // nothing above zero: lit from the left as usual
        public void ZeroStandsWhereTheRangeCrossesIt(float min, float max, float zero) => Assert.Equal(zero, SliderLine.Zero(min, max), 4);

        [Fact]
        public void TheLineIsLitBetweenZeroAndTheGrip()
        {
            Assert.Equal((0f, 0.3f), SliderLine.Lit(0.3f, 0f));
            Assert.Equal((0.4f, 0.4f), SliderLine.Lit(0.4f, 0.4f)); // a 0 has nothing lit
            Assert.Equal((0.4f, 0.8f), SliderLine.Lit(0.8f, 0.4f));
            Assert.Equal((0.1f, 0.4f), SliderLine.Lit(0.1f, 0.4f));
        }
    }
}

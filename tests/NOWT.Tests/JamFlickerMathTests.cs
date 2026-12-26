using Xunit;

namespace NOWT.Tests
{
    public class JamFlickerMathTests
    {
        [Theory]
        [InlineData(-3f, 0.5f)] // strength 4, random 1: the game's alpha goes negative
        [InlineData(0f, 0.5f)]
        [InlineData(0.49f, 0.5f)]
        [InlineData(0.5f, 0.5f)]
        [InlineData(0.8f, 0.8f)]
        [InlineData(1f, 1f)]
        public void Dim_NeverDropsBelowTheFloor(float jammed, float kept)
        {
            Assert.Equal(kept, JamFlickerMath.MarkerAlpha(JamFlicker.Dim, jammed));
        }

        [Fact]
        public void Dim_HandlesNaN()
        {
            Assert.Equal(JamFlickerMath.DimFloor, JamFlickerMath.MarkerAlpha(JamFlicker.Dim, float.NaN));
        }

        [Theory]
        [InlineData(-3f)]
        [InlineData(0f)]
        [InlineData(0.7f)]
        public void Vanish_KeepsTheGamesAlpha(float jammed)
        {
            Assert.Equal(jammed, JamFlickerMath.MarkerAlpha(JamFlicker.Vanish, jammed));
        }

        [Fact]
        public void Off_SkipsTheGameEffect_OthersRunIt()
        {
            Assert.False(JamFlickerMath.RunGameEffect(JamFlicker.Off));
            Assert.True(JamFlickerMath.RunGameEffect(JamFlicker.Dim));
            Assert.True(JamFlickerMath.RunGameEffect(JamFlicker.Vanish));
        }
    }
}

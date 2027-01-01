using NOWT.Tweaks;
using Xunit;

public class FadeInMathTests
{
    [Fact]
    public void StartsAlmostSilentButNeverAtZero()
    {
        Assert.Equal(FadeInMath.Floor, FadeInMath.Gain(0f, 0.8f));
        Assert.Equal(FadeInMath.Floor, FadeInMath.Gain(-1f, 0.8f));
    }

    [Theory]
    [InlineData(0.8f, 0.8f)]
    [InlineData(5f, 0.8f)]
    [InlineData(0f, 0f)]
    public void FullWhenOver(float elapsed, float duration) => Assert.Equal(1f, FadeInMath.Gain(elapsed, duration));

    [Fact]
    public void RisesWithoutAJump()
    {
        float last = FadeInMath.Gain(0f, 0.8f);
        for (float t = 0.01f; t <= 0.81f; t += 0.01f)
        {
            float g = FadeInMath.Gain(t, 0.8f);
            Assert.InRange(g - last, 0f, 0.03f);
            last = g;
        }
        Assert.Equal(1f, last);
    }
}

using NOWT.Tweaks;
using Xunit;

public class GForceVisionMathTests
{
    [Fact]
    public void FullBloodPressureLooksNormal()
    {
        var v = GForceVisionMath.For(1f);
        Assert.Equal(GForceVisionMath.RestVignette, v.Vignette, 4);
        Assert.Equal(0f, v.Saturation, 4);
        Assert.Equal(0f, v.Black, 4);
        Assert.Equal(22000f, v.AudioCutoff, 1);
    }

    [Fact]
    public void BlackedOutIsFullyBlack()
    {
        var v = GForceVisionMath.For(GForceVisionMath.BlackedOut);
        Assert.Equal(1f, v.Vignette, 4);
        Assert.Equal(-100f, v.Saturation, 4);
        Assert.Equal(1f, v.Black, 4);
        Assert.Equal(250f, v.AudioCutoff, 1);
    }

    [Fact]
    public void EffectsComeInOneAfterAnother()
    {
        // Edges close in before the colour goes, and the colour goes before the picture dims.
        var v = GForceVisionMath.For(0.6f);
        Assert.True(v.Vignette > GForceVisionMath.RestVignette);
        Assert.True(v.Saturation < 0f);
        Assert.Equal(0f, v.Black, 4);

        var early = GForceVisionMath.For(0.8f);
        Assert.True(early.Vignette > GForceVisionMath.RestVignette);
        Assert.Equal(0f, early.Saturation, 4);
    }

    [Fact]
    public void EveryEffectGrowsSteadilyAsBloodPressureFalls()
    {
        var prev = GForceVisionMath.For(1f);
        for (float bp = 0.99f; bp >= 0f; bp -= 0.01f)
        {
            var v = GForceVisionMath.For(bp);
            Assert.True(v.Vignette >= prev.Vignette);
            Assert.True(v.Saturation <= prev.Saturation);
            Assert.True(v.Black >= prev.Black);
            Assert.True(v.AudioCutoff <= prev.AudioCutoff);
            prev = v;
        }
    }

    [Fact]
    public void BlackDimsGraduallyNotAllAtOnce()
    {
        // No step bigger than a few percent per 0.01 of blood pressure: a fade, not a cut.
        float prev = GForceVisionMath.For(GForceVisionMath.BlackFrom).Black;
        for (float bp = GForceVisionMath.BlackFrom - 0.01f; bp >= GForceVisionMath.BlackTo; bp -= 0.01f)
        {
            float b = GForceVisionMath.For(bp).Black;
            Assert.True(b - prev < 0.06f, $"jump of {b - prev} at {bp}");
            prev = b;
        }
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(2f)]
    public void OutOfRangeValuesAreClamped(float bp)
    {
        var v = GForceVisionMath.For(bp);
        Assert.InRange(v.Black, 0f, 1f);
        Assert.InRange(v.Vignette, GForceVisionMath.RestVignette, 1f);
    }

    [Fact]
    public void RampRejectsBackwardsBounds()
    {
        Assert.Throws<System.ArgumentException>(() => GForceVisionMath.Ramp(0.5f, 0.2f, 0.6f));
    }
}

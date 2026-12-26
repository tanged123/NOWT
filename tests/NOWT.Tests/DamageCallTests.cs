using NOWT;
using Xunit;

public class DamageCallTests
{
    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(0.03f, 0.9f)] // lost a flap
    public void Says_it_flies_on_when_it_does(float lost, float nose) => Assert.True(DamageCall.FliesOn(true, false, lost, nose));

    [Theory]
    [InlineData(false, false, 0f, 1f)]   // ejected, dead or written off
    [InlineData(true, true, 0f, 1f)]     // fuel on fire
    [InlineData(true, false, 0.13f, 1f)] // the AI ejects at its next look
    [InlineData(true, false, 0.08f, 1f)] // coming apart
    [InlineData(true, false, 0f, -0.2f)] // tumbling
    public void Keeps_quiet_when_it_is_lost(bool pilotIn, bool burning, float lost, float nose) =>
        Assert.False(DamageCall.FliesOn(pilotIn, burning, lost, nose));
}

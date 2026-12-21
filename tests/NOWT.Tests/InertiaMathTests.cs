using System;
using NOWT.Tweaks;
using Xunit;

public class InertiaMathTests
{
    private const float Dt = 1f / 60f;

    private static InertiaMath.HeadLag Run(Axes rate, float lagTime, float seconds, float dt = Dt)
    {
        var lag = new InertiaMath.HeadLag();
        for (float t = 0f; t < seconds; t += dt) lag.Step(rate, lagTime, dt);
        return lag;
    }

    [Fact]
    public void DampReachesTargetWithoutOvershoot()
    {
        float v = 10f, vel = 0f, lowest = float.MaxValue;
        for (int i = 0; i < 600; i++)
        {
            v = InertiaMath.Damp(v, 0f, ref vel, 0.2f, Dt);
            lowest = Math.Min(lowest, v);
        }
        Assert.Equal(0f, v, 3);
        Assert.True(lowest >= 0f, $"overshot to {lowest}");
    }

    [Fact]
    public void DampIsStableOnLongFrames()
    {
        float v = 10f, vel = 0f;
        for (int i = 0; i < 20; i++) v = InertiaMath.Damp(v, 0f, ref vel, 0.05f, 0.5f);
        Assert.InRange(v, 0f, 10f);
        Assert.False(float.IsNaN(v));
    }

    [Fact]
    public void NoTurnMeansNoLag()
    {
        var lag = Run(Axes.Zero, 0.2f, 2f);
        Assert.Equal(0f, lag.Angle.X, 5);
        Assert.Equal(0f, lag.Angle.Y, 5);
        Assert.Equal(0f, lag.Angle.Z, 5);
    }

    [Fact]
    public void SteadyRollTrailsByRateTimesLagTime()
    {
        // 90 deg/s roll with a 0.2 s lag time: the head settles 18 deg behind, opposite to the roll.
        var lag = Run(new Axes(0f, 0f, 90f), 0.2f, 3f);
        Assert.Equal(-18f, lag.Angle.Z, 0);
        Assert.Equal(0f, lag.Angle.X, 5);
    }

    [Fact]
    public void LagDoesNotDependOnFrameRate()
    {
        var at30 = Run(new Axes(40f, 0f, 0f), 0.15f, 3f, 1f / 30f);
        var at240 = Run(new Axes(40f, 0f, 0f), 0.15f, 3f, 1f / 240f);
        Assert.Equal(at240.Angle.X, at30.Angle.X, 0);
    }

    [Fact]
    public void HeadSettlesBackWhenTheTurnStops()
    {
        var lag = Run(new Axes(0f, 60f, 0f), 0.2f, 2f);
        Assert.True(lag.Angle.Y < -5f);
        for (int i = 0; i < 180; i++) lag.Step(Axes.Zero, 0.2f, Dt);
        Assert.Equal(0f, lag.Angle.Y, 2);
    }

    [Fact]
    public void LagStateIsBoundedOnHugeRates()
    {
        var lag = Run(new Axes(0f, 0f, 100000f), 0.5f, 1f);
        Assert.Equal(-InertiaMath.MaxLagState, lag.Angle.Z, 3);
    }

    [Fact]
    public void ShapedScalesPerAxisAndClamps()
    {
        Axes s = InertiaMath.Shaped(new Axes(-10f, 4f, -30f), new Axes(0.5f, 0f, 1f), 15f);
        Assert.Equal(-5f, s.X, 5);
        Assert.Equal(0f, s.Y, 5);
        Assert.Equal(-15f, s.Z, 5);
    }

    [Fact]
    public void FeltLoadIsOneGUpWhenNotAccelerating()
    {
        Axes load = InertiaMath.FeltLoad(Axes.Zero);
        Assert.Equal(1f, load.Y, 5);
        Axes rested = InertiaMath.Rested(load);
        Assert.Equal(0f, rested.Y, 5);
    }

    [Fact]
    public void FreeFallFeelsWeightless()
    {
        Axes load = InertiaMath.FeltLoad(new Axes(0f, -InertiaMath.G, 0f));
        Assert.Equal(0f, load.Y, 5);
    }

    [Fact]
    public void PullingGPushesTheHeadDown()
    {
        var shift = new InertiaMath.GShift();
        for (int i = 0; i < 120; i++) shift.Step(new Axes(0f, 5f, 0f), 0.01f, 1f, 0.1f, Dt);
        Assert.Equal(-0.04f, shift.Offset.Y, 3); // 4 G above resting x 1 cm per G
        Assert.Equal(0f, shift.Offset.X, 5);
    }

    [Fact]
    public void BrakingPushesTheHeadForwardAndShiftIsCapped()
    {
        var shift = new InertiaMath.GShift();
        for (int i = 0; i < 120; i++) shift.Step(new Axes(0f, 1f, -3f), 0.02f, 0.05f, 0.1f, Dt);
        Assert.Equal(0.05f, shift.Offset.Z, 4); // would be 0.06, held at the 0.05 cap
    }

    [Fact]
    public void LowPassAveragesSpikes()
    {
        // A velocity change that shows up on one frame in three (physics steps slower than frames).
        float f = 0f;
        for (int i = 0; i < 600; i++) f = InertiaMath.LowPass(f, i % 3 == 0 ? 30f : 0f, 0.1f, Dt);
        Assert.InRange(f, 7f, 13f);
    }
}

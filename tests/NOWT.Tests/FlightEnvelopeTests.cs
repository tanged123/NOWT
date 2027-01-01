using System;
using NOWT.MouseFlight;
using Xunit;

public class StallGuardTests
{
    const float Dt = 0.02f; // one physics tick at 50 Hz

    static void Run(StallGuard g, float seconds, float aoa, float speed, float limit = 26.8f, float margin = 12f, bool active = true)
    {
        for (float t = 0f; t < seconds; t += Dt) g.Update(Dt, aoa, speed, limit, margin, active);
    }

    [Theory]
    [InlineData(100f, 0f, 0f)]       // flying straight along the nose
    [InlineData(100f, -10f, 5.71f)]  // air from below: nose above the flight path
    [InlineData(100f, 10f, -5.71f)]  // negative AoA
    [InlineData(-4.1f, -58.7f, 94f)] // the screenshot: 212 km/h at 94 deg, moving slightly backwards along the nose
    [InlineData(-50f, -1f, 178.85f)] // tail slide
    public void AngleOfAttackCoversEveryAttitude(float vFwd, float vUp, float expected)
    {
        Assert.Equal(expected, StallGuard.AngleOfAttack(vFwd, vUp), 1);
    }

    [Fact]
    public void AngleOfAttackIsZeroAtRest()
    {
        Assert.Equal(0f, StallGuard.AngleOfAttack(0f, 0f));
    }

    [Theory]
    [InlineData(170f, -170f, 20f)]
    [InlineData(-170f, 170f, -20f)]
    [InlineData(10f, 30f, 20f)]
    public void DeltaAngleWraps(float a, float b, float expected)
    {
        Assert.Equal(expected, StallGuard.DeltaAngle(a, b), 3);
    }

    [Fact]
    public void DeepStallTakesOverAndHandsBackOnceFlying()
    {
        var g = new StallGuard();
        Run(g, 0.5f, aoa: 94f, speed: 59f);
        Assert.True(g.Stalled);
        Assert.Equal(1f, g.Weight, 3);

        // AoA back under the limit: hands back after the exit delay, then blends out.
        Run(g, StallGuard.ExitDelay + 0.05f, aoa: 10f, speed: 80f);
        Assert.False(g.Stalled);
        Assert.True(g.Weight < 1f && g.Weight > 0f);
        Run(g, StallGuard.BlendOut + 0.05f, aoa: 10f, speed: 80f);
        Assert.Equal(0f, g.Weight);
    }

    [Fact]
    public void HardTurnAtTheLimitIsNotAStall()
    {
        // The controllers hold the AoA at the limit in a hard turn; the guard must leave that alone.
        var g = new StallGuard();
        Run(g, 5f, aoa: 26.8f + 11f, speed: 150f);
        Assert.False(g.Stalled);
        Assert.Equal(0f, g.Weight);
    }

    [Fact]
    public void OneTickSpikeDoesNotTrigger()
    {
        var g = new StallGuard();
        g.Update(Dt, 60f, 100f, 26.8f, 12f, true);
        g.Update(Dt, 10f, 100f, 26.8f, 12f, true);
        Run(g, 1f, aoa: 10f, speed: 100f);
        Assert.False(g.Stalled);
    }

    [Fact]
    public void NegativeStallCountsToo()
    {
        var g = new StallGuard();
        Run(g, 0.5f, aoa: -60f, speed: 60f);
        Assert.True(g.Stalled);
    }

    [Fact]
    public void TailSlideAtNoSpeedStaysAStall()
    {
        // At the top of a vertical climb the airspeed passes through zero; the AoA then means nothing, so
        // the recovery must not hand back just because it briefly reads small.
        var g = new StallGuard();
        Run(g, 0.5f, aoa: 120f, speed: 30f);
        Run(g, 2f, aoa: 0f, speed: 2f);
        Assert.True(g.Stalled);
    }

    [Fact]
    public void InactiveLetsGo()
    {
        var g = new StallGuard();
        Run(g, 0.5f, aoa: 94f, speed: 59f);
        Run(g, 1f, aoa: 94f, speed: 59f, active: false);
        Assert.False(g.Stalled);
        Assert.Equal(0f, g.Weight);
    }

    [Fact]
    public void RecoveryPushesTowardTheFlightPath()
    {
        Assert.Equal(-1f, StallGuard.RecoveryPitch(94f, 0f, 13.4f), 3);   // full push in a deep stall
        Assert.Equal(1f, StallGuard.RecoveryPitch(-60f, 0f, 13.4f), 3);   // full pull in a negative stall
        Assert.Equal(0f, StallGuard.RecoveryPitch(13.4f, 0f, 13.4f), 3);  // done at the target AoA
        // Nose already dropping fast: the damping eases the push so it doesn't tumble over.
        Assert.True(StallGuard.RecoveryPitch(20f, -60f, 13.4f) > StallGuard.RecoveryPitch(20f, 0f, 13.4f));
    }

    [Fact]
    public void RecoveryStopsRollAndSpin()
    {
        Assert.True(StallGuard.RecoveryRoll(90f) < 0f);
        Assert.True(StallGuard.RecoveryYaw(-40f) > 0f);
        Assert.Equal(0f, StallGuard.RecoveryRoll(0f));
        Assert.Equal(-1f, StallGuard.RecoveryYaw(500f));
    }

    [Fact]
    public void TriggerIsLimitPlusMargin()
    {
        Assert.Equal(38.8f, StallGuard.TriggerAoA(26.8f, 12f), 3);
        Assert.Equal(17f, StallGuard.TriggerAoA(0f, 12f), 3); // a broken limit can't make it trigger at 0
    }
}

public class OscillationDetectorTests
{
    const float Dt = 0.02f;

    [Fact]
    public void RockingTurnsTheAxisDownAndCalmBringsItBack()
    {
        var d = new OscillationDetector(10f);
        // 2 Hz rocking at +-40 deg/s for 3 s.
        for (int i = 0; i < 150; i++) d.Update(Dt, 40f * (float)Math.Sin(2 * Math.PI * 2 * i * Dt), true);
        Assert.True(d.Gain < 0.5f);
        float low = d.Gain;
        for (int i = 0; i < 500; i++) d.Update(Dt, 0f, true);
        Assert.True(d.Gain > low);
    }

    [Fact]
    public void SlowTurnsAreLeftAlone()
    {
        var d = new OscillationDetector(10f);
        // 0.2 Hz: an ordinary series of turns.
        for (int i = 0; i < 1000; i++) d.Update(Dt, 40f * (float)Math.Sin(2 * Math.PI * 0.2 * i * Dt), true);
        Assert.Equal(1f, d.Gain, 3);
    }

    [Fact]
    public void ReversalsWhileThePlayerFliesDontCount()
    {
        var d = new OscillationDetector(10f);
        for (int i = 0; i < 150; i++) d.Update(Dt, 40f * (float)Math.Sin(2 * Math.PI * 2 * i * Dt), active: false);
        Assert.Equal(1f, d.Gain, 3);
    }

    [Fact]
    public void DisabledResets()
    {
        var d = new OscillationDetector(10f);
        for (int i = 0; i < 150; i++) d.Update(Dt, 40f * (float)Math.Sin(2 * Math.PI * 2 * i * Dt), true);
        d.Update(Dt, 0f, true, enabled: false);
        Assert.Equal(1f, d.Gain);
    }
}

public class LearnerFitTests
{
    // Sums straight from a player's NOWT_learned.txt (2026-12-12): type axis bin Suu Suw Sww Suy Swy N.

    [Fact]
    public void AgileRollFitIsKept()
    {
        // JP_FS20_NA roll, 400-425 m/s bin: A ~ 8100, B ~ 19.5 (steady ~415 deg/s). It used to be rejected
        // (A over 5000, B over 12), and the controller flew the stock default A 800 / B 3 instead.
        Assert.True(LearnerFit.Solve(LearnerFit.Roll, 10.213144189373496, -4440.2876881113916, 2116160.4600517442,
            -3915.1214240224026, 5316245.7463683188, 496.1957662740092, out float A, out float B));
        Assert.InRange(A, 7000f, 9000f);
        Assert.InRange(B, 18f, 21f);
    }

    [Fact]
    public void LightFighterRollFitIsKept()
    {
        Assert.True(LearnerFit.Solve(LearnerFit.Roll, 6.435561136877654, -1583.3191421351826, 453528.45504069916,
            3073.6284927980723, 472963.09315238358, 374.13526912074428, out float A, out _));
        Assert.InRange(A, 5000f, 5500f);
    }

    [Fact]
    public void NegativeDampingIsStillRejected()
    {
        // King Viper roll, 100-125 m/s: A ~7, B ~0.13 (coupling and slow, high-AoA flight read as a response). Not believable.
        Assert.False(LearnerFit.Solve(LearnerFit.Roll, 68.824465442786078, 568.18116307404171, 16462.471277599278,
            582.58738863521637, 6334.21822911605, 418.16089162764342, out _, out _));
    }

    [Fact]
    public void TooFewSamplesIsNotFitted()
    {
        Assert.False(LearnerFit.Solve(LearnerFit.Roll, 10, -4000, 2000000, -4000, 5000000, 100, out _, out _));
    }

    /// <summary>
    /// Largest yaw rate (deg/s) left after 4 s when the nose, already on the mark, gets a nudge. The plant is the
    /// Project Wingman Mk.1 at speed: a smoothed stick asks its own fast rate controller for up to 52 deg/s,
    /// two physics ticks later. The stick is the rate loop's feedback (Yaw Response Time 0.5 s) for a response of A.
    /// </summary>
    private static float RockingAfterNudge(float A)
    {
        const float dt = 0.02f, maxRate = 51.6f, tau = 0.5f, smooth = 40f, ownLoop = 30f;
        float rate = 8f, s1 = 0f, s2 = 0f, late = 0f, stick1 = 0f, stick2 = 0f;
        for (int i = 0; i < 250; i++)
        {
            float stick = System.Math.Clamp(-rate / tau / A, -1f, 1f);
            s1 += (stick2 - s1) * (1f - (float)System.Math.Exp(-smooth * dt));
            stick2 = stick1; stick1 = stick;
            s2 += (s1 - s2) * (1f - (float)System.Math.Exp(-smooth * dt));
            rate += (s2 * maxRate - rate) * (1f - (float)System.Math.Exp(-ownLoop * dt));
            if (i >= 200) late = System.Math.Max(late, System.Math.Abs(rate));
        }
        return late;
    }

    [Fact]
    public void RateCommandAircraftDoesNotRock()
    {
        LearnerFit.RateCommand(51.6f, out float A, out float B);
        Assert.Equal(51.6f, A / B, 2);
        Assert.True(RockingAfterNudge(40f) > 5f); // the stock default: never settles, and trips the oscillation guard
        Assert.True(RockingAfterNudge(A) < 0.1f);
    }

    [Fact]
    public void RateCommandIsBelievable()
    {
        LearnerFit.RateCommand(401f, out float rollA, out float rollB);
        Assert.True(LearnerFit.Believable(LearnerFit.Roll, rollA, rollB));
    }

    [Theory]
    [InlineData(LearnerFit.Roll, 1439f, 0.3f, false)] // VTOLTrainer1's bogus fit: tiny B
    [InlineData(LearnerFit.Roll, 800f, 3f, true)]     // stock default
    [InlineData(LearnerFit.Roll, 30000f, 60f, false)] // past every bound
    [InlineData(LearnerFit.Yaw, 400f, 5f, false)]     // rudder can't become twitchy
    public void Believable(int axis, float A, float B, bool ok)
    {
        Assert.Equal(ok, LearnerFit.Believable(axis, A, B));
    }
}

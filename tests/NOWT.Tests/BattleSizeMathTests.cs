using NOWT.Tweaks;
using Xunit;

namespace NOWT.Tests
{
    public class BattleSizeMathTests
    {
        [Theory]
        [InlineData(4, 3f, 16, 12)]   // Escalation
        [InlineData(6, 3f, 16, 16)]   // capped
        [InlineData(5, 1.5f, 16, 8)]  // 7.5 rounds up
        [InlineData(4, 1f, 16, 4)]
        [InlineData(16, 3f, 12, 16)]  // the cap never takes aircraft away
        [InlineData(0, 3f, 16, 0)]    // no AI launches wanted
        public void LimitIsRaisedWithinTheCap(int mission, float multiplier, int most, int expected) =>
            Assert.Equal(expected, BattleSizeMath.Limit(mission, multiplier, most));

        [Theory]
        [InlineData(12, 3f, 4)]   // Escalation as the page opens it: back to the mission's own 4
        [InlineData(8, 1.5f, 5)]
        [InlineData(64, 3f, 16)]  // never more than the game's own slider
        [InlineData(40, 1f, 16)]
        [InlineData(1, 3f, 1)]
        [InlineData(0, 3f, 0)]
        public void APickedNumberShrinksWhileSlow(int picked, float multiplier, int expected) =>
            Assert.Equal(expected, BattleSizeMath.WhileSlow(picked, multiplier));

        [Theory]
        [InlineData("Breakout, Carrier Duel", "carrier duel", true)]
        [InlineData("Breakout", "Breakout 2", false)]
        [InlineData("", "Breakout", false)]
        [InlineData("Breakout,", "", false)]
        [InlineData("Breakout", null, false)]
        public void MissionsAreFoundByWholeName(string names, string mission, bool expected) =>
            Assert.Equal(expected, BattleSizeMath.Listed(names, mission));

        private static void Run(FrameRateGate gate, float fps, float seconds, float minimum = 50f)
        {
            for (float t = 0f; t < seconds; t += 1f / fps) gate.Frame(1f / fps, minimum);
        }

        [Fact]
        public void StaysOpenThroughAStutterAndLoading()
        {
            var gate = new FrameRateGate();
            Run(gate, 100f, 5f);
            gate.Frame(0.2f, 50f);
            gate.Frame(16f, 50f);
            Assert.True(gate.FastEnough);
        }

        [Fact]
        public void ClosesWhenSlowAndNeedsHeadroomToReopen()
        {
            var gate = new FrameRateGate();
            Run(gate, 100f, 5f);
            Run(gate, 40f, 30f);
            Assert.False(gate.FastEnough);
            Run(gate, 52f, 60f);
            Assert.False(gate.FastEnough);
            Run(gate, 70f, 60f);
            Assert.True(gate.FastEnough);
        }

        [Fact]
        public void NoMinimumMeansAlwaysOpen()
        {
            var gate = new FrameRateGate();
            Run(gate, 15f, 30f, minimum: 0f);
            Assert.True(gate.FastEnough);
        }
    }
}

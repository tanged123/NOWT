using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class ThreatMathTests
    {
        [Theory]
        [InlineData("IR", "IR")]
        [InlineData("SARH", "SARH")]
        [InlineData("ARH", "ARH")]
        [InlineData("INS / Opt.", "OPT")]
        [InlineData("Optical", "OPT")]
        [InlineData("Laser", "LSR")]
        [InlineData("", "MSL")]
        [InlineData(null, "MSL")]
        [InlineData("Radiation", "RADIATION")]
        public void SeekerTag(string seeker, string tag) => Assert.Equal(tag, ThreatMath.SeekerTag(seeker));

        [Theory]
        [InlineData(0f, 12)]
        [InlineData(14.9f, 12)]
        [InlineData(15f, 1)]
        [InlineData(90f, 3)]
        [InlineData(180f, 6)]
        [InlineData(-180f, 6)]
        [InlineData(-90f, 9)]
        [InlineData(-120f, 8)]
        [InlineData(270f, 9)]
        [InlineData(-15.1f, 11)]
        [InlineData(345f, 12)]
        [InlineData(720f, 12)]
        public void Clock(float bearing, int hour) => Assert.Equal(hour, ThreatMath.Clock(bearing));

        [Theory]
        [InlineData(0f, "")]
        [InlineData(20f, "")]
        [InlineData(20.1f, "HIGH")]
        [InlineData(-20.1f, "LOW")]
        [InlineData(-89f, "LOW")]
        public void HighLow(float elevation, string word) => Assert.Equal(word, ThreatMath.HighLow(elevation));

        [Fact]
        public void Position_AddsHighOrLowOnlyWhenOffTheHorizon()
        {
            Assert.Equal("8 O'CLOCK LOW", ThreatMath.Position(-120f, -30f));
            Assert.Equal("12 O'CLOCK", ThreatMath.Position(3f, 5f));
            Assert.Equal("3 O'CLOCK HIGH", ThreatMath.Position(95f, 45f));
        }

        [Fact]
        public void TimeToImpact_IsDistanceOverClosingSpeed()
        {
            Assert.Equal(5f, ThreatMath.TimeToImpact(3000f, 600f), 4);
        }

        [Theory]
        [InlineData(0f)]
        [InlineData(1f)]
        [InlineData(-300f)]
        public void TimeToImpact_InfiniteWhenNotClosing(float closing) =>
            Assert.True(float.IsPositiveInfinity(ThreatMath.TimeToImpact(3000f, closing)));

        [Fact]
        public void Urgency_SoonerImpactFirst_ThenNearestOfTheRest()
        {
            float farFast = ThreatMath.Urgency(6000f, 1500f); // 4 s
            float nearSlow = ThreatMath.Urgency(2000f, 200f); // 10 s
            float nearOpening = ThreatMath.Urgency(500f, -100f); // not closing
            float farOpening = ThreatMath.Urgency(4000f, 0f);
            Assert.True(farFast < nearSlow);
            Assert.True(nearSlow < nearOpening);
            Assert.True(nearOpening < farOpening);
        }

        [Theory]
        [InlineData(6.4f, "6")]
        [InlineData(0.2f, "0")]
        [InlineData(-1f, "0")]
        [InlineData(float.PositiveInfinity, "--")]
        [InlineData(float.NaN, "--")]
        public void Seconds(float tti, string text) => Assert.Equal(text, ThreatMath.Seconds(tti));

        [Fact]
        public void Callout_IsSentenceCaseWithDistance()
        {
            Assert.Equal("4.2 km, 7 o'clock high", ThreatMath.Callout(4150f, -150f, 30f));
            Assert.Equal("0.8 km, 12 o'clock", ThreatMath.Callout(800f, 2f, 0f));
        }

        [Fact]
        public void Others_SkipsTheUrgentOneAndCaps()
        {
            Assert.Equal(new[] { 0, 2, 3 }, ThreatMath.Others(5, 1, 3));
            Assert.Equal(new[] { 1 }, ThreatMath.Others(2, 0, 3));
            Assert.Empty(ThreatMath.Others(1, 0, 3));
            Assert.Equal(new[] { 0, 1 }, ThreatMath.Others(2, -1, 3));
        }
    }
}

using NOWT;
using Xunit;
using static NOWT.MissileThreatMath;

namespace NOWT.Tests
{
    public class MissileThreatMathTests
    {
        [Fact]
        public void TimeToImpactIsDistanceOverClosing() => Assert.Equal(4f, TimeToImpact(3200f, 800f), 3);

        [Theory]
        [InlineData(0f)]
        [InlineData(-200f)]
        [InlineData(0.5f)]
        public void NotClosingNeverImpacts(float closing) => Assert.True(float.IsPositiveInfinity(TimeToImpact(3000f, closing)));

        [Theory]
        [InlineData("IR", "IR")]
        [InlineData("ARH", "ARH")]
        [InlineData("SARH", "SAR")]
        [InlineData("ARAD", "ARM")]
        [InlineData("Optical", "OPT")]
        [InlineData("INS / Opt.", "OPT")]
        [InlineData("Laser", "LSR")]
        [InlineData("INS", "INS")]
        [InlineData("", "MSL")]
        [InlineData(null, "MSL")]
        [InlineData("Datalink", "DAT")]
        public void SeekerTagsAreShort(string seeker, string tag) => Assert.Equal(tag, ShortSeeker(seeker));

        [Theory]
        [InlineData("IR", "IR")]
        [InlineData("ARH", "RDR")]
        [InlineData("SARH", "RDR")]
        [InlineData("Laser", "LSR")]
        [InlineData("", "MSL")]
        public void KindTagsSayWhichCountermeasure(string seeker, string tag) => Assert.Equal(tag, KindTag(seeker));

        [Theory]
        [InlineData("ARH", 3, false)]      // still flying on the launcher's data
        [InlineData("ARH", 2, true)]  // pitbull: its own radar is looking for you
        [InlineData("ARH", 1, true)]
        [InlineData("SARH", 1, true)]   // the launcher is painting you
        [InlineData("SARH", 2, false)] // lost you
        [InlineData("IR", 3, false)]
        public void SeekerStateDecidesWhenFarOut(string seeker, int mode, bool critical) =>
            Assert.Equal(critical, Critical(seeker, (SeekerMode)mode, 20f));

        [Fact]
        public void AnythingAboutToHitIsCritical() => Assert.True(Critical("IR", SeekerMode.Passive, 3f));

        [Fact]
        public void LabelShowsSeekerAndSeconds()
        {
            Assert.Equal("ARH 7", Label("ARH", 6.6f));
            Assert.Equal("IR 0", Label("IR", -1f));
            Assert.Equal("SAR", Label("SARH", float.PositiveInfinity));
        }
    

        [Theory]
        [InlineData("ARH", 0)]
        [InlineData(" SARH ", 0)]
        [InlineData("IR", 1)]
        [InlineData("Optical", 2)]
        [InlineData("", 2)]
        [InlineData(null, 2)]
        public void GuidanceOf_SplitsRadarFromHeatSeekers(string seeker, int expected)
        {
            Assert.Equal((MissileThreatMath.Guidance)expected, MissileThreatMath.GuidanceOf(seeker));
        }
}
}

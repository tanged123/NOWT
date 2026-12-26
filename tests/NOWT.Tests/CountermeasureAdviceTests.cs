using Xunit;
using static NOWT.CountermeasureAdvice;

namespace NOWT.Tests
{
    public class CountermeasureAdviceTests
    {
        [Theory]
        [InlineData("IR", "Flares")]
        [InlineData("ARH", "Ecm")]
        [InlineData(" SARH ", "Ecm")]
        [InlineData("Optical", "None")]
        [InlineData("ARAD", "None")]
        [InlineData("", "None")]
        [InlineData(null, "None")]
        public void Against_FollowsTheSeeker(string seeker, string expected) => Assert.Equal(expected, Against(seeker).ToString());

        [Fact]
        public void Of_ReadsTheGamesThreatTypes()
        {
            Assert.Equal(Kind.Flares, Of(new[] { "IR" }));
            Assert.Equal(Kind.Ecm, Of(new[] { "ARH", "SARH" }));
            Assert.Equal(Kind.Flares | Kind.Ecm, Of(new[] { "IR", "ARH" }));
            Assert.Equal(Kind.None, Of(new string[0]));
            Assert.Equal(Kind.None, Of(null));
        }

        [Fact]
        public void NoMissiles_AdvisesNothing() => Assert.Equal(Kind.None, Now(new (string, float)[0]));

        [Fact]
        public void OneMissile_AdvisesItsAnswer_HoweverFar()
        {
            Assert.Equal(Kind.Flares, Now(new[] { ("IR", 3000f) }));
            Assert.Equal(Kind.Ecm, Now(new[] { ("ARH", 60000f) }));
        }

        [Fact]
        public void BothSorts_TheNearestDecides_WhileTheOtherIsFar()
        {
            Assert.Equal(Kind.Flares, Now(new[] { ("ARH", 20000f), ("IR", 3000f) }));
            Assert.Equal(Kind.Ecm, Now(new[] { ("ARH", 8000f), ("IR", 9000f) }));
        }

        [Fact]
        public void BothSortsCloseBy_AdvisesBoth() =>
            Assert.Equal(Kind.Flares | Kind.Ecm, Now(new[] { ("SARH", 4900f), ("IR", 2000f) }));

        [Fact]
        public void MissilesNothingFools_DontHideTheOthers() =>
            Assert.Equal(Kind.Ecm, Now(new[] { ("Optical", 500f), ("ARH", 12000f) }));
    }
}

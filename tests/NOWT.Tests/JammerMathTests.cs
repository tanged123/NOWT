using Xunit;

namespace NOWT.Tests
{
    public class JammerMathTests
    {
        [Fact]
        public void FullPowerPlaysAtTheRatedVolume() => Assert.Equal(1f, JammerMath.Volume(1f, 1f, 1f), 3);

        [Fact]
        public void AWeakJammerIsQuieterButStillEasyToHear()
        {
            Assert.Equal(0.76f, JammerMath.Volume(0.4f, 1f, 1f), 3);
            Assert.True(JammerMath.Volume(0.01f, 1f, 1f) >= JammerMath.QuietestShare);
        }

        [Theory]
        [InlineData(0f)]
        [InlineData(-1f)]
        [InlineData(float.NaN)]
        public void WithoutPowerItIsSilent(float share) => Assert.Equal(0f, JammerMath.Volume(share, 1f, 1f));

        [Fact]
        public void RatedVolumeAndSettingBothScaleIt() => Assert.Equal(0.25f, JammerMath.Volume(1f, 0.5f, 0.5f), 3);

        [Theory]
        [InlineData(1f, "ECM 100%")]
        [InlineData(0.404f, "ECM 40%")]
        [InlineData(0f, "ECM 0%")]
        [InlineData(1.2f, "ECM 100%")]
        public void TagShowsTheStrength(float share, string text) => Assert.Equal(text, JammerMath.Tag("ECM", share));
    }

    public class MissileLockLossTests
    {
        // 1 = active lock, 2 = active search, 3 = passive: the game's Missile.SeekerMode.
        [Theory]
        [InlineData("ARH", 2, true)]
        [InlineData("SARH", 2, true)]
        [InlineData("ARH", 1, false)]
        [InlineData("ARH", 3, false)]
        [InlineData("IR", 2, false)]
        [InlineData(null, 2, false)]
        public void OnlyASearchingRadarMissileHasNoLock(string seeker, int mode, bool noLock) =>
            Assert.Equal(noLock, MissileThreatMath.NoLock(seeker, (MissileThreatMath.SeekerMode)mode));
    }

    public class YieldLeftTests
    {
        [Fact]
        public void StaysPutWhenThereIsRoom() => Assert.Equal(0f, HudLayoutMath.YieldLeft(333f, 0f, 16f, 20f));

        [Fact]
        public void MovesInWholeStepsClearOfTheNeighbour()
        {
            float moved = HudLayoutMath.YieldLeft(333f, 348f, 16f, 20f); // needs 31
            Assert.Equal(40f, moved);
            Assert.Equal(moved, HudLayoutMath.YieldLeft(333f, 350f, 16f, 20f)); // a wider digit doesn't shift it
        }
    }
}

using NOWT.Tweaks;
using Xunit;

namespace NOWT.Tests
{
    public class MissileKindTests
    {
        [Fact]
        public void BetterAgainstAir_IsAirToAir() =>
            Assert.Equal(WeaponKind.AirToAir, MissileKind.From(antiAir: 0.8f, antiSurface: 0.1f, antiRadar: 0f));

        [Theory]
        [InlineData(0f, 0.7f)]
        [InlineData(0.05f, 1f)]
        [InlineData(1f, 1f)]
        public void AtLeastAsGoodAgainstSurface_IsSurface(float antiAir, float antiSurface) =>
            Assert.Equal(WeaponKind.Surface, MissileKind.From(antiAir, antiSurface, antiRadar: 0f));

        [Fact]
        public void AntiRadarMissile_IsSurface() =>
            Assert.Equal(WeaponKind.Surface, MissileKind.From(antiAir: 0f, antiSurface: 0f, antiRadar: 1f));

        [Fact]
        public void NoRatings_AsOnTheAntiSatelliteMissile_IsOther() =>
            Assert.Equal(WeaponKind.Other, MissileKind.From(antiAir: 0f, antiSurface: 0f, antiRadar: 0f));
    }
}

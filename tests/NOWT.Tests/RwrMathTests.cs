using Xunit;

namespace NOWT.Tests
{
    public class RwrMathTests
    {
        [Theory]
        [InlineData(false, false, false, (int)RwrMath.Tier.Aware)]
        [InlineData(true, false, false, (int)RwrMath.Tier.Critical)]
        [InlineData(false, true, false, (int)RwrMath.Tier.Critical)]
        [InlineData(false, false, true, (int)RwrMath.Tier.Lethal)]
        [InlineData(true, true, true, (int)RwrMath.Tier.Lethal)]
        public void TierOf_GuidingBeatsTargetingBeatsSweeping(bool targeted, bool locked, bool guiding, int expected)
        {
            Assert.Equal((RwrMath.Tier)expected, RwrMath.TierOf(targeted, locked, guiding));
        }

        [Fact]
        public void TierRadius_PutsMoreDangerousThreatsCloserToTheCentre()
        {
            Assert.True(RwrMath.TierRadius(RwrMath.Tier.Lethal) < RwrMath.TierRadius(RwrMath.Tier.Critical));
            Assert.True(RwrMath.TierRadius(RwrMath.Tier.Critical) < RwrMath.TierRadius(RwrMath.Tier.Aware));
            Assert.True(RwrMath.TierRadius(RwrMath.Tier.Aware) < 1f); // inside the rim, clear of the rim strobe
        }

        [Theory]
        [InlineData((int)RwrMath.Kind.Air, "FS-12", null, "FS-12")]
        [InlineData((int)RwrMath.Kind.Air, " kr-67 ", null, "KR-67")]
        [InlineData((int)RwrMath.Kind.Air, "", "Aryx_Interceptor1", "AIR")]          // modded aircraft with no code
        [InlineData((int)RwrMath.Kind.Air, "Aryx_LightFighter1", null, "AIR")]      // code too long to read at a glance
        [InlineData((int)RwrMath.Kind.Ship, "DD", "Destroyer1", "SHP")]
        [InlineData((int)RwrMath.Kind.Ground, null, "RadarSAM1", "SAM")]
        [InlineData((int)RwrMath.Kind.Ground, null, "radarStation1", "EW")]
        [InlineData((int)RwrMath.Kind.Ground, null, "HLT-R", "RDR")]
        [InlineData((int)RwrMath.Kind.Ground, "X", "SomethingNew", "GND")]
        public void Designator_LabelsEachKindOfEmitter(int kind, string code, string jsonKey, string expected)
        {
            Assert.Equal(expected, RwrMath.Designator((RwrMath.Kind)kind, code, jsonKey));
        }

        [Theory]
        [InlineData(500f, "HI")]
        [InlineData(-500f, "LO")]
        [InlineData(100f, "")]
        [InlineData(-150f, "")]
        public void HiLo_OnlyCallsOutAClearHeightDifference(float dy, string expected)
        {
            Assert.Equal(expected, RwrMath.HiLo(dy));
        }

        [Theory]
        [InlineData(0f, -90f, 90f)]
        [InlineData(120f, 30f, -150f)]
        [InlineData(-170f, 100f, -80f)]
        public void BeamBearings_AreNinetyDegreesEitherSideOfTheThreat(float bearing, float left, float right)
        {
            var (l, r) = RwrMath.BeamBearings(bearing);
            Assert.Equal(left, l, 3);
            Assert.Equal(right, r, 3);
        }

        [Theory]
        [InlineData(190f, -170f)]
        [InlineData(-190f, 170f)]
        [InlineData(180f, 180f)]
        [InlineData(-180f, 180f)]
        [InlineData(720f, 0f)]
        public void Wrap_BringsAnglesIntoOneTurn(float deg, float expected)
        {
            Assert.Equal(expected, RwrMath.Wrap(deg), 3);
        }
    }
}

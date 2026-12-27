using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class AircraftTagsTests
    {
        private static AircraftTags T(string tier, string nation) => AircraftTags.Read(new[] { tier, "", nation });

        [Fact]
        public void Read_TakesWhatItKnows()
        {
            AircraftTags t = T("Bomber", "Europe");
            Assert.Equal("ELITE", AircraftTags.TierLabels[t.Tier]);
            Assert.Equal(4, t.LitBars);
            Assert.Equal("EU", t.NationCode);
        }

        [Theory]
        [InlineData("Boscali", "BOS")]
        [InlineData("Primeva", "PRI")]
        [InlineData("Estovakia", "EST")]
        [InlineData("Russia", "RU")]
        public void Read_FictionalNationsLikeRealOnes(string nation, string code) => Assert.Equal(code, T("Elite", nation).NationCode);

        [Fact]
        public void Read_UnknownIsNone()
        {
            foreach (AircraftTags t in new[] { default, AircraftTags.Read(null), AircraftTags.Read(new string[0]), T("Mythical", "") })
            {
                Assert.Equal(-1, t.Tier);
                Assert.Equal(-1, t.Nation);
                Assert.Equal(0, t.LitBars);
                Assert.Equal("", t.NationCode);
            }
        }

        [Fact]
        public void ANumberOfBars_IsOneWord()
        {
            for (int i = 0; i < AircraftTags.Tiers.Length; i++)
            {
                AircraftTags t = T(AircraftTags.Tiers[i], "");
                Assert.Equal(i, t.Tier);
                Assert.Equal(i + 1, t.LitBars);
                Assert.Equal(AircraftTags.LitFor(i), t.LitBars);
            }
            Assert.Equal(T("Elite", "").Tier, T("Bomber", "").Tier); // one filter button finds both
        }

        [Fact]
        public void Lists_BelongTogether()
        {
            Assert.Equal(AircraftTags.Tiers.Length, AircraftTags.TierLabels.Length);
            Assert.Equal(AircraftTags.Nations.Length, AircraftTags.NationCodes.Length);
            Assert.Equal(AircraftTags.NationCodes.Length, new System.Collections.Generic.HashSet<string>(AircraftTags.NationCodes).Count);
            for (int i = 0; i < AircraftTags.Tiers.Length; i++) Assert.InRange(AircraftTags.LitFor(i), 1, AircraftTags.Bars);
        }
    }
}

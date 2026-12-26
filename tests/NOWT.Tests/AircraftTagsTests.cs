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

        [Fact]
        public void Filter_AnyWithinARow_BothRowsTogether()
        {
            var f = new TagFilter();
            Assert.True(f.Passes(default)); // nothing chosen
            f.ToggleTier(T("Elite", "").Tier);
            f.ToggleTier(T("Ace", "").Tier);
            Assert.True(f.Passes(T("Ace", "US")));
            Assert.False(f.Passes(T("Fodder", "US")));
            Assert.False(f.Passes(default)); // an aircraft without a tier is in none
            f.ToggleNation(T("", "Russia").Nation);
            Assert.False(f.Passes(T("Ace", "US")));
            Assert.True(f.Passes(T("Ace", "Russia")));
            f.ToggleTier(T("Ace", "").Tier); // off again
            Assert.False(f.Passes(T("Ace", "Russia")));
            f.Clear();
            Assert.False(f.Any);
            Assert.True(f.Passes(T("Fodder", "China")));
        }

        [Fact]
        public void Filter_RanksGoWithTheNations()
        {
            var f = new TagFilter();
            f.ToggleRank(3);
            f.ToggleRank(4);
            Assert.True(f.Any);
            Assert.True(f.Passes(T("Elite", "US"), 4));
            Assert.False(f.Passes(T("Elite", "US"), 5));
            f.ToggleNation(T("", "Russia").Nation);
            Assert.False(f.Passes(T("Elite", "US"), 4));
            f.Clear();
            Assert.False(f.HasRank(3));
            Assert.True(f.Passes(T("Elite", "US"), 5));
        }
    }
}

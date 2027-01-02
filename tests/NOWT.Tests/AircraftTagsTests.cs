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
            Assert.Equal("Europe", t.NationName);
            Assert.Equal("EU", t.NationCode);
        }

        [Theory]
        [InlineData("Boscali", "BOS")]
        [InlineData("Primeva", "PRI")]
        [InlineData("Estovakia", "EST")]
        [InlineData("Russia", "RU")]
        [InlineData("South Korea", "KR")]
        [InlineData("Pacific Federation", "PF")]
        public void Read_FictionalNationsLikeRealOnes(string nation, string code) => Assert.Equal(code, T("Elite", nation).NationCode);

        [Fact]
        public void Read_UnknownIsNone()
        {
            foreach (AircraftTags t in new[] { default, AircraftTags.Read(null), AircraftTags.Read(new string[0]), T("Mythical", "") })
            {
                Assert.Equal(-1, t.Nation);
                Assert.Equal("", t.NationCode);
            }
        }

        [Theory]
        [InlineData("South Korea", null)]
        [InlineData("none", null)]
        [InlineData("", null)]
        [InlineData("Atlantis", "Atlantis")]
        public void Unlisted_NamesOnlyANationThatIsMissing(string nation, string missing) =>
            Assert.Equal(missing, AircraftTags.Unlisted(new[] { "Elite", "", nation }));

        [Fact]
        public void Unlisted_NothingToReadIsNotMissing()
        {
            Assert.Null(AircraftTags.Unlisted(null));
            Assert.Null(AircraftTags.Unlisted(new string[0]));
        }

        [Fact]
        public void Lists_BelongTogether()
        {
            Assert.Equal(AircraftTags.Nations.Length, AircraftTags.NationCodes.Length);
            Assert.Equal(AircraftTags.NationCodes.Length, new System.Collections.Generic.HashSet<string>(AircraftTags.NationCodes).Count);
        }
    }
}

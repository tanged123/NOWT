using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class AircraftFactsTests
    {
        private static readonly AircraftFacts Hog = AircraftFacts.Read(new[] { "A-10E Thunderbolt II", "dani", "", "Same job as the Brawler.", "", "", "1", "" });
        private static readonly AircraftFacts Cricket = AircraftFacts.Read(new[] { "Vanilla", "Shockfront Studios", "Often", "", "", "", "", "" });

        [Fact]
        public void Read_KeepsTheGuidesFields()
        {
            Assert.True(Hog.Known);
            Assert.Equal("dani", Hog.Author);
            Assert.Equal(1f, Hog.RankBefore);
            Assert.Null(Hog.PriceBefore);
            Assert.True(Hog.Modded);
            Assert.True(Hog.Rebalanced);
        }

        [Fact]
        public void TheGamesOwn_IsNeitherModdedNorRebalanced()
        {
            Assert.False(Cricket.Modded);
            Assert.False(Cricket.Rebalanced);
        }

        [Fact]
        public void UnknownOrShortFacts_AreEmpty()
        {
            AircraftFacts none = AircraftFacts.Read(null), cut = AircraftFacts.Read(new[] { "Some mod", null });
            Assert.False(none.Known);
            Assert.Equal("", none.Mod);
            Assert.False(none.Modded);
            Assert.Equal("", cut.Author);
            Assert.Null(cut.RcsBefore);
        }

        [Fact]
        public void Numbers_ReadTheSameInEveryLanguage()
        {
            var old = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                Assert.Equal(0.05f, AircraftFacts.Read(new[] { "", "", "", "", "", "", "", "0.05" }).RcsBefore);
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = old; }
        }

        private static bool Passes(ShowcaseFilter f, AircraftFacts facts) => f.Passes(2, default, facts, "A-10E", "A-10E Thunderbolt II");

        [Theory]
        [InlineData("a-10", true)]
        [InlineData("thunder", true)]
        [InlineData("DANI", true)]
        [InlineData("brawler", false)]
        public void Search_LooksAtNameModAndAuthor(string query, bool found)
        {
            Assert.Equal(found, Passes(new ShowcaseFilter { query = query }, Hog));
        }

        [Fact]
        public void Search_IgnoresTheFilters()
        {
            Assert.True(Passes(new ShowcaseFilter { query = "A-10", group = 5, rebalanced = true }, Cricket));
        }

        [Fact]
        public void Filters_AllHaveToPass()
        {
            var f = new ShowcaseFilter { group = 2, rebalanced = true, modded = true };
            Assert.True(Passes(f, Hog));
            Assert.False(Passes(f, Cricket));
            f.group = 1;
            Assert.False(Passes(f, Hog));
            f.Clear();
            Assert.False(f.Any);
            Assert.True(Passes(f, Cricket));
        }
    }
}

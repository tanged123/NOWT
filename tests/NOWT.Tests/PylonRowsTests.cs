using System.Linq;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class PylonRowsTests
    {
        private static string Rows(bool[] mirrors, string[] fitted, params int[] split) =>
            string.Join(" ", PylonRows.Build(mirrors, fitted, split).Select(r => r.Pair ? $"{r.first}+{r.second}" : $"{r.first}"));

        [Fact]
        public void APairWithTheSameWeapon_SharesARow() =>
            Assert.Equal("0 1+2 3", Rows(new[] { false, false, true, false }, new[] { "gun", "aam", "aam", "" }));

        [Fact]
        public void EmptyPairs_ShareARowToo() => Assert.Equal("0+1", Rows(new[] { false, true }, new[] { "", "" }));

        [Fact]
        public void DifferentWeapons_StandApart() => Assert.Equal("0 1", Rows(new[] { false, true }, new[] { "aam", "pod" }));

        [Fact]
        public void ASplitPair_StandsApart() => Assert.Equal("0 1 2+3", Rows(new[] { false, true, false, true }, new[] { "", "", "", "" }, 0));

        [Fact]
        public void ThreeInARow_PairOnlyOnce() => Assert.Equal("0+1 2", Rows(new[] { false, true, true }, new[] { "a", "a", "a" }));

        [Fact]
        public void NoStations_NoRows() => Assert.Equal("", Rows(new bool[0], new string[0]));
    }
}

using System.Collections.Generic;
using System.Linq;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class FittingRulesTests
    {
        // set 2 needs sets 0 and 1 empty; a "big" weapon fits set 2 only
        private static IReadOnlyList<byte> NeedsEmpty(int set) => set == 2 ? new byte[] { 0, 1 } : null;
        private static bool Fits(int set, string weapon) => weapon != "big" || set == 2;

        private static string Settle(int first, params string[] want) =>
            string.Join(" ", FittingRules.Settle(want, 3, Fits, NeedsEmpty, first).Select(w => w ?? "-"));

        [Fact]
        public void WhatFits_Stays() => Assert.Equal("aam gun -", Settle(-1, "aam", "gun", null));

        [Fact]
        public void WhatDoesNotFit_IsLeftOff() => Assert.Equal("- gun -", Settle(-1, "big", "gun", null));

        [Fact]
        public void ARuledOutWeapon_IsLeftOff() => Assert.Equal("aam - -", Settle(-1, "aam", null, "big"));

        [Fact]
        public void TheSetChangedLast_KeepsItsWeapon() => Assert.Equal("aam - big", Settle(2, "aam", null, "big"));

        [Fact]
        public void AShortOrLongList_IsTakenAsFarAsItGoes()
        {
            Assert.Equal("aam - -", Settle(-1, "aam"));
            Assert.Equal("aam gun -", Settle(-1, "aam", "gun", null, "aam", "aam"));
        }

        [Fact]
        public void BlockedBy_NamesTheSetInTheWay()
        {
            Assert.Equal(1, FittingRules.BlockedBy(2, new[] { null, "gun", null }, NeedsEmpty));
            Assert.Equal(-1, FittingRules.BlockedBy(2, new string[] { null, null, "big" }, NeedsEmpty));
            Assert.Equal(-1, FittingRules.BlockedBy(0, new[] { null, "gun", "big" }, NeedsEmpty));
        }

        [Fact]
        public void BlockedBy_IgnoresSetsTheAircraftDoesNotHave() =>
            Assert.Equal(-1, FittingRules.BlockedBy(0, new[] { "gun" }, _ => new byte[] { 7 }));
    }
}

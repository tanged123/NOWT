using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class AmmoTextTests
    {
        [Fact]
        public void NoReserve_IsJustTheCount()
        {
            Assert.Equal("12", AmmoText.Format(12, hasReserve: false, reserve: 99));
            Assert.Equal("0", AmmoText.Format(0, false, 0));
        }

        [Fact]
        public void Reserve_IsASmallerSuffix()
        {
            Assert.Equal("4<size=65%>+24</size>", AmmoText.Format(4, true, 24));
        }

        [Fact]
        public void SpentReserve_StillShows()
        {
            Assert.Equal("0<size=65%>+0</size>", AmmoText.Format(0, true, 0));
        }

        [Fact]
        public void NegativeNumbers_ShowAsZero()
        {
            Assert.Equal("0", AmmoText.Format(-3, false, 0));
            Assert.Equal("2<size=65%>+0</size>", AmmoText.Format(2, true, -5));
        }

        [Theory]
        [InlineData("AAM-36", "AAM-36 Scimitar", "AAM-36")]
        [InlineData("", "Tusko-B (HE)", "TUSKO-B (HE)")]
        [InlineData(null, null, "")]
        [InlineData("B61", "B61 (340kt)", "B61 (340kt)")]
        [InlineData("GSB-N (3.0MT)", "GSB-N Repentance (3Mt)", "GSB-N (3Mt)")]
        [InlineData("TBM 20kt", "Piledriver TBM (20kt)", "TBM (20kt)")]
        [InlineData("SLB-36", "SLB-36 (3x 150kt)", "SLB-36 (3x 150kt)")]
        [InlineData("", "Piledriver TBM (20kt)", "PILEDRIVER TBM (20kt)")]
        public void NuclearWeapons_KeepTheirYield(string shortName, string fullName, string shown)
        {
            Assert.Equal(shown, AmmoText.WeaponName(shortName, fullName));
        }
    }
}

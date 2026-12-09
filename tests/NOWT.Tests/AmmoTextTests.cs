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
    }
}

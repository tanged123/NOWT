using Xunit;

namespace NOWT.Tests
{
    public class CameraPairTests
    {
        [Fact]
        public void Alone_IsCentred()
        {
            Assert.Equal(0f, CameraPair.CentreX(left: true, otherShowing: false));
            Assert.Equal(0f, CameraPair.CentreX(left: false, otherShowing: false));
        }

        [Fact]
        public void Pair_SitsEitherSideWithTheGapBetween()
        {
            float l = CameraPair.CentreX(left: true, otherShowing: true);
            float r = CameraPair.CentreX(left: false, otherShowing: true);
            Assert.Equal(-r, l);
            Assert.Equal(CameraPair.Gap, (r - CameraPair.W / 2f) - (l + CameraPair.W / 2f), 3);
        }
    }
}

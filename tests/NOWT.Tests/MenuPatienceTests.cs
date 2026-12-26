using Xunit;

namespace NOWT.Tests
{
    public class MenuPatienceTests
    {
        private static MenuPatience Fresh()
        {
            var p = new MenuPatience();
            p.Start();
            return p;
        }

        /// <summary>A real start with 150 mods: 5 s for the map, then one frame of 3.9 s before the mission runs.</summary>
        [Fact]
        public void ASlowStart_IsNotAFailure()
        {
            MenuPatience p = Fresh();
            Assert.False(p.RanOut(5.4f, false));
            Assert.False(p.RanOut(1f, false));
            for (int i = 0; i < 33; i++) Assert.False(p.RanOut(0.016f, false));
            Assert.False(p.RanOut(3.9f, true));
            for (int i = 0; i < 60; i++) Assert.False(p.RanOut(0.016f, true));
        }

        [Fact]
        public void AMissionThatNeverStarts_IsGivenUp()
        {
            MenuPatience p = Fresh();
            int frames = 1;
            while (!p.RanOut(0.02f, true) && frames < 10000) frames++;
            Assert.InRange(frames * 0.02f, MenuPatience.AfterMap - 0.1f, MenuPatience.AfterMap + 0.1f);
        }

        [Fact]
        public void AMapThatNeverLoads_IsGivenUp()
        {
            MenuPatience p = Fresh();
            Assert.False(p.RanOut(MenuPatience.ForMap - 1f, false));
            Assert.True(p.RanOut(2f, false));
        }

        [Fact]
        public void Start_BeginsAgain()
        {
            MenuPatience p = Fresh();
            Assert.True(p.RanOut(MenuPatience.ForMap + 1f, false));
            p.Start();
            Assert.False(p.RanOut(1f, false));
        }
    }
}

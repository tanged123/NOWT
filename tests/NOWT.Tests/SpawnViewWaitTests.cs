using NOWT.MouseFlight;
using Xunit;

namespace NOWT.Tests
{
    public class SpawnViewWaitTests
    {
        private static SpawnViewWait Fresh()
        {
            var w = new SpawnViewWait();
            w.Start();
            return w;
        }

        /// <summary>The first spawn of the BG-280 Bastion: one frame of 3.6 s, the next of 0.7 s.</summary>
        [Fact]
        public void ASpawnThatFreezesTheGame_IsStillTried()
        {
            SpawnViewWait w = Fresh();
            Assert.False(w.RanOut(3.581f));
            Assert.False(w.RanOut(0.677f));
            Assert.False(w.RanOut(0.030f));
        }

        [Fact]
        public void AViewThatNeverBecomesTheCockpit_IsGivenUp()
        {
            SpawnViewWait w = Fresh();
            int frames = 1;
            while (!w.RanOut(0.02f) && frames < 10000) frames++;
            Assert.InRange(frames * 0.02f, SpawnViewWait.GiveUpAfter - 0.1f, SpawnViewWait.GiveUpAfter + 0.1f);
        }

        [Fact]
        public void Start_BeginsAgain()
        {
            SpawnViewWait w = Fresh();
            while (!w.RanOut(0.1f)) { }
            w.Start();
            Assert.False(w.RanOut(0.1f));
        }
    }
}

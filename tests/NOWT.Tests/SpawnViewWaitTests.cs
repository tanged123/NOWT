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

        [Fact]
        public void TheSwitch_WaitsForTheAircraftsSetup()
        {
            SpawnViewWait w = Fresh();
            for (int i = 0; i < SpawnViewWait.DelayFrames; i++) Assert.Equal(SpawnViewWait.Step.Wait, w.Next(0.007f));
            Assert.Equal(SpawnViewWait.Step.Try, w.Next(0.007f));
        }

        /// <summary>The first spawn of the BG-280 Bastion: one frame of 3.6 s, the next of 0.7 s.</summary>
        [Fact]
        public void ASpawnThatFreezesTheGame_IsStillTried()
        {
            SpawnViewWait w = Fresh();
            w.Next(3.581f);
            w.Next(0.677f);
            w.Next(0.007f);
            Assert.Equal(SpawnViewWait.Step.Try, w.Next(0.030f));
        }

        [Fact]
        public void AViewThatNeverBecomesTheCockpit_IsGivenUp()
        {
            SpawnViewWait w = Fresh();
            int frames = 1;
            while (w.Next(0.02f) != SpawnViewWait.Step.GiveUp && frames < 10000) frames++;
            Assert.InRange(frames * 0.02f, SpawnViewWait.GiveUpAfter - 0.1f, SpawnViewWait.GiveUpAfter + 0.1f);
        }

        [Fact]
        public void Start_BeginsAgain()
        {
            SpawnViewWait w = Fresh();
            while (w.Next(0.1f) != SpawnViewWait.Step.GiveUp) { }
            w.Start();
            Assert.Equal(SpawnViewWait.Step.Wait, w.Next(0.007f));
        }
    }
}

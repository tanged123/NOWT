using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class SharedVolumeTests
    {
        private readonly SharedVolume shared = new SharedVolume();
        private float volume;

        private float Play(float share)
        {
            volume = shared.Step(volume, share);
            shared.Written(volume);
            return volume;
        }

        [Fact]
        public void AFullShare_ChangesNothing()
        {
            volume = 0.9f;
            Assert.Equal(0.9f, Play(1f));
        }

        [Fact]
        public void TheShareIsTakenOnce_NotEveryFrame()
        {
            volume = 0.8f;
            for (int i = 0; i < 100; i++) Play(0.5f);
            Assert.Equal(0.4f, volume, 4);
        }

        [Fact]
        public void MovingTheSlider_CountsFromTheModsOwnVolume_EvenAfterSilence()
        {
            volume = 0.8f;
            Assert.Equal(0f, Play(0f));
            Assert.Equal(0f, Play(0f));
            Assert.Equal(0.2f, Play(0.25f), 4);
            Assert.Equal(0.8f, Play(1f), 4);
        }

        [Fact]
        public void ANewLine_StartsFromTheVolumeTheModGivesIt()
        {
            volume = 0.8f;
            Play(0.5f);
            volume = 0.6f;
            Assert.Equal(0.3f, Play(0.5f), 4);
            volume = 0.6f;
            Assert.Equal(0.3f, Play(0.5f), 4);
        }
    }
}

using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class MusicDipTests
    {
        private const float Frame = 1f / 60f;
        private readonly MusicDip dip = new MusicDip();

        private float Run(bool talking, float seconds)
        {
            for (float t = 0f; t < seconds; t += Frame) dip.Step(talking, Frame);
            return dip.Gain;
        }

        [Fact]
        public void Silence_LeavesTheMusicAlone() => Assert.Equal(1f, Run(false, 5f));

        [Fact]
        public void ALine_LowersTheMusicAndNoFurther()
        {
            Assert.InRange(Run(true, MusicDip.DownSeconds / 2f), MusicDip.Low + 0.01f, 0.99f);
            Assert.Equal(MusicDip.Low, Run(true, 10f));
        }

        [Fact]
        public void TheGapBeforeAnAnswer_KeepsItDown()
        {
            Run(true, 3f);
            Assert.Equal(MusicDip.Low, Run(false, 0.6f));
        }

        [Fact]
        public void AfterTheLastWord_ItComesBackSlowly()
        {
            Run(true, 3f);
            Assert.InRange(Run(false, MusicDip.HoldSeconds + MusicDip.UpSeconds / 2f), MusicDip.Low + 0.1f, 0.9f);
            Assert.Equal(1f, Run(false, MusicDip.UpSeconds));
        }

        [Fact]
        public void AStall_DoesNotOvershoot()
        {
            Assert.Equal(MusicDip.Low, dip.Step(true, 3f));
            Assert.Equal(1f, dip.Step(false, 10f));
        }
    }
}

using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class LineWatchTests
    {
        private const float Frame = 1f / 60f;
        private readonly LineWatch watch = new LineWatch();

        private bool? Run(bool moving, bool halted, float seconds, float frame = Frame)
        {
            for (float t = 0f; t < seconds; t += frame)
            {
                bool? heard = watch.Step(moving, halted, frame);
                if (heard != null) return heard;
            }
            return null;
        }

        [Fact]
        public void WithoutALine_ThereIsNothingToJudge() => Assert.Null(Run(false, false, 5f));

        [Fact]
        public void ALineThatMoves_IsHeard_AndSaidOnce()
        {
            watch.Start(3f);
            Assert.True(watch.Step(true, false, Frame));
            Assert.Null(Run(true, false, 5f));
        }

        [Fact]
        public void ALineThatNeverMoves_IsSilent_AndSaidOnce()
        {
            watch.Start(3f);
            Assert.Null(Run(false, false, LineWatch.Patience * 0.8f));
            Assert.False(Run(false, false, 1f));
            Assert.Null(Run(false, false, 5f));
        }

        [Fact]
        public void ALineWithoutLength_IsALostRecording()
        {
            watch.Start(0f);
            Assert.False(Run(false, false, 1f));
        }

        [Fact]
        public void WhileTheGameHoldsTheSound_TheLineWaits()
        {
            watch.Start(3f);
            Assert.Null(Run(false, true, 30f));
            Assert.True(watch.Step(true, false, Frame));
        }

        [Fact]
        public void OneLongFrame_DoesNotMakeALineSilent()
        {
            watch.Start(3f);
            Assert.Null(watch.Step(false, false, 5f));
            Assert.True(watch.Step(true, false, Frame));
        }

        [Fact]
        public void ACutOffOrVeryShortLine_IsNotJudged()
        {
            watch.Start(3f);
            watch.Stop();
            Assert.Null(Run(false, false, 2f));
            watch.Start(LineWatch.Shortest / 2f);
            Assert.Null(Run(false, false, 2f));
        }
    }
}

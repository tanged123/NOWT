using System.Linq;
using NOWT;
using Xunit;
using Span = NOWT.CallsignCut.Span;

namespace NOWT.Tests
{
    public class CallsignCutTests
    {
        [Theory]
        [InlineData("Falcon one-one, Larix Tower. Cleared for takeoff.", "Larix Tower. Cleared for takeoff.")]
        [InlineData("Falcon 1-1, runway two three left.", "Runway two three left.")]
        [InlineData("Falcon one one, Overwatch. Copy.", "Overwatch. Copy.")]
        [InlineData("Copy, Falcon one-one! Get here fast!", "Copy! Get here fast!")]
        [InlineData("Unassigned aircraft, Maris Tower. Your callsign is Falcon one-one. Taxi.", "Unassigned aircraft, Maris Tower. Taxi.")]
        [InlineData("Olis Tower. Unassigned aircraft, your callsign is Falcon one-one. Taxi.", "Olis Tower. Unassigned aircraft. Taxi.")]
        [InlineData("Orca one, Overwatch. Falcon one-one is inbound to support. Falcon one-one, you're supporting Orca one.",
            "Orca one, Overwatch. You're supporting Orca one.")]
        [InlineData("Falcon one-one, Overwatch. Copy, you're responding to Broken Arrow. Hunter one, Falcon one-one is inbound. Falcon, keep them in the fight.",
            "Overwatch. Copy, you're responding to Broken Arrow.")]
        [InlineData("Falcon one-two, hold short.", "Falcon one-two, hold short.")]     // someone else
        [InlineData("Falcon 1-10, hold short.", "Falcon 1-10, hold short.")]
        [InlineData("Traffic ahead, Falcon one-one. Hold short.", "Traffic ahead, Falcon one-one. Hold short.")]
        [InlineData("Falcon one-one.", "Falcon one-one.")]                              // nothing else to show
        [InlineData("Missile inbound.", "Missile inbound.")]
        [InlineData(null, null)]
        public void Caption_DropsYourCallsign(string text, string expected) => Assert.Equal(expected, CallsignCut.Caption(text, 1));

        [Theory]
        [InlineData("Falcon one-twenty-two, hold short.", 22, "Hold short.")]
        [InlineData("Falcon one-twenty-two, hold short.", 20, "Falcon one-twenty-two, hold short.")]
        [InlineData("Falcon one-one, hold short.", 2, "Falcon one-one, hold short.")]
        [InlineData("Falcon one-two, number two. Traffic ahead, Falcon one-one.", 2, "Number two. Traffic ahead, Falcon one-one.")]
        public void Caption_KeepsTheOthersInCoop(string text, int slot, string expected) => Assert.Equal(expected, CallsignCut.Caption(text, slot));

        [Fact]
        public void Cuts_AreTheCallsignsThemselves()
        {
            float[] clip = Voice(3f);
            Assert.Equal(new[] { new Span(0, 9000) }, CallsignCut.Cuts("Falcon one-one, hold short.", clip, new[] { new Span(0, 9000) }));
            Assert.Equal(new[] { new Span(0, clip.Length) }, CallsignCut.Cuts("Falcon one-one.", clip, new[] { new Span(0, 999999) }));
            Assert.Empty(CallsignCut.Cuts(null, clip, new[] { new Span(999998, 999999) }));
        }

        [Fact]
        public void Cuts_TakeTheSentenceThatNamesYou()
        {
            float[] clip = Voice(6f, (2f, 0.35f), (2.5f, 0.05f)); // a pause between sentences, then one between words
            Span cut = Assert.Single(CallsignCut.Cuts("Maris Tower. Your callsign is Falcon one-one. Taxi.", clip, new[] { At(3.3f, 4f) }));
            Assert.InRange(cut.Start, At(2.25f, 0).Start, At(2.36f, 0).Start);
            Assert.Equal(At(0, 4f).End, cut.End);
        }

        [Fact]
        public void Cuts_WithoutAPauseTakeOnlyTheCallsign()
        {
            Span callsign = At(3f, 4f);
            Assert.Equal(new[] { callsign }, CallsignCut.Cuts("Your callsign is Falcon one-one.", Voice(6f), new[] { callsign }));
        }

        [Fact]
        public void Cuts_JoinWhatIsSaidAboutYouAndToYou()
        {
            Assert.Equal(new[] { At(1f, 4f) }, CallsignCut.Cuts("Orca one, Overwatch. Falcon one-one is inbound to support. Falcon one-one, you're supporting Orca one.",
                Voice(6f), new[] { At(1f, 1.5f), At(3f, 4f) }));
        }

        [Fact]
        public void Cuts_EndBeforeTheCallTurnsToOthers()
        {
            float[] clip = Voice(8f, (4f, 0.4f));
            Span[] cuts = CallsignCut.Cuts("Falcon one-one, Overwatch. Copy. Hunter one, Falcon one-one is inbound. Falcon, keep them in the fight.",
                clip, new[] { At(0f, 1f), At(5.2f, 6f) });
            Assert.Equal(At(0f, 1f), cuts[0]);
            Assert.InRange(cuts[1].Start, At(4.25f, 0).Start, At(4.41f, 0).Start);
            Assert.Equal(clip.Length, cuts[1].End);
        }

        [Fact]
        public void Cut_ClosesUpWithoutClicks()
        {
            float[] clip = Voice(3f);
            float[] start = CallsignCut.Cut(clip, new[] { At(0f, 1f) });
            Assert.Equal(clip.Length - CallsignCut.Rate, start.Length);
            Assert.Equal(0f, start[0]);
            Assert.Equal(clip.Last(), start.Last());

            float[] middle = CallsignCut.Cut(clip, new[] { At(1f, 2f) });
            Assert.Equal(clip.Length - CallsignCut.Rate + 600, middle.Length);
            Assert.Equal(clip[0], middle[0]);
            Assert.All(middle.Skip(CallsignCut.Rate - 1).Take(602), x => Assert.Equal(0f, x));

            Assert.Equal(480, CallsignCut.Cut(clip, new[] { At(0f, 3f) }).Length); // nothing left: Overwatch still wants a clip
        }

        [Fact]
        public void Silence_FindsTheEmptyCallsign()
        {
            float[] clip = Voice(3f);
            for (int i = 100; i < 200; i++) clip[i] = 0f;
            for (int i = 30000; i < 36000; i++) clip[i] = 0f;
            Assert.Equal(new Span(30000, 36000), CallsignCut.Silence(clip));
        }

        [Fact]
        public void Unlisted_KnowsRecordingsByHash()
        {
            Assert.Equal(new Span(0, 21820), Assert.Single(CallsignCut.Unlisted("91A33F8FFEF4206210161e37ad6f5a937f45fd5ffa01ff1c8350e9d2080e5bc0")));
            Assert.Null(CallsignCut.Unlisted("0000000000000000"));
            Assert.Null(CallsignCut.Unlisted(null));
        }

        private static Span At(float start, float end) => new Span((int)(start * CallsignCut.Rate), (int)(end * CallsignCut.Rate));

        /// <summary>A steady "voice" (never exactly zero), with quiet stretches at the given times.</summary>
        private static float[] Voice(float seconds, params (float at, float length)[] quiet)
        {
            var clip = new float[(int)(seconds * CallsignCut.Rate)];
            for (int i = 0; i < clip.Length; i++) clip[i] = i % 2 == 0 ? 0.2f : -0.2f;
            foreach (var (at, length) in quiet)
                for (int i = 0; i < (int)(length * CallsignCut.Rate); i++) clip[(int)(at * CallsignCut.Rate) + i] *= 0.01f;
            return clip;
        }
    }
}

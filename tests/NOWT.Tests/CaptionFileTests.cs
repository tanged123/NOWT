using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class CaptionFileTests
    {
        [Fact]
        public void Words_ByFileName()
        {
            CaptionFile f = CaptionFile.Parse(new[] { "# a comment\twith a tab", "", "fox2_1.wav\tFox two!", " Hit_1.wav \t Good hit. ", "no tab here", "empty.wav\t " });
            Assert.Equal(2, f.Count);
            Assert.Equal("Fox two!", f.Words("fox2_1.wav"));
            Assert.Equal("Good hit.", f.Words("hit_1.WAV"));
            Assert.Null(f.Words("empty.wav"));
            Assert.Null(f.Words("other.wav"));
            Assert.Null(f.Words(null));
        }

        [Fact]
        public void Words_FromAPathCutAtTheFront()
        {
            CaptionFile f = CaptionFile.Parse(new[] { "kill_1.wav\tGood kill.", "kill_2.wav\tEnemy down!", "skill_2.wav\tOther" });
            Assert.Equal("Good kill.", f.Words(@"z (by Someone)\kill_1.wav"));
            Assert.Equal("Good kill.", f.Words("_1.wav"));
            Assert.Null(f.Words("_2.wav")); // could be either
            Assert.Null(f.Words(@"pack\"));
        }

        [Fact]
        public void Words_LastEntryCounts()
        {
            Assert.Equal("Second", CaptionFile.Parse(new[] { "a.wav\tFirst", "a.wav\tSecond" }).Words("a.wav"));
        }
    }
}

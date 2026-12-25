using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class RecentPicksTests
    {
        private readonly RecentPicks<string> picks = new RecentPicks<string>();
        private int made;

        private string Get(string key, float now, bool valid = true) => picks.Get(key, now, () => "choice " + ++made, _ => valid);

        [Fact]
        public void AskingAgainSoon_GivesTheSameChoice()
        {
            Assert.Equal("choice 1", Get("a", 100f));
            Assert.Equal("choice 1", Get("a", 100f + RecentPicks<string>.Seconds));
        }

        [Fact]
        public void AskingMuchLater_ChoosesAgain()
        {
            Get("a", 100f);
            Assert.Equal("choice 2", Get("a", 100.5f + RecentPicks<string>.Seconds));
        }

        [Fact]
        public void EachKeyHasItsOwnChoice()
        {
            Get("a", 100f);
            Assert.Equal("choice 2", Get("b", 100f));
            Assert.Equal("choice 1", Get("a", 101f));
        }

        [Fact]
        public void AChoiceNoLongerValid_IsMadeAgain()
        {
            Get("a", 100f);
            Assert.Equal("choice 2", Get("a", 101f, valid: false));
        }
    }
}

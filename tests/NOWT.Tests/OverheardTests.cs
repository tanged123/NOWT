using Xunit;

namespace NOWT.Tests
{
    public class OverheardTests
    {
        [Theory]
        [InlineData("intro", "You've made the evening news twice.")]
        [InlineData("introGrudge", "New wingmen, same grudge. The target, you're mine.")]
        [InlineData("playerReacquired", "Ah, there you are.")]
        [InlineData("overshoot", "You came too fast.")]
        [InlineData("awacs", "Ochre Team is inbound. Watch your six.")]
        public void WordsForTheHuntedPilot(string occasion, string line) => Assert.True(Overheard.ToThePilot(occasion, line));

        [Theory]
        [InlineData("intro", "Quiet, all of you.", true)] // said to the flight, but nothing tells it apart
        [InlineData("cover", "On your six, I've got them.", false)]
        [InlineData("splitThreat", "Someone's on your tail!", false)]
        [InlineData("memberSaved", "Clear again. Thank you.", false)]
        [InlineData("splash", "One less. Keep moving.", false)]
        [InlineData("evade", "Too young to die.", false)] // "you" only as a whole word
        [InlineData(null, "I can see you too. Back up a little.", false)]
        [InlineData("intro", null, false)]
        public void WordsAmongTheAces(string occasion, string line, bool left) => Assert.Equal(left, Overheard.ToThePilot(occasion, line));
    }
}

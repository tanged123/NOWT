using Xunit;

namespace NOWT.Tests
{
    public class WsoPackNamesTests
    {
        [Fact]
        public void Short_DropsTheMakerAndTheFolders()
        {
            Assert.Equal(new[] { "AWACS Sky Eye", "Prez", "Galaxy2", "Mine", "Default" },
                WsoPackNames.Short(new[] { "AWACS Sky Eye (by Littlesneez)", @"audio\Prez (by Nikkorap)", "audio/Galaxy2 (by Nikkorap)", "Mine", "." }));
        }

        [Fact]
        public void Short_KeepsFullNamesThatWouldClash()
        {
            Assert.Equal(new[] { "Prez (by A)", "prez (by B)", "Pixy" }, WsoPackNames.Short(new[] { "Prez (by A)", "prez (by B)", "Pixy (by A)" }));
        }

        [Theory]
        [InlineData("Prez (by Nikkorap)", "Nikkorap")]
        [InlineData("KlawShout (Klawifiantix) MP3", "Klawifiantix")]
        [InlineData("Mine", null)]
        [InlineData("Odd ()", null)]
        [InlineData("Odd (by", null)]
        public void Maker_IsInTheBrackets(string pack, string expected)
        {
            Assert.Equal(expected, WsoPackNames.Maker(pack));
        }

        [Fact]
        public void Samples_PreferAFlightsFirstWords()
        {
            Assert.Equal(new[] { "p/spawn_1.wav", "p/Spawn (2).wav" }, WsoPackNames.Samples(new[] { "p/kill_1.wav", "p/spawn_1.wav", "p/Spawn (2).wav" }));
            Assert.Equal(new[] { "spawn/kill_1.wav" }, WsoPackNames.Samples(new[] { "spawn/bomb_1.wav", "spawn/kill_1.wav" })); // the file's name, not its folder's
            Assert.Equal(new[] { "bomb_1.wav" }, WsoPackNames.Samples(new[] { "bomb_1.wav" }));
        }
    }
}

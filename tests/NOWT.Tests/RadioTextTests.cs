using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class RadioTextTests
    {
        [Theory]
        [InlineData("Larix Tower", "TWR", false, "LARIX TOWER")]
        [InlineData("Arrow 2-1", "TAC", true, "ARROW 2-1 [TAC]")]
        [InlineData("You / Falcon 1-1", "CMD", false, "YOU")]
        [InlineData("Radio", "", true, "RADIO")] // no channel of its own
        [InlineData(" ", "CMD", false, "RADIO")]
        [InlineData(null, null, false, "RADIO")]
        public void Speaker_NamesWhoAndWhere(string speaker, string net, bool monitored, string expected)
        {
            Assert.Equal(expected, RadioText.Speaker(speaker, net, monitored));
        }

        [Theory]
        [InlineData(1, "CMD")]
        [InlineData(4, "TWR")]
        [InlineData(0, "")]
        [InlineData(9, "")]
        public void Net_ShortNames(int net, string expected) => Assert.Equal(expected, RadioText.Net(net));

        [Fact]
        public void Controller_OnlyRenamesAwacs()
        {
            Assert.Equal("CENTRAL COMMAND", RadioText.Controller("AWACS"));
            Assert.Equal("CENTRAL COMMAND", RadioText.Controller(" Awacs"));
            Assert.Equal("MISTER X", RadioText.Controller("MISTER X"));
            Assert.Null(RadioText.Controller(null));
        }

        [Theory]
        [InlineData(false, true, false, true, null, null)]
        [InlineData(false, false, true, false, "error", null)] // voice off: its parts don't matter
        [InlineData(true, false, false, true, null, "NO VOICE RECORDINGS FOUND")]
        [InlineData(false, true, true, false, null, "SPEECH RECOGNITION OFFLINE")]
        [InlineData(false, true, false, false, null, "NO MICROPHONE FOUND")]
        [InlineData(false, true, false, true, "Recognition failed.", "SPEECH RECOGNITION FAILED")]
        public void Problem_SaysWhatIsWrong(bool noRecordings, bool voice, bool speechDown, bool mic, string error, string expected)
        {
            Assert.Equal(expected, RadioText.Problem(noRecordings, voice, speechDown, mic, error));
        }

        [Theory]
        [InlineData(false, 0.4f, false, false, 1f)] // the controller talks to you: never background
        [InlineData(true, 0.4f, false, false, 0.4f)]
        [InlineData(false, 0.4f, false, true, RadioText.UnderWso)]
        [InlineData(true, 0.5f, false, true, 0.5f * RadioText.UnderWso)]
        [InlineData(false, 0.4f, true, false, RadioText.UnderAces)]
        [InlineData(true, 0.5f, true, true, 0.5f * RadioText.UnderAces)] // aces come first
        [InlineData(true, 0f, false, false, 0f)]
        [InlineData(true, 3f, false, false, 1f)] // out of range in the cfg file
        [InlineData(true, -1f, false, false, 0f)]
        public void Share_ChatterIsBackground(bool chatter, float volume, bool ace, bool wso, float expected)
        {
            Assert.Equal(expected, RadioText.Share(chatter, volume, ace, wso), 4);
        }

        [Theory]
        [InlineData("CMD SEL", "CMD")]
        [InlineData("TWR OFF", "TWR")]
        [InlineData("AIR", "AIR")]
        [InlineData(null, "")]
        public void Channel_LeavesOutTheState(string chip, string expected) => Assert.Equal(expected, RadioText.Channel(chip));

        [Fact]
        public void ReadingTime_GrowsWithTheLine()
        {
            Assert.Equal(3f, RadioText.ReadingTime(null), 4);
            Assert.True(RadioText.ReadingTime("FOX TWO.") < RadioText.ReadingTime("GOOD SEPARATION! BOMBS AWAY!"));
        }

        [Theory]
        [InlineData("Viper three-one. Heavy damage!", "Viper three-one—", true)]
        [InlineData("Ejecting! Ejecting!", "—", true)] // cut before the first word
        [InlineData("Viper three-one. Heavy damage!", "Ejecting! Ejecting!", false)]
        [InlineData("Viper three-one. Heavy damage!", "Hawg four-one—", false)]
        [InlineData(null, "—", false)]
        public void CutShort_KnowsTheSameCall(string whole, string now, bool same) => Assert.Equal(same, RadioText.CutShort(whole, now));
    }
}

using Xunit;

namespace NOWT.Tests
{
    public class CommsTextTests
    {
        private const string Open = "<color=#FF4A3D><noparse>>></noparse></color> ";
        private const string Close = " <color=#FF4A3D><noparse><<</noparse></color>";

        [Fact]
        public void FriendlyLine_SplitsSpeakerAndText()
        {
            Assert.True(CommsText.TryParse("AWACS: Stormgate Company is back, and they're out for blood.", out string s, out string t, out bool enemy));
            Assert.Equal("AWACS", s);
            Assert.Equal("Stormgate Company is back, and they're out for blood.", t);
            Assert.False(enemy);
        }

        [Fact]
        public void EnemyLine_DropsChevronsAndIsEnemy()
        {
            Assert.True(CommsText.TryParse(Open + "Stormgate 4: This one's for Stormgate 3. No mercy." + Close, out string s, out string t, out bool enemy));
            Assert.Equal("Stormgate 4", s);
            Assert.Equal("This one's for Stormgate 3. No mercy.", t);
            Assert.True(enemy);
        }

        [Fact]
        public void ColonLaterInTheText_StaysInTheText()
        {
            Assert.True(CommsText.TryParse("AWACS: Bogeys at 12: watch it", out string s, out string t, out _));
            Assert.Equal("AWACS", s);
            Assert.Equal("Bogeys at 12: watch it", t);
        }

        [Fact]
        public void NoSpeaker_GivesWholeLineAsText()
        {
            Assert.True(CommsText.TryParse("Radio check", out string s, out string t, out bool enemy));
            Assert.Equal("", s);
            Assert.Equal("Radio check", t);
            Assert.False(enemy);
        }

        [Fact]
        public void TooLongBeforeColon_IsNotASpeaker()
        {
            string line = new string('x', CommsText.MaxSpeaker + 1) + ": text";
            Assert.True(CommsText.TryParse(line, out string s, out string t, out _));
            Assert.Equal("", s);
            Assert.Equal(line, t);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("<color=#FFFFFF></color>")]
        public void Empty_IsRejected(string raw) => Assert.False(CommsText.TryParse(raw, out _, out _, out _));

        [Fact]
        public void Life_GrowsWithLengthAndIsCapped()
        {
            Assert.Equal(CommsText.BaseLife, CommsText.Life(""), 3);
            Assert.True(CommsText.Life("a longer line of radio chatter") > CommsText.Life("short"));
            Assert.Equal(CommsText.MaxLife, CommsText.Life(new string('a', 1000)), 3);
        }
    }
}

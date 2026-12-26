using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class HoverJetsTests
    {
        [Theory]
        [InlineData("PWMK1", true, true)]
        [InlineData("PWMK1", false, false)] // skids in: an ordinary jet
        [InlineData("SmallFighter1", true, false)] // the game's own hover says so itself
        [InlineData(null, true, false)]
        public void OnlyWithTheGearOut(string key, bool gearDeployed, bool drives)
            => Assert.Equal(drives, HoverJets.Drives(key, gearDeployed));
    }
}

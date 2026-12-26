using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class HelicopterKeysTests
    {
        [Theory]
        [InlineData("ka50_blackshark", true)]
        [InlineData("BlueThunder", false)] // has the game's helicopter controls, so it needs no entry
        [InlineData("", false)]
        [InlineData(null, false)]
        public void OnlyHelicoptersWithTheirOwnPhysicsAreListed(string key, bool listed)
            => Assert.Equal(listed, HelicopterKeys.HasOwnPhysics(key));
    }
}

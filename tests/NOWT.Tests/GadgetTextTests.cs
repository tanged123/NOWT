using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class GadgetTextTests
    {
        [Theory]
        [InlineData("ShortTakeoff", "SHORT T/O")] // Vortex
        [InlineData("Takeoff", "SHORT T/O")]      // Vagrant, Medusa
        [InlineData("Hover", "HOVER")]
        [InlineData("True", "AUTO")]              // Tarantula's auto tilt is a bool
        [InlineData("False", "MANUAL")]
        [InlineData("Cruise", "CRUISE")]          // a mod's own mode
        [InlineData("", "")]
        [InlineData(null, "")]
        public void Mode_UsesTheHudsWords(string game, string hud) => Assert.Equal(hud, GadgetText.Mode(game));

        [Theory]
        [InlineData(37.6f, "38°")]
        [InlineData(-0.3f, "0°")]
        [InlineData(-20f, "-20°")]
        public void Degrees_AreWhole(float angle, string text) => Assert.Equal(text, GadgetText.Degrees(angle));

        [Theory]
        [InlineData(0.5f, 0f)]
        [InlineData(0.52f, 0f)] // inside the dead zone
        [InlineData(1f, 1f)]
        [InlineData(0f, -1f)]
        [InlineData(0.765f, 0.5f)]
        [InlineData(0.235f, -0.5f)]
        public void Pusher_RestsInTheMiddle(float axis, float setting) =>
            Assert.Equal(setting, GadgetText.AxisSetting(axis, 0.5f, 0.03f), 3);

        [Theory]
        [InlineData(0f, 0f)]
        [InlineData(0.02f, 0f)]
        [InlineData(1f, 1f)]
        public void AxisRestingAtTheBottom_NeverGoesNegative(float axis, float setting) =>
            Assert.Equal(setting, GadgetText.AxisSetting(axis, 0f, 0.03f), 3);

        [Theory]
        [InlineData(0.8f, "+80%")]
        [InlineData(-0.4f, "-40%")]
        [InlineData(0f, "0%")]
        [InlineData(-0.001f, "0%")]
        public void Percent_IsSigned(float setting, string text) => Assert.Equal(text, GadgetText.Percent(setting));

        [Fact]
        public void AxisLabel_ReplacesTheGenericOne()
        {
            Assert.Equal("PUSHER", GadgetText.AxisLabel("THROTTLE", pusher: true));
            Assert.Equal("AUX THRUST", GadgetText.AxisLabel("THROTTLE", pusher: false));
            Assert.Equal("AUX THRUST", GadgetText.AxisLabel(null, pusher: false));
            Assert.Equal("ANTI-GRAV", GadgetText.AxisLabel("Anti-Grav ", pusher: false));
        }
    }
}

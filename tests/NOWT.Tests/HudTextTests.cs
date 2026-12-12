using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class HudTextTests
    {
        [Theory]
        [InlineData("508 km/h", "508", "km/h")]
        [InlineData("1,204ft", "1,204", "ft")]
        [InlineData("-12.5 m/s", "-12.5", "m/s")]
        [InlineData("  159 m ", "159", "m")]
        [InlineData("42", "42", "")]
        public void SplitReading_SeparatesNumberAndUnit(string reading, string number, string unit)
        {
            Assert.Equal((number, unit), HudText.SplitReading(reading));
        }

        [Theory]
        [InlineData("-", "-")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void SplitReading_KeepsNonNumbersWhole(string reading, string number)
        {
            Assert.Equal((number, ""), HudText.SplitReading(reading));
        }

        [Theory]
        [InlineData(1f, 0)]
        [InlineData(7.1f, 1)]
        [InlineData(9.1f, 2)]
        [InlineData(-3.1f, 2)]
        public void GLevel_Thresholds(float g, int level) => Assert.Equal(level, HudText.GLevel(g));

        [Theory]
        [InlineData(5f, 0)]
        [InlineData(14.5f, 1)]
        [InlineData(29f, 2)]
        public void AoaLevel_Thresholds(float aoa, int level) => Assert.Equal(level, HudText.AoaLevel(aoa));

        [Theory]
        [InlineData(0.93f, 0)]
        [InlineData(0.29f, 1)]
        [InlineData(0.10f, 2)]
        public void FuelLevel_Thresholds(float fuel, int level) => Assert.Equal(level, HudText.FuelLevel(fuel));

        [Theory]
        [InlineData(137816742.0, "$137,816,742")]
        [InlineData(-415000.0, "-$415,000")]
        [InlineData(0.4, "$0")]
        [InlineData(-0.4, "$0")]
        public void Money_FormatsWholeDollars(double dollars, string text) => Assert.Equal(text, HudText.Money(dollars));

        [Theory]
        [InlineData("Rearmed 100% complete - cost: $415.0k by SpaceRice", 0.5f, true)]
        [InlineData("Rearmed 100% complete - cost: $415.0k by SpaceRice", -1.9f, true)]
        [InlineData("Rearmed 100% complete - cost: $415.0k by SpaceRice", 3f, false)]
        [InlineData("Stability Assist Enabled", 0f, false)]
        [InlineData("", 0f, false)]
        public void IsReceipt_NeedsMoneyAndTiming(string line, float apart, bool expected) =>
            Assert.Equal(expected, HudText.IsReceipt(line, apart));

        [Fact]
        public void WithBalance_AppendsConfirmedBalance()
        {
            Assert.Equal("Rearmed - cost: $415.0k   Balance $137,816,742",
                HudText.WithBalance("Rearmed - cost: $415.0k ", 137816742.0));
        }
    }
}

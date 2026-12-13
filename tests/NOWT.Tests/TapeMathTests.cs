using Xunit;

namespace NOWT.Tests
{
    public class TapeMathTests
    {
        private readonly TapeMath.Tick[] buf = new TapeMath.Tick[64];

        [Fact]
        public void OnATick_ItSitsAtTheCentre()
        {
            int n = TapeMath.Ticks(100f, 10f, 5, 24f, 120f, buf);
            Assert.Equal(11, n); // 50..150
            Assert.Equal(50f, buf[0].Value);
            Assert.Equal(-120f, buf[0].Offset, 3);
            Assert.Equal(100f, buf[5].Value);
            Assert.Equal(0f, buf[5].Offset, 3);
            Assert.True(buf[5].Major);
            Assert.False(buf[6].Major);
        }

        [Fact]
        public void BetweenTicks_TheyScrollByTheFraction()
        {
            TapeMath.Ticks(105f, 10f, 5, 24f, 120f, buf);
            Assert.Equal(60f, buf[0].Value);
            Assert.Equal(-108f, buf[0].Offset, 3); // (60 - 105) / 10 * 24
        }

        [Fact]
        public void Floor_DropsTicksBelowIt()
        {
            int n = TapeMath.Ticks(20f, 10f, 5, 24f, 120f, buf, floor: 0f);
            Assert.Equal(0f, buf[0].Value);
            Assert.Equal(8, n); // 0..70
        }

        [Fact]
        public void Buffer_Caps_TheCount()
        {
            var small = new TapeMath.Tick[3];
            Assert.Equal(3, TapeMath.Ticks(100f, 10f, 5, 24f, 120f, small));
        }

        [Fact]
        public void BadStep_GivesNone() => Assert.Equal(0, TapeMath.Ticks(100f, 0f, 5, 24f, 120f, buf));

        [Theory]
        [InlineData(0f, 1f, 0f)]
        [InlineData(1f, 0f, 90f)]
        [InlineData(0f, -1f, 180f)]
        [InlineData(-1f, 0f, 270f)]
        public void Heading_IsCompassDegrees(float east, float north, float want) =>
            Assert.Equal(want, TapeMath.Heading(east, north), 3);

        [Theory]
        [InlineData(-10f, 350f)]
        [InlineData(370f, 10f)]
        [InlineData(360f, 0f)]
        public void Wrap360_Wraps(float deg, float want) => Assert.Equal(want, TapeMath.Wrap360(deg), 3);

        [Theory]
        [InlineData("km/h", false, 10f)]
        [InlineData("m", true, 50f)]
        [InlineData("ft", true, 100f)]
        public void StepFor_FitsTheUnit(string unit, bool alt, float want) => Assert.Equal(want, TapeMath.StepFor(unit, alt));

        [Theory]
        [InlineData("1,204", 1204f)]
        [InlineData("508", 508f)]
        [InlineData("-12", -12f)]
        public void TryNumber_ReadsGameNumbers(string s, float want)
        {
            Assert.True(TapeMath.TryNumber(s, out float v));
            Assert.Equal(want, v, 3);
        }

        [Fact]
        public void TryNumber_RejectsText() => Assert.False(TapeMath.TryNumber("-", out _));
    }
}

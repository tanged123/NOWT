using Xunit;

namespace NOWT.Tests
{
    public class WatchShapeTests
    {
        private static readonly float[] Flight = { 152f, 152f, 120f };

        [Fact]
        public void A_pilot_gets_a_narrower_band_than_a_jet_and_no_place_for_a_picture()
        {
            WatchShape pilot = WatchShape.Of(false, new[] { 152f, 152f }, false, false, false, 150f, 400f);
            WatchShape jet = WatchShape.Of(true, Flight, true, true, true, 300f, 700f);
            Assert.Equal(WatchShape.Pad, pilot.X0);
            Assert.Equal(pilot.X0 + 400f + WatchShape.Pad, pilot.W); // the keys need the most room
            Assert.True(pilot.W < jet.W / 2f);
            Assert.True(jet.W < 1500f);
        }

        [Fact]
        public void The_columns_follow_each_other()
        {
            WatchShape s = WatchShape.Of(true, Flight, true, true, true, 0f, 0f);
            Assert.True(s.X0 >= WatchShape.RingX + WatchShape.Ring);
            Assert.Equal(s.SingleX(0) + 152f + WatchShape.Gap, s.SingleX(1));
            Assert.Equal(s.SingleX(2) + 120f + WatchShape.Gap, s.PairX);
            Assert.Equal(s.PairX + WatchShape.PairW + WatchShape.Gap, s.AimX);
            Assert.Equal(WatchShape.AimW, s.AimWidth);
            Assert.Equal(s.AimX + s.AimWidth, s.HeadEnd);
            Assert.Equal(s.HeadEnd + WatchShape.Gap, s.GunX);
            Assert.Equal(s.GunX + WatchShape.GunW + WatchShape.Pad, s.W);
        }

        [Fact]
        public void A_long_name_widens_the_target_but_not_without_end()
        {
            WatchShape s = WatchShape.Of(true, new[] { 152f }, false, true, false, 800f, 0f);
            Assert.Equal(800f, s.HeadEnd - s.X0);
            Assert.Equal(s.HeadEnd, s.AimX + s.AimWidth);
            Assert.Equal(WatchShape.HeadMax, WatchShape.Of(true, new[] { 152f }, false, true, true, 5000f, 0f).HeadEnd - s.X0);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void The_keys_always_fit(bool guns)
        {
            WatchShape s = WatchShape.Of(true, new[] { 152f }, false, true, guns, 0f, 1100f);
            Assert.True(s.W - WatchShape.Pad - s.X0 >= 1100f);
        }

        [Fact]
        public void Nothing_lies_over_the_keys()
        {
            Assert.True(WatchShape.RowB + 52f <= WatchShape.HintY);
            Assert.True(WatchShape.GunY + 6 * 26f <= WatchShape.HintY);
            Assert.True(WatchShape.WhoY + WatchShape.WhoH <= WatchShape.RowA);
        }
    }
}

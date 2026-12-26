using NOWT.Tweaks;
using Xunit;

namespace NOWT.Tests
{
    public class DefensiveTargetMathTests
    {
        // ---- Pick ----------------------------------------------------------------------------------

        [Fact]
        public void NoMissiles_PicksNothing()
        {
            Assert.Equal(-1, DefensiveTargetMath.Pick(new float[0], new bool[0]));
        }

        [Fact]
        public void NoneEngaged_PicksTheNearest()
        {
            Assert.Equal(1, DefensiveTargetMath.Pick(new[] { 3000f, 1200f, 2500f }, new[] { false, false, false }));
        }

        [Fact]
        public void NearestEngaged_PicksTheNextNearest()
        {
            Assert.Equal(2, DefensiveTargetMath.Pick(new[] { 3000f, 1200f, 2500f }, new[] { false, true, false }));
        }

        [Fact]
        public void TwoNearestEngaged_WalksOutToTheThird()
        {
            Assert.Equal(0, DefensiveTargetMath.Pick(new[] { 3000f, 1200f, 2500f }, new[] { false, true, true }));
        }

        [Fact]
        public void AllEngaged_PicksTheNearestAgain()
        {
            Assert.Equal(1, DefensiveTargetMath.Pick(new[] { 3000f, 1200f, 2500f }, new[] { true, true, true }));
        }

        [Fact]
        public void EqualDistances_FirstInListWins()
        {
            Assert.Equal(0, DefensiveTargetMath.Pick(new[] { 800f, 800f }, new[] { false, false }));
        }

        // ---- Counter weapon ------------------------------------------------------------------------

        private static DefensiveTargetMath.CounterOption Ir(float range = 6000f, float am = 0.3f, int ammo = 2) =>
            new DefensiveTargetMath.CounterOption { AirMissile = true, Infrared = true, AntiAir = 1f, AntiMissile = am, MaxRange = range, Ammo = ammo };

        private static DefensiveTargetMath.CounterOption Radar(float range, float am, int ammo = 2) =>
            new DefensiveTargetMath.CounterOption { AirMissile = true, AntiAir = 1f, AntiMissile = am, MaxRange = range, Ammo = ammo };

        private static readonly DefensiveTargetMath.CounterOption Gun = default;
        private static readonly DefensiveTargetMath.CounterOption Agm =
            new DefensiveTargetMath.CounterOption { AirMissile = false, Infrared = true, MaxRange = 8000f, Ammo = 4 };

        [Fact]
        public void Counter_PrefersShortRangeHeatSeeker()
        {
            var stations = new[] { Gun, Radar(40000f, 0.5f), Ir(), Agm };
            Assert.Equal(2, DefensiveTargetMath.PickCounterWeapon(stations, 0));
        }

        [Fact]
        public void Counter_HeatSeekerBeatsShortRadarEvenWithLowerRating()
        {
            var stations = new[] { Radar(10000f, 0.9f), Ir(am: 0.1f) };
            Assert.Equal(1, DefensiveTargetMath.PickCounterWeapon(stations, 0));
        }

        [Fact]
        public void Counter_HeatSeekerWithNoMissileRatingStillCounts()
        {
            var stations = new[] { Gun, Ir(am: 0f) };
            Assert.Equal(1, DefensiveTargetMath.PickCounterWeapon(stations, 0));
        }

        [Fact]
        public void Counter_ShortRadarRatedAgainstMissilesWhenNoHeatSeeker()
        {
            var stations = new[] { Gun, Radar(40000f, 0.8f), Radar(12000f, 0.4f) };
            Assert.Equal(2, DefensiveTargetMath.PickCounterWeapon(stations, 0));
        }

        [Fact]
        public void Counter_ShortRadarNotRatedAgainstMissiles_DoesNotCount()
        {
            var stations = new[] { Gun, Radar(12000f, 0f) };
            Assert.Equal(0, DefensiveTargetMath.PickCounterWeapon(stations, 0));
        }

        [Fact]
        public void Counter_SkipsEmptyStations()
        {
            var stations = new[] { Gun, Ir(ammo: 0), Ir(range: 8000f) };
            Assert.Equal(2, DefensiveTargetMath.PickCounterWeapon(stations, 0));
        }

        [Fact]
        public void Counter_NothingSuitable_KeepsCurrent()
        {
            var stations = new[] { Gun, Radar(40000f, 0.9f), Agm, Ir(ammo: 0) };
            Assert.Equal(2, DefensiveTargetMath.PickCounterWeapon(stations, 2));
        }

        [Fact]
        public void Counter_CurrentAsGoodAsBest_IsKept()
        {
            var stations = new[] { Ir(), Ir() };
            Assert.Equal(1, DefensiveTargetMath.PickCounterWeapon(stations, 1));
        }

        [Fact]
        public void Counter_HigherMissileRatingWins_ThenShorterRange()
        {
            Assert.Equal(1, DefensiveTargetMath.PickCounterWeapon(new[] { Ir(am: 0.2f), Ir(am: 0.6f) }, -1));
            Assert.Equal(1, DefensiveTargetMath.PickCounterWeapon(new[] { Ir(range: 9000f), Ir(range: 5000f) }, -1));
        }

        // ---- DoubleTap -----------------------------------------------------------------------------

        [Fact]
        public void TwoQuickPresses_AreADoubleTap()
        {
            var tap = new DefensiveTargetMath.DoubleTap();
            Assert.False(tap.Press(10f, 0.3f));
            Assert.True(tap.Press(10.2f, 0.3f));
        }

        [Fact]
        public void SlowPresses_AreSingles()
        {
            var tap = new DefensiveTargetMath.DoubleTap();
            Assert.False(tap.Press(10f, 0.3f));
            Assert.False(tap.Press(10.5f, 0.3f));
            Assert.True(tap.Press(10.7f, 0.3f)); // the slow second press starts a new pair
        }

        [Fact]
        public void TripleTap_IsOneDoubleTap()
        {
            var tap = new DefensiveTargetMath.DoubleTap();
            Assert.False(tap.Press(10f, 0.3f));
            Assert.True(tap.Press(10.1f, 0.3f));
            Assert.False(tap.Press(10.2f, 0.3f));
        }

        [Fact]
        public void Reset_ForgetsTheFirstPress()
        {
            var tap = new DefensiveTargetMath.DoubleTap();
            Assert.False(tap.Press(10f, 0.3f));
            tap.Reset();
            Assert.False(tap.Press(10.1f, 0.3f));
        }
    }
}

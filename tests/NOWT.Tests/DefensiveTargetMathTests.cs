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

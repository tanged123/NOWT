using System.Collections.Generic;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class PylonCopyTests
    {
        private sealed class Mount
        {
            public string weapon;
            public int rounds;
        }

        private static Mount M(string weapon, int rounds) => new Mount { weapon = weapon, rounds = rounds };

        private static int Best(Mount dragged, params Mount[] options) =>
            PylonCopy.Best(dragged, (IReadOnlyList<Mount>)options, (a, b) => a.weapon == b.weapon, m => m.rounds);

        [Fact]
        public void TheSameMountWins_EvenAfterANearOne()
        {
            Mount x2 = M("AGM", 2);
            Assert.Equal(2, Best(x2, null, M("AGM", 2), x2));
        }

        [Fact]
        public void OtherwiseTheNearestNumberOfTheSameWeapon()
        {
            Assert.Equal(3, Best(M("AGM", 4), null, M("AGM", 1), M("BOMB", 4), M("AGM", 3), M("AGM", 8)));
        }

        [Fact]
        public void AsNear_TakesTheSmaller()
        {
            Assert.Equal(1, Best(M("AGM", 4), M("AGM", 6), M("AGM", 2)));
            Assert.Equal(0, Best(M("AGM", 4), M("AGM", 2), M("AGM", 6)));
        }

        [Fact]
        public void NothingThatFits_IsNoCopy()
        {
            Assert.Equal(-1, Best(M("AGM", 1), null, M("BOMB", 1)));
            Assert.Equal(-1, Best(null, null, M("BOMB", 1)));
        }
    }
}

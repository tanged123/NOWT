using System.Collections.Generic;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class GlyphMathTests
    {
        private static void At(FlatMap m, float x, float y, float wantX, float wantY)
        {
            Assert.Equal(wantX, m.X(x, y), 3);
            Assert.Equal(wantY, m.Y(x, y), 3);
        }

        [Fact]
        public void Turn_ByNothing_LeavesThePartAlone() => At(GlyphMath.Turn(1, 2, 3, 0f, 5, 6), 7, 8, 7, 8);

        [Fact]
        public void Turn_AboutNoAxis_LeavesThePartAlone() => At(GlyphMath.Turn(0, 0, 0, 40f, 5, 6), 7, 8, 7, 8);

        [Fact]
        public void Turn_SweepsTheLeftWingBack_AboutADownwardAxis()
        {
            // The Alkyon's left hinge points down; its wing tip ends up behind the hinge.
            FlatMap m = GlyphMath.Turn(0, -1, 0, 90f, -40, 0);
            At(m, -40, 0, -40, 0);
            At(m, -100, 0, -40, -60);
        }

        [Fact]
        public void Turn_FoldsTheLeftTipForward_AboutAnUpwardAxis() => // the X-02S
            At(GlyphMath.Turn(0, 1, 0, 90f, -100, -80), -180, -80, -100, 0);

        [Fact]
        public void Turn_KeepsLengths_AboutAnUprightAxis()
        {
            FlatMap m = GlyphMath.Turn(0, 1, 0, 33f, 0, 0);
            Assert.Equal(1f, m.A * m.D - m.B * m.C, 4);
        }

        [Fact]
        public void Turn_ForeshortensATiltingRotor_ButNeverToNothing()
        {
            At(GlyphMath.Turn(1, 0, 0, -60f, 0, 10), 50, 30, 50, 10 + 20 * 0.5557f); // half, and a little thickness
            At(GlyphMath.Turn(1, 0, 0, -90f, 0, 10), 50, 30, 50, 10 + 20 * 0.28f);
        }

        [Fact]
        public void Turn_ForeshortensAFoldingTip_TowardsItsHinge()
        {
            FlatMap m = GlyphMath.Turn(0, 0, 1, 90f, 30, 0);
            At(m, 40, 7, 32.8f, 7);
        }

        [Theory]
        [InlineData(0, -1, 0, "SWEEP")]
        [InlineData(0.1f, 0.9f, -0.2f, "SWEEP")]
        [InlineData(1, 0, 0, "TILT")]
        [InlineData(0, 0.1f, -1, "FOLD")]
        public void MotionName_FollowsTheAxis(float x, float y, float z, string name) =>
            Assert.Equal(name, GlyphMath.MotionName(x, y, z));

        [Fact]
        public void Fit_FindsScaleAndOffset_DespiteAStrayPart()
        {
            var pairs = new List<GlyphMath.Pair>();
            foreach ((float x, float z) in new[] { (0f, 9f), (0f, 3f), (-2f, 0f), (2f, 0f), (-4f, -3f), (4f, -3f), (0f, -8f) })
                pairs.Add(new GlyphMath.Pair(x, z, 7f * x - 135f, 7f * z - 5f)); // measured from the right edge, as in the game
            pairs.Add(new GlyphMath.Pair(0f, 0f, -95f, 40f)); // drawn elsewhere
            Assert.True(GlyphMath.Fit(pairs, out float scale, out float offsetU, out float offsetV, out float error));
            Assert.Equal(7f, scale, 2);
            Assert.Equal(-135f, offsetU, 2);
            Assert.Equal(-5f, offsetV, 2);
            Assert.True(error < 0.1f);
        }

        [Fact]
        public void Unusable_SaysWhatIsWrong()
        {
            var pairs = new List<GlyphMath.Pair> { new GlyphMath.Pair(0, 0, 0, 0) };
            Assert.Equal("only 1 of its fixed parts have a picture", GlyphMath.Unusable(pairs));
            // Full-size pictures stacked on each other, placed by their frames: every part seems to be in the middle.
            for (int i = 1; i < 6; i++) pairs.Add(new GlyphMath.Pair(i, -i, 0, 0));
            Assert.Equal("its part pictures are all in one place", GlyphMath.Unusable(pairs));
            pairs.Add(new GlyphMath.Pair(2, 3, 20, 30));
            Assert.Null(GlyphMath.Unusable(pairs));

            pairs.Clear();
            for (int i = 0; i < 6; i++) pairs.Add(new GlyphMath.Pair(0, 0, i, i));
            Assert.Equal("its parts are all in one place", GlyphMath.Unusable(pairs));
        }

        [Fact]
        public void Middle_IsOfWhatIsPainted_NotOfTheFrame()
        {
            var painted = new bool[10 * 8];
            Assert.False(GlyphMath.Middle(painted, 10, 8, out _, out _));
            painted[1 * 10 + 6] = painted[2 * 10 + 9] = true; // x 6..9, y 1..2
            Assert.True(GlyphMath.Middle(painted, 10, 8, out float x, out float y));
            Assert.Equal(0.8f, x, 4);
            Assert.Equal(0.25f, y, 4);
        }

        [Fact]
        public void Fit_GivesUp_WithTooLittleToGoOn()
        {
            var pairs = new List<GlyphMath.Pair> { new GlyphMath.Pair(0, 0, 0, 0), new GlyphMath.Pair(1, 1, 1, 1) };
            Assert.False(GlyphMath.Fit(pairs, out _, out _, out _, out _));
            for (int i = 0; i < 5; i++) pairs.Add(new GlyphMath.Pair(0, 0, i, i));
            pairs.RemoveRange(0, 2);
            Assert.False(GlyphMath.Fit(pairs, out _, out _, out _, out _)); // all in one place
        }

        [Fact]
        public void Grow_SpreadsEveryWay_AndStopsAtTheEdges()
        {
            var mask = new bool[5 * 4];
            mask[0] = true; // a corner
            bool[] grown = GlyphMath.Grow(mask, 5, 4, 1);
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 5; x++)
                    Assert.Equal(x <= 1 && y <= 1, grown[y * 5 + x]);
        }
    }
}

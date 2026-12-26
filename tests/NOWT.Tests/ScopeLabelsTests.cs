using System;
using System.Collections.Generic;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class ScopeLabelsTests
    {
        private const float Size = 282f;
        private static readonly List<ScreenRect> Nothing = new List<ScreenRect>();

        [Fact]
        public void Place_StartsRightOfTheDiamond()
        {
            Assert.True(ScopeLabels.Place(100f, 140f, 90f, Size, Nothing, out ScreenRect at));
            Assert.Equal(112f, at.Left);
            Assert.Equal(140f, (at.Top + at.Bottom) / 2f);
        }

        [Fact]
        public void Place_GoesLeftAtTheRightEdge()
        {
            Assert.True(ScopeLabels.Place(265f, 140f, 90f, Size, Nothing, out ScreenRect at));
            Assert.Equal(265f - ScopeLabels.Beside, at.Right);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(45)]
        [InlineData(90)]
        [InlineData(135)]
        [InlineData(180)]
        [InlineData(270)]
        public void Place_KeepsTheWholeNameInsideTheRim(int degrees)
        {
            float a = degrees * (float)Math.PI / 180f, r = Size / 2f;
            float x = r + (r - 12f) * (float)Math.Cos(a), y = r + (r - 12f) * (float)Math.Sin(a);
            var diamond = new List<ScreenRect> { new ScreenRect(x - 9f, x + 9f, y - 9f, y + 9f) };
            Assert.True(ScopeLabels.Place(x, y, 110f, Size, diamond, out ScreenRect at));
            foreach (float cx in new[] { at.Left, at.Right })
                foreach (float cy in new[] { at.Top, at.Bottom })
                    Assert.True(Math.Sqrt((cx - r) * (cx - r) + (cy - r) * (cy - r)) <= r);
        }

        [Fact]
        public void Place_GoesOverADiamondAtTheBottomEdge()
        {
            float x = Size / 2f, y = Size - 12f;
            var taken = new List<ScreenRect> { new ScreenRect(x - 9f, x + 9f, y - 9f, y + 9f) };
            Assert.True(ScopeLabels.Place(x, y, 140f, Size, taken, out ScreenRect at));
            Assert.Equal(x, (at.Left + at.Right) / 2f);
            Assert.True(at.Bottom <= y - 9f);
        }

        [Fact]
        public void Place_StaysClearOfWhatIsThere()
        {
            var taken = new List<ScreenRect> { new ScreenRect(91f, 109f, 131f, 149f), new ScreenRect(110f, 200f, 130f, 150f) };
            Assert.True(ScopeLabels.Place(100f, 140f, 80f, Size, taken, out ScreenRect at));
            foreach (ScreenRect t in taken) Assert.False(at.Touches(t, 0f));
        }

        [Fact]
        public void Place_LeavesTheNameOutWithoutRoom()
        {
            var taken = new List<ScreenRect> { new ScreenRect(0f, Size, 60f, 220f) };
            Assert.False(ScopeLabels.Place(140f, 140f, 80f, Size, taken, out _));
        }
    }
}

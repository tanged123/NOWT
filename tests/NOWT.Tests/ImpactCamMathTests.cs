using NOWT;
using Xunit;
using static NOWT.ImpactCamMath;

namespace NOWT.Tests
{
    public class ImpactCamMathTests
    {
        [Fact]
        public void TimeToTargetIsDistanceOverClosingSpeed()
        {
            Assert.Equal(2f, TimeToTarget(1600f, 800f), 4);
            Assert.Equal(0f, TimeToTarget(0f, 800f));
        }

        [Fact]
        public void TimeToTargetIsInfiniteWhenNotClosing()
        {
            Assert.True(float.IsPositiveInfinity(TimeToTarget(1000f, 0f)));
            Assert.True(float.IsPositiveInfinity(TimeToTarget(1000f, -50f)));
        }

        [Fact]
        public void TimeToGroundFromRestIsFreeFall()
        {
            // h = g t^2 / 2  ->  t = sqrt(2h/g)
            Assert.Equal(10f, TimeToGround(490.5f, 0f), 3);
        }

        [Fact]
        public void TimeToGroundCountsDescentAndClimb()
        {
            float falling = TimeToGround(1000f, -100f);
            float level = TimeToGround(1000f, 0f);
            float climbing = TimeToGround(1000f, 50f);
            Assert.True(falling < level && level < climbing);
            // Diving at 100 m/s from 1000 m: 1000 = 100 t + 4.905 t^2.
            Assert.Equal(1000f, 100f * falling + 4.905f * falling * falling, 1);
        }

        [Fact]
        public void TimeToGroundOnTheGroundIsZero() => Assert.Equal(0f, TimeToGround(0f, -50f));

        [Fact]
        public void OnePanelIsCentredAtFullSize()
        {
            Layout(1, 0, out float x, out float y, out float s);
            Assert.Equal(0f, x);
            Assert.Equal(0f, y);
            Assert.Equal(SoloScale, s);
        }

        [Fact]
        public void TwoPanelsSitSideBySide()
        {
            Layout(2, 0, out float x0, out float y0, out float s);
            Layout(2, 1, out float x1, out float y1, out _);
            Assert.Equal(SharedScale, s);
            Assert.Equal(-x0, x1, 4);
            Assert.Equal(PanelW * s + Gap, x1 - x0, 4);
            Assert.Equal(0f, y0);
            Assert.Equal(0f, y1);
        }

        [Fact]
        public void FourPanelsMakeATwoByTwoGrid()
        {
            float h = PanelH * SharedScale + Gap;
            Layout(4, 2, out float x2, out float y2, out _);
            Layout(4, 3, out float x3, out float y3, out _);
            Layout(4, 0, out float x0, out _, out _);
            Assert.Equal(x0, x2, 4);
            Assert.True(x3 > x2);
            Assert.Equal(-h, y2, 4);
            Assert.Equal(-h, y3, 4);
        }

        [Fact]
        public void ALonePanelOnTheLastRowIsCentred()
        {
            Layout(3, 2, out float x, out float y, out _);
            Assert.Equal(0f, x);
            Assert.True(y < 0f);
        }

        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        public void PanelsNeverCoverEachOther(int count)
        {
            for (int a = 0; a < count; a++)
            for (int b = a + 1; b < count; b++)
            {
                Layout(count, a, out float ax, out float ay, out float s);
                Layout(count, b, out float bx, out float by, out _);
                bool apart = System.Math.Abs(ax - bx) >= PanelW * s || System.Math.Abs(ay - by) >= PanelH * s;
                Assert.True(apart, $"{a} and {b} of {count}");
            }
        }

        [Theory]
        [InlineData(40f, -38f, true)]    // a torpedo under its parachute
        [InlineData(100f, -60f, true)]
        [InlineData(60f, -10f, false)]   // a slow drone in level flight
        [InlineData(240f, -200f, false)] // a bomb falling free
        [InlineData(0f, 0f, false)]
        public void OnlySlowSteepFallsAreDropping(float speed, float verticalSpeed, bool expected) =>
            Assert.Equal(expected, Dropping(speed, verticalSpeed));

        /// <summary>Where the given places of a layout are, as the panels' current positions.</summary>
        private static (float[] x, float[] y) At(int count, params int[] places)
        {
            var x = new float[places.Length];
            var y = new float[places.Length];
            for (int i = 0; i < places.Length; i++)
                if (places[i] < 0) x[i] = y[i] = float.NaN;
                else Layout(count, places[i], out x[i], out y[i], out _);
            return (x, y);
        }

        [Fact]
        public void NewPanelsTakePlacesInOrder()
        {
            var (x, y) = At(4, -1, -1, -1, -1);
            Assert.Equal(new[] { 0, 1, 2, 3 }, AssignPlaces(x, y));
        }

        [Fact]
        public void PanelsOnScreenKeepTheirPlacesWhenOneOpens()
        {
            // The new panel comes first in the list but the two on screen stay where they are.
            var (x, y) = At(2, -1, 0, 1);
            Assert.Equal(new[] { 2, 0, 1 }, AssignPlaces(x, y));
        }

        [Fact]
        public void OnlyTheNearestPanelFillsAGap()
        {
            // Four open, the top left one closes: top right stays, bottom left moves up, bottom right to the middle.
            var (x, y) = At(4, 1, 2, 3);
            Assert.Equal(new[] { 1, 0, 2 }, AssignPlaces(x, y));
        }

        [Fact]
        public void NoPanelsNeedNoPlaces() => Assert.Empty(AssignPlaces(new float[0], new float[0]));

        [Fact]
        public void PickPrefersFreeThenMissThenGunThenOldHit()
        {
            var ages = new float[4];
            Assert.Equal(2, PickSlot(new[] { SlotUse.Following, SlotUse.MissHold, SlotUse.Idle, SlotUse.Gun }, ages, 4));
            Assert.Equal(1, PickSlot(new[] { SlotUse.Following, SlotUse.MissHold, SlotUse.Gun, SlotUse.Following }, ages, 4));
            Assert.Equal(2, PickSlot(new[] { SlotUse.Following, SlotUse.HitHold, SlotUse.Gun, SlotUse.Following }, ages, 4));
            ages[1] = MinHitShow;
            Assert.Equal(1, PickSlot(new[] { SlotUse.Following, SlotUse.HitHold, SlotUse.Following, SlotUse.Following }, ages, 4));
        }

        [Fact]
        public void PickNeverTakesAWeaponInFlightOrAFreshHit()
        {
            var ages = new float[] { 0f, 0.5f, 0f, 0f };
            Assert.Equal(-1, PickSlot(new[] { SlotUse.Following, SlotUse.HitHold, SlotUse.Following, SlotUse.Following }, ages, 4));
        }

        [Fact]
        public void PickOnlyLooksAtTheAllowedPanels()
        {
            var ages = new float[4];
            Assert.Equal(-1, PickSlot(new[] { SlotUse.Following, SlotUse.Idle, SlotUse.Idle, SlotUse.Idle }, ages, 1));
            Assert.Equal(1, PickSlot(new[] { SlotUse.Following, SlotUse.Idle, SlotUse.Idle, SlotUse.Idle }, ages, 2));
        }
    }
}

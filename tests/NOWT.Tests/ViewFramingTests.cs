using System;
using Xunit;

namespace NOWT.Tests
{
    public class ViewFramingTests
    {
        private static readonly float TanV = (float)Math.Tan(25 * Math.PI / 180); // the hangar camera's 50 degrees

        // the hangar's canvas and its aircraft step, at 16:9 and on 3440x1440: right of the roster, above the information strip
        private const float H = 1815f, W169 = 3227f, WWide = 4336f;
        private static readonly FreeArea[] Step169 = { new FreeArea(1200, 104, 2003, 1219) };
        private static readonly FreeArea[] StepWide = { new FreeArea(1574, 104, 2738, 1219) };

        [Theory]
        [InlineData(16.5f, 10.4f, 5f)] // a fighter
        [InlineData(45f, 42f, 12f)]    // a large bomber
        [InlineData(9f, 7f, 3f)]
        public void TheAircraftStaysInsideTheFreeArea(float length, float width, float height)
        {
            AssertInside(Step169, W169, length, width, height);
            AssertInside(StepWide, WWide, length, width, height);
        }

        private static void AssertInside(FreeArea[] areas, float canvasW, float length, float width, float height)
        {
            // the game's distance for an aircraft of this size (CameraSelectionState.SetPreviewAircraft)
            float view = (Math.Max(length, width * 0.7f) + Math.Max(width, length * 0.7f)) * 0.5f;
            view /= Math.Min(1.5f, Math.Max(0.6f, (float)Math.Pow(view * 0.1f, 0.2f)));
            ViewFraming.Need(length, width, height, view * 1.4f, 1.75f, out float hw, out float hh);
            Framing f = ViewFraming.Fit(areas, canvasW, H, TanV, hw, hh);

            Assert.InRange(f.scale, 0.85f, 1f); // about as large as the game shows it
            float unit = H / (2f * TanV) * f.scale, cx = (f.x + 1f) / 2f * canvasW, cy = (1f - f.y) / 2f * H;
            Assert.Contains(areas, a => cx - hw * unit >= a.x && cx + hw * unit <= a.x + a.w && cy - hh * unit >= a.y && cy + hh * unit <= a.y + a.h);
        }

        [Fact]
        public void SeenFromASmallerAircraftsDistance_ThePictureIsFarWider()
        {
            // why SettledCamera sets the distance at once: a fighter from its own distance and from a small drone's
            ViewFraming.Need(16.5f, 10.4f, 5f, 18.4f, 1.75f, out float ownW, out float ownH);
            ViewFraming.Need(16.5f, 10.4f, 5f, 11.7f, 1.75f, out float nearW, out float nearH);
            Assert.InRange(ViewFraming.Fit(StepWide, WWide, H, TanV, ownW, ownH).scale, 0.95f, 1f);
            Assert.InRange(ViewFraming.Fit(StepWide, WWide, H, TanV, nearW, nearH).scale, 0.5f, 0.6f);
        }

        [Fact]
        public void AWholeFreeScreenChangesNothing()
        {
            Framing f = ViewFraming.Fit(new[] { new FreeArea(0, 0, 1920, 1080) }, 1920, 1080, TanV, 0.1f, 0.1f);
            Assert.Equal(0f, f.x, 4);
            Assert.Equal(0f, f.y, 4);
            Assert.Equal(1f, f.scale);
        }

        [Fact]
        public void TakesTheAreaWithMoreRoomAndPointsUpForTheTop()
        {
            var areas = new[] { new FreeArea(960, 0, 960, 200), new FreeArea(960, 0, 960, 540) };
            Framing f = ViewFraming.Fit(areas, 1920, 1080, TanV, 0.2f, 0.2f);
            Assert.Equal(0.5f, f.x, 4);
            Assert.Equal(0.5f, f.y, 4);
        }

        [Fact]
        public void NoRoomLeavesTheViewAlone()
        {
            Framing f = ViewFraming.Fit(new[] { new FreeArea(0, 0, -5, 100) }, 1920, 1080, TanV, 0.2f, 0.2f);
            Assert.Equal(0f, f.x);
            Assert.Equal(1f, f.scale);
        }

        [Fact]
        public void NeverSmallerThanTheLimit()
        {
            Framing f = ViewFraming.Fit(new[] { new FreeArea(0, 0, 10, 10) }, 1920, 1080, TanV, 1f, 1f);
            Assert.Equal(ViewFraming.MinScale, f.scale);
        }

        [Fact]
        public void LookingDownNeedsMoreHeight()
        {
            ViewFraming.Need(16f, 10f, 5f, 18f, 0f, out float w0, out float level);
            ViewFraming.Need(16f, 10f, 5f, 18f, 12f, out float w1, out float above);
            Assert.Equal(w0, w1);
            Assert.True(above > level);
        }
    }
}

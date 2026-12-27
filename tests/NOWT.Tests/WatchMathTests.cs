using System;
using Xunit;

namespace NOWT.Tests
{
    public class WatchMathTests
    {
        private const float Frame = 1f / 60f;

        private static (float pan, float tilt) Hold(float pan, float tilt, float right, float up, float seconds, bool fast = false)
        {
            for (int i = 0; i < (int)Math.Round(seconds / Frame); i++) WatchMath.Circle(ref pan, ref tilt, right, up, fast, Frame);
            return (pan, tilt);
        }

        [Fact]
        public void HeldForASecond_CirclesAnEighth()
        {
            Assert.Equal(-45f, Hold(0f, 20f, 1f, 0f, 1f).pan, 2);
            Assert.Equal(90f, Hold(0f, 20f, -1f, 0f, 1f, fast: true).pan, 2);
        }

        /// <summary>The camera stands behind the unit (at -Z) and looks along +Z: its right is +X.</summary>
        [Fact]
        public void RightKey_MovesTheCameraToItsRight()
        {
            float pan = Hold(0f, 20f, 1f, 0f, 0.5f).pan;
            Assert.True(-Math.Sin(pan * Math.PI / 180) > 0);
        }

        [Fact]
        public void UpKey_RaisesTheCamera_ButNeverOverTheTop()
        {
            Assert.Equal(42.5f, Hold(0f, 20f, 0f, 1f, 0.5f).tilt, 2);
            Assert.Equal(WatchMath.MaxTilt, Hold(0f, 20f, 0f, 1f, 5f).tilt, 2);
            Assert.Equal(-WatchMath.MaxTilt, Hold(0f, 20f, 0f, -1f, 9f).tilt, 2);
        }

        [Fact]
        public void AllTheWayRound_StaysInTheGamesRange()
        {
            float pan = 0f, tilt = 20f;
            for (int i = 0; i < 3000; i++)
            {
                WatchMath.Circle(ref pan, ref tilt, 1f, 0f, true, Frame);
                Assert.InRange(pan, -180f, 180f);
            }
        }

        /// <summary>With the game's own braking (4 a second), as CameraOrbitState does after its wheel input.</summary>
        [Fact]
        public void ForwardComesCloser_BackGoesFartherOff()
        {
            Assert.True(Zoomed(5f, 1f) < 5f);
            Assert.True(Zoomed(5f, -1f) > 5f);
        }

        private static float Zoomed(float distance, float forward)
        {
            float speed = 0f;
            for (int i = 0; i < 60; i++)
            {
                speed = WatchMath.Zoom(speed, forward, false, Frame);
                speed += (0f - speed) * 4f * Frame;
                distance += speed * Frame;
            }
            return distance;
        }
    }
}

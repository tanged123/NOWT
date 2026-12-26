using System;
using NOWT.MouseFlight;
using Xunit;

namespace NOWT.Tests
{
    public class TiltrotorMathTests
    {
        private const float Dt = 0.02f, MaxPitch = 35f;

        /// <summary>
        /// The pitch axis of a tiltrotor flown by mouse aim, with the QS-46 Vandal's rotor law: full stick asks for
        /// 40 deg/s, no more than 3 G, and the rotors answer with a lag. The numbers are the same in 1.4.1 and 1.5.0.
        /// The stick is the controller's: the default Pitch P and D, and the full push a hovering tiltrotor may use.
        /// </summary>
        private sealed class Craft
        {
            public float Lag = 0.25f, ThrustDown = 90f;
            public float Nose, Rate, Speed, Trim, Peak;

            public void Fly(float seconds, float aim)
            {
                for (float t = 0; t < seconds; t += Dt)
                {
                    float share = HeliKeysMath.RotorShare(ThrustDown);
                    float hold = TiltrotorMath.HoldShare(aim, Speed, ThrustDown);
                    Trim = HeliKeysMath.Clamp(Trim + Speed * 0.3f * Dt, -6f, 6f) * HeliKeysMath.Lerp((float)Math.Exp(-Dt), 1f, hold);
                    float holdNose = HeliKeysMath.Clamp(Speed * 0.7f + Trim, -6f, 6f);
                    float target = TiltrotorMath.NoseTarget(aim, TiltrotorMath.MaxPitch(MaxPitch, Speed, share), holdNose, hold);
                    float stick = HeliKeysMath.Clamp(0.08f * TiltrotorMath.PitchError(Nose, 0f, target, 0f) - 0.012f * Rate, -1f, 1f);
                    float most = Math.Min(40f, 3f * 9.81f / Math.Max(Math.Abs(Speed), 10f) * 57.3f);
                    Rate += (HeliKeysMath.Clamp(stick * 40f, -most, most) - Rate) * Dt / Lag;
                    Nose += Rate * Dt;
                    double lean = (Nose - (90f - ThrustDown)) * Math.PI / 180.0;
                    Speed -= (9.81f * (float)Math.Tan(lean) + 0.03f * Speed) * Dt;
                    Peak = Math.Max(Peak, Math.Abs(Nose));
                }
            }
        }

        [Theory]
        [InlineData(20f, 0.1f)]
        [InlineData(-20f, 0.1f)]
        [InlineData(30f, 0.25f)]
        [InlineData(-30f, 0.25f)]
        [InlineData(-30f, 0.4f)]
        public void NoseGoesWhereTheMousePointsFromTheHover(float aim, float lag)
        {
            var c = new Craft { Lag = lag };
            c.Fly(2.5f, aim);
            Assert.InRange(c.Nose, aim - 2.5f, aim + 2.5f);
            Assert.True(c.Peak < Math.Abs(aim) + 4f, $"overshot to {c.Peak}");
        }

        [Theory]
        [InlineData(75f, 25f)]
        [InlineData(50f, 45f)]
        [InlineData(30f, 60f)]
        public void NoseFollowsTheMouseThroughTheTransition(float thrustDown, float speed)
        {
            foreach (float aim in new[] { -25f, -5f, 0f, 5f, 25f })
            {
                var c = new Craft { ThrustDown = thrustDown, Speed = speed };
                c.Fly(3f, aim);
                Assert.InRange(c.Nose, aim - 2f, aim + 2f);
            }
        }

        [Theory]
        [InlineData(8f)]
        [InlineData(-8f)]
        public void MouseOnTheHorizonStopsAndHolds(float speed)
        {
            var c = new Craft { Speed = speed };
            c.Fly(60f, 0f);
            Assert.InRange(c.Speed, -0.7f, 0.7f);
            Assert.True(c.Peak < 9f, $"leaned {c.Peak}");
        }

        [Fact]
        public void NoseMovesSmoothlyAsTheMouseLeavesTheHorizon()
        {
            // Sliding at 8 m/s, where holding position and the mouse disagree the most.
            float before = 0f;
            for (float aim = -20f; aim <= 20f; aim += 0.1f)
            {
                float now = TiltrotorMath.NoseTarget(aim, MaxPitch, 6f, TiltrotorMath.HoldShare(aim, 8f, 90f));
                if (aim > -20f) Assert.True(Math.Abs(now - before) < 0.6f, $"jumps {now - before} at {aim}");
                before = now;
            }
        }

        [Fact]
        public void SteepestNoseOpensUpWithSpeedAndTilt()
        {
            Assert.Equal(35f, TiltrotorMath.MaxPitch(35f, 0f, 1f), 3);
            Assert.Equal(85f, TiltrotorMath.MaxPitch(35f, 40f, 1f), 3);
            Assert.Equal(85f, TiltrotorMath.MaxPitch(35f, 0f, 0f), 3);
            Assert.Equal(35f, TiltrotorMath.NoseTarget(70f, 35f, 0f, 0f), 3);
            Assert.Equal(-35f, TiltrotorMath.NoseTarget(-70f, 35f, 0f, 0f), 3);
        }

        [Theory]
        [InlineData(90f, true)]   // QS-46 Vandal: degrees, rotors forward
        [InlineData(100f, false)] // SB-150 Praetor: percent, wings slid out
        [InlineData(68f, false)]  // a swept wing
        public void OnlyRotorsThatSwingForwardCountAsATilt(float upperLimit, bool tilt)
            => Assert.Equal(tilt, TiltrotorMath.IsTilt(upperLimit));

        [Fact]
        public void PitchErrorIsTheAngleDifferenceWithWingsLevel()
        {
            Assert.Equal(20f, TiltrotorMath.PitchError(-5f, 0f, 15f, 0f), 2);
            Assert.Equal(-30f, TiltrotorMath.PitchError(10f, 0f, -20f, 0f), 2);
        }

        [Fact]
        public void BankedTurnsPullTowardTheMouse()
        {
            float right = TiltrotorMath.PitchError(0f, 45f, 0f, 30f);
            Assert.InRange(right, 15f, 25f);
            Assert.Equal(right, TiltrotorMath.PitchError(0f, -45f, 0f, -30f), 3); // the same to the left
            Assert.True(TiltrotorMath.PitchError(0f, 45f, 0f, -30f) < 0f);        // still banked the wrong way: don't pull away
        }
    }
}

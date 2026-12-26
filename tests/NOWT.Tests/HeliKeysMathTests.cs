using System;
using NOWT.MouseFlight;
using Xunit;

namespace NOWT.Tests
{
    public class HeliKeysMathTests
    {
        private const float Dt = 0.02f, Response = 2.5f;

        /// <summary>
        /// One axis of a hovering helicopter: the stick asks for a rate, which the rotor reaches with a lag; the lean
        /// pushes the aircraft along at g * tan(lean). offset = the lean at which it really stands still.
        /// </summary>
        private sealed class Craft
        {
            public float FullRate = 45.8f, Lag = 0.25f, Offset;
            public float Angle, Rate, Speed, Trim, Peak;

            /// <summary>Pitch axis: + angle = nose up, + speed = forward, so + lean slows it down.</summary>
            public void Fly(float seconds, float key)
            {
                for (float t = 0; t < seconds; t += Dt)
                {
                    if (key == 0f) Trim = HeliKeysMath.Trim(Trim, Speed, Dt);
                    float want = HeliKeysMath.PitchRate(key, Angle, HeliKeysMath.StopLean(Speed, Trim), HeliKeysMath.Cruise(Speed), 20f, 45f, Response, FullRate);
                    float stick = HeliKeysMath.Stick(want, Rate, FullRate, 0.25f);
                    Rate += (stick * FullRate - Rate) * Dt / Lag;
                    Angle += Rate * Dt;
                    Speed -= (9.81f * (float)Math.Tan((Angle - Offset) * Math.PI / 180.0) + 0.02f * Speed) * Dt;
                    Peak = Math.Max(Peak, Math.Abs(Angle));
                }
            }
        }

        [Theory]
        [InlineData(28.6f)] // Tarantula
        [InlineData(45.8f)] // attack and utility helicopters
        [InlineData(68.8f)]
        public void HeldKeyLeansToTheAngleWithoutOvershoot(float fullRate)
        {
            var c = new Craft { FullRate = fullRate };
            c.Fly(1.5f, -1f);
            Assert.InRange(c.Angle, -21f, -16f);
            Assert.True(c.Peak < 22f, $"overshot to {c.Peak}");
        }

        [Theory]
        [InlineData(110f)] // Ka-50 pitch: full stick, deg/s per second
        [InlineData(145f)] // Ka-50 roll
        public void LeanSettlesWithoutAFlyByWire(float fullStick)
        {
            // The stick tips the rotor directly, with the airframe's own damping of 1.2 per second.
            float angle = 0f, rate = 0f, peak = 0f;
            for (float t = 0; t < 3f; t += Dt)
            {
                float want = HeliKeysMath.PitchRate(1f, angle, 0f, 0f, 20f, 45f, Response, 40f);
                rate += (HeliKeysMath.Stick(want, rate, 80f, 1.5f) * fullStick - 1.2f * rate) * Dt;
                angle += rate * Dt;
                peak = Math.Max(peak, angle);
            }
            Assert.InRange(angle, 18.5f, 21f);
            Assert.True(peak < 21.5f, $"overshot to {peak}");
        }

        [Theory]
        [InlineData(0f)]
        [InlineData(4f)]
        [InlineData(-4f)]
        public void ReleasedKeysStopTheAircraftAndHoldIt(float offset)
        {
            var c = new Craft { Offset = offset, Speed = 10f };
            c.Fly(40f, 0f);
            Assert.InRange(c.Speed, -0.5f, 0.5f);
            Assert.InRange(c.Angle, offset - 0.5f, offset + 0.5f);
            Assert.True(c.Peak < 20f, $"leaned {c.Peak}");
        }

        [Fact]
        public void StoppingDoesNotSwingFarBackwards()
        {
            var c = new Craft { Speed = 14f };
            float back = 0f;
            for (int i = 0; i < 400; i++) { c.Fly(0.1f, 0f); back = Math.Min(back, c.Speed); }
            Assert.True(back > -1f, $"drifted back at {-back} m/s");
        }

        [Fact]
        public void InCruiseTheNoseStaysWhereYouLetGo()
            => Assert.Equal(0f, HeliKeysMath.PitchRate(0f, -20f, 12f, 1f, 20f, 45f, Response, 45f));

        [Fact]
        public void InCruiseTheKeyTurnsTheNoseUntilTheLimit()
        {
            Assert.Equal(-45f, HeliKeysMath.PitchRate(-1f, 0f, 0f, 1f, 20f, 45f, Response, 45f));
            Assert.Equal(0f, HeliKeysMath.PitchRate(-1f, -45f, 0f, 1f, 20f, 45f, Response, 45f), 3);
            Assert.True(HeliKeysMath.PitchRate(-1f, -60f, 0f, 1f, 20f, 45f, Response, 45f) > 0f); // past it: comes back
        }

        [Fact]
        public void RollKeySetsTheBankAndReleaseLevels()
        {
            Assert.Equal(0f, HeliKeysMath.RollRate(1f, 25f, 0f, 0f, 25f, 55f, Response));
            Assert.Equal(0f, HeliKeysMath.RollRate(1f, 55f, 0f, 1f, 25f, 55f, Response));
            Assert.True(HeliKeysMath.RollRate(0f, 30f, 0f, 1f, 25f, 55f, Response) < 0f);
            Assert.Equal(0f, HeliKeysMath.RollRate(0f, 0f, 12f, 1f, 25f, 55f, Response)); // no drift lean in cruise
        }

        [Fact]
        public void HalfStickAsksForHalfTheLean()
            => Assert.Equal(0f, HeliKeysMath.PitchRate(0.5f, 10f, 0f, 0f, 20f, 45f, Response, 45f));

        /// <summary>The wing gauge reads 0 with the rotors up. Reading it like a nozzle took a hover for a stall.</summary>
        [Theory]
        [InlineData(-20f, 1f)]
        [InlineData(0f, 1f)]
        [InlineData(39f, 1f)]
        [InlineData(75f, 0f)]
        [InlineData(90f, 0f)]
        public void TiltrotorIsAHelicopterWhileItsRotorsPointUp(float wingAngle, float share)
            => Assert.Equal(share, HeliKeysMath.RotorShare(HeliKeysMath.TiltThrustDown(wingAngle, 90f)));
    }
}

using System;
using NOWT.MouseFlight;
using Xunit;

namespace NOWT.Tests
{
    public class KeyStallTests
    {
        private const float Dt = 1f / 60f, G = 9.81f, Deg = 180f / (float)Math.PI;

        /// <summary>
        /// A loaded F-16M (13.4 t) in the vertical plane, with the game's fly-by-wire. The tables were worked out from the
        /// aircraft's own parts and wing curves at 62 m/s: pitch acceleration (deg/s^2) with the elevators full nose-down,
        /// half down, neutral, half up and full up, and lift and drag (m/s^2). They grow with the airspeed squared.
        /// </summary>
        private sealed class F16M
        {
            private static readonly float[] Aoa = { -20, 0, 10, 20, 25, 30, 35, 40, 50, 60, 75, 90 };
            private static readonly float[][] PitchAccel =
            {
                new[] { -53.5f, -52f, -42.2f, -31.4f, -27.4f, -20.6f, -9.2f, 6.4f, 31.7f, 43.7f, 27f, -19.9f },
                new[] { -22.4f, -33.8f, -32f, -35.6f, -29f, -15.8f, -0.8f, 11f, 19.5f, 26.2f, 21.6f, -17.3f },
                new[] { 11.8f, -0.1f, -0.8f, -13.5f, -15.1f, -10.2f, 0.5f, 14.6f, 31.4f, 25.3f, 9f, -18.5f },
                new[] { 33.6f, 33.3f, 34.4f, 20.5f, 16.1f, 17.6f, 23.6f, 30.9f, 37.9f, 38.5f, 11f, -25.2f },
                new[] { 28.3f, 50.9f, 57.8f, 50.9f, 48.6f, 50.5f, 55.1f, 59.9f, 60.2f, 51.2f, 27.2f, -20.4f },
            };
            private static readonly float[] Lift = { -6.05f, 0f, 3.26f, 6.1f, 7.21f, 7.89f, 8.04f, 7.87f, 7.7f, 7.52f, 4.15f, -0.22f };
            private static readonly float[] Drag = { 1.6f, 0.24f, 0.63f, 1.62f, 2.3f, 3.14f, 4.13f, 5.19f, 7.28f, 9.05f, 9.1f, 8.86f };
            private const float Corner = 175f, Rho = 1.1f, GLimit = 9f, Limiter = 32f, LimiterStrength = 0.02f, Thrust = 4.5f, Damping = 0.4f;

            private float nose, path, rate, speed, elevator, trim, prevErr, aoaRate, prevAoa;
            public float MaxAoA;

            private static float Lookup(float[] t, float aoa)
            {
                aoa = Math.Max(Aoa[0], Math.Min(Aoa[Aoa.Length - 1], aoa));
                int i = 0;
                while (i < Aoa.Length - 2 && aoa > Aoa[i + 1]) i++;
                return t[i] + (t[i + 1] - t[i]) * (aoa - Aoa[i]) / (Aoa[i + 1] - Aoa[i]);
            }

            private static float Clamp(float v, float lo, float hi) => Math.Max(lo, Math.Min(hi, v));

            /// <summary>Full nose rate (deg/s) of the game's fly-by-wire below corner speed.</summary>
            private float FullRate()
            {
                float q = speed * speed * Rho / (Corner * Corner * 1.225f);
                return GLimit * G / Math.Max(speed, Corner * 0.75f) * Clamp(q, 0.3f, 1f) * Deg;
            }

            /// <summary>Holds the stick (+ = nose up) for some seconds, or until the speed is gone.</summary>
            public F16M Fly(float startSpeed, float climb, float seconds, float stick, bool protect)
            {
                speed = startSpeed; path = climb; nose = climb + 8f; prevAoa = 8f;
                for (float t = 0; t < seconds && speed > 50f; t += Dt)
                {
                    float aoa = nose - path;
                    aoaRate += ((aoa - prevAoa) / Dt - aoaRate) * (1f - (float)Math.Exp(-Dt / 0.05f));
                    prevAoa = aoa;
                    float s = protect ? Math.Min(stick, KeyStallMath.MaxNoseUp(aoa, aoaRate, rate, 27f, FullRate())) : stick;

                    // The game's fly-by-wire: its limiter, then a slow integrator on the elevator.
                    float want = s * FullRate();
                    if (aoa > Limiter && want > 0f) want *= 1f - Math.Min(aoa - Limiter, 10f) * LimiterStrength;
                    float err = Clamp((want - rate) / Deg, -0.25f, 0.25f);
                    trim = Clamp(trim + Clamp(12f * err + 1.6f * (err - prevErr) / Dt, -2f, 2f) * Dt, -1f, 1f);
                    prevErr = err;
                    elevator += Clamp(trim - elevator, -2.3f * Dt, 2.3f * Dt);

                    float q = speed * speed / (62f * 62f);
                    float e = (elevator + 1f) * 2f;
                    int i = Math.Min((int)e, 3);
                    float acc = Lookup(PitchAccel[i], aoa) + (Lookup(PitchAccel[i + 1], aoa) - Lookup(PitchAccel[i], aoa)) * (e - i);
                    rate += (acc * q - Damping * speed / 62f * rate) * Dt;
                    nose += rate * Dt;
                    float a = aoa / Deg, p = path / Deg;
                    path += (Lookup(Lift, aoa) * q + Thrust * (float)Math.Sin(a) - G * (float)Math.Cos(p)) / speed * Deg * Dt;
                    speed += (Thrust * (float)Math.Cos(a) - Lookup(Drag, aoa) * q - G * (float)Math.Sin(p)) * Dt;
                    MaxAoA = Math.Max(MaxAoA, nose - path);
                }
                return this;
            }
        }

        [Theory]
        [InlineData(75f)]
        [InlineData(90f)]
        [InlineData(110f)]
        public void HeldPullFlipsTheF16MWithoutProtection(float speed) =>
            Assert.True(new F16M().Fly(speed, 20f, 12f, 1f, protect: false).MaxAoA > 60f);

        [Theory]
        [InlineData(65f, 1f)]
        [InlineData(75f, 1f)]
        [InlineData(90f, 1f)]
        [InlineData(110f, 1f)]
        [InlineData(75f, 0f)] // only roll or rudder held: the pitch key is neutral while the flight path drops away
        [InlineData(90f, 0.5f)]
        public void ProtectionHoldsTheF16MUnderTheStall(float speed, float stick) =>
            Assert.True(new F16M().Fly(speed, 20f, 12f, stick, protect: true).MaxAoA < 30f);

        [Theory]
        [InlineData(0f)]
        [InlineData(5f)]
        [InlineData(10f)]
        public void FullPullIsUntouchedFarFromTheStall(float aoa) =>
            Assert.Equal(1f, KeyStallMath.MaxNoseUp(aoa, 0f, 11f, 27f, 11.6f));

        [Fact]
        public void PastTheLimitTheNoseMustComeDown()
        {
            Assert.True(KeyStallMath.MaxNoseUp(35f, 0f, 0f, 27f, 11.6f) < 0f);
            Assert.Equal(-1f, KeyStallMath.MaxNoseUp(60f, 20f, 10f, 27f, 11.6f));
        }

        [Theory]
        [InlineData(0.02f, true)]  // F-16M
        [InlineData(0.05f, false)] // the weakest vanilla limiter
        [InlineData(0.1f, false)]  // FS-12
        public void OnlyLimitersThatCannotStopThePullAreWeak(float strength, bool weak) =>
            Assert.Equal(weak, KeyStallMath.WeakLimiter(strength));

        private static FlipRecorder.Moment At(float time, float aoa, string pilot) =>
            new FlipRecorder.Moment { Time = time, Speed = 60f, AoA = aoa, NoseUpRate = 12f, RollRate = -3f, Stick = 1f, Pilot = pilot };

        [Fact]
        public void FlipIsToldOnceWithWhoWasFlying()
        {
            var r = new FlipRecorder();
            for (int i = 0; i < 500; i++) Assert.Null(r.Add(At(i * 0.02f, 25f, i < 450 ? "mouse aim" : "keys")));
            string story = r.Add(At(10f, 50f, "keys"));
            Assert.Contains("mouse aim", story);
            Assert.Contains("0.0s", story);
            Assert.True(story.IndexOf("mouse aim", StringComparison.Ordinal) < story.IndexOf("keys", StringComparison.Ordinal));
            Assert.Equal(FlipRecorder.Kept, story.Split('|').Length);
            Assert.Null(r.Add(At(10.02f, 80f, "keys")));
            Assert.Null(r.Add(At(10.04f, 30f, "keys")));  // not calm yet
            Assert.Null(r.Add(At(10.06f, 60f, "keys")));
            Assert.Null(r.Add(At(11f, 10f, "keys")));
            Assert.NotNull(r.Add(At(12f, -50f, "keys")));
        }

        [Fact]
        public void ResetForgetsTheFlight()
        {
            var r = new FlipRecorder();
            r.Add(At(0f, 5f, "mouse aim"));
            r.Reset();
            Assert.DoesNotContain("mouse aim", r.Add(At(1f, 90f, "keys")));
        }
    }
}

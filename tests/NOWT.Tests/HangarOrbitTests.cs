using System;
using Xunit;

namespace NOWT.Tests
{
    /// <summary>Plays the game's hangar camera, seen from above, through many switches of aircraft.</summary>
    public class HangarOrbitTests
    {
        private const float Frame = 1f / 60f, Circling = 12f; // degrees a second, as the game turns the view

        /// <summary>The game's camera: its place and the way it looks (degrees), eased as CameraSelectionState does.</summary>
        private sealed class Camera
        {
            public float Angle = 30f, Distance = 20f, X, Z, Yaw;

            public void Settle(float distance)
            {
                Distance = distance;
                HangarOrbit.Eye(Angle, 0f, Distance, out X, out _, out Z);
                Yaw = ToCentre();
            }

            /// <summary>What the Submarine Pack does after every switch: 28 m out on one side, looking at the aircraft.</summary>
            public void PutOnFixedSpot() { X = 0f; Z = 28f; Yaw = ToCentre(); }

            public void Step()
            {
                Angle = (Angle - Circling * Frame) % 360f;
                float to = ToCentre();
                HangarOrbit.Eye(Angle, 0f, Distance, out X, out _, out Z);
                Yaw += Turn(Yaw, to) * 5f * Frame;
            }

            public float Reach => (float)Math.Sqrt(X * X + Z * Z);
            /// <summary>Degrees between where it looks and the aircraft.</summary>
            public float Off => Math.Abs(Turn(Yaw, ToCentre()));
            private float ToCentre() => (float)(Math.Atan2(-X, -Z) * 180 / Math.PI);
            private static float Turn(float from, float to) => (float)Math.IEEERemainder(to - from, 360);
        }

        private static readonly float[] Distances = { 8.4f, 16f, 32.5f, 48.5f, 13f };

        [Fact]
        public void ManySwitches_EachAircraftIsAlwaysSeenFromTheSamePlace()
        {
            var random = new Random(1);
            var cam = new Camera();
            for (int i = 0; i < 500; i++)
            {
                float distance = Distances[random.Next(Distances.Length)];
                cam.PutOnFixedSpot(); // whatever moved it
                cam.Settle(distance);
                for (int frames = random.Next(1, 200); frames > 0; frames--) // some switches come before the last has been drawn twice
                {
                    cam.Step();
                    Assert.Equal(distance * HangarOrbit.Reach, cam.Reach, 2);
                    Assert.InRange(cam.Off, 0f, 3f); // only the lag of looking after the circle
                }
            }
        }

        [Fact]
        public void WithoutSettling_TheViewStartsFurtherOffTheLongerItHasCircled()
        {
            // the bug as it was seen: a stretch at every switch, stronger each time
            var cam = new Camera();
            cam.Settle(16f);
            cam.Angle = 0f;
            float last = 0f;
            for (int i = 0; i < 5; i++)
            {
                for (int f = 0; f < 120; f++) cam.Step();
                cam.PutOnFixedSpot();
                cam.Step();
                Assert.True(cam.Off > last + 10f, $"switch {i}: {cam.Off} after {last}");
                last = cam.Off;
            }
        }

        [Fact]
        public void TheEyeFollowsTheGamesAngles()
        {
            HangarOrbit.Eye(90f, 0.5f, 10f, out float x, out float y, out float z);
            Assert.Equal(14f, x, 3);
            Assert.Equal(7f, y, 3);
            Assert.Equal(0f, z, 3);
        }

        [Theory]
        [InlineData(0.1f, 0.1f)]
        [InlineData(3f, HangarOrbit.MaxShift)]
        [InlineData(-3f, -HangarOrbit.MaxShift)]
        public void ThePictureIsOnlyMovedALittle(float at, float moved) => Assert.Equal(moved, HangarOrbit.Shift(at));
    }
}

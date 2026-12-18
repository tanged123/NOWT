using System;
using NOWT;
using Xunit;
using static NOWT.GunLeadMath;

namespace NOWT.Tests
{
    public class GunLeadMathTests
    {
        private static readonly Vec Origin = Vec.Zero;
        private static readonly Ballistics Vacuum = new Ballistics(1000, 0, 0);
        private static readonly Ballistics Gravity = new Ballistics(1000, 0, 1);
        private static readonly Ballistics Cannon = new Ballistics(1000, 0.0008, 1); // a typical 20-30 mm round

        /// <summary>Fires a round at the solution's aim point and returns how far it passes from the target.</summary>
        private static double Miss(Vec gunVel, Vec target, Vec tv, Vec ta, Ballistics b, Solution s)
        {
            Vec intercept = Predict(target, tv, ta, s.TimeOfFlight);
            double range = intercept.Length;
            Assert.True(Fly(Origin, gunVel, s.AimPoint.Normalized, intercept / range, range, b, out Vec at, out double tof));
            return (Predict(target, tv, ta, tof) - at).Length;
        }

        [Fact]
        public void StillTargetInVacuumIsAimedAtDirectly()
        {
            var target = new Vec(0, 0, 1000);
            Assert.True(Solve(Origin, Vec.Zero, target, Vec.Zero, Vec.Zero, Vacuum, out Solution s));
            Assert.True((s.AimPoint - target).Length < 0.01);
            Assert.Equal(1.0, s.TimeOfFlight, 3);
        }

        [Fact]
        public void GravityRaisesTheAimByTheDrop()
        {
            var target = new Vec(0, 0, 1000);
            Assert.True(Solve(Origin, Vec.Zero, target, Vec.Zero, Vec.Zero, Gravity, out Solution s));
            Assert.Equal(0.5 * 9.81 * 1.0, s.AimPoint.Y, 1); // about 4.9 m over a 1 s flight
            Assert.True(Math.Abs(s.AimPoint.X) < 0.01);
        }

        [Fact]
        public void CrossingTargetIsLedAlongItsPath()
        {
            var target = new Vec(0, 0, 1000);
            var tv = new Vec(200, 0, 0);
            Assert.True(Solve(Origin, Vec.Zero, target, tv, Vec.Zero, Vacuum, out Solution s));
            Assert.True(s.AimPoint.X > 190 && s.AimPoint.X < 210, s.AimPoint.ToString()); // ~200 m/s x ~1 s
            Assert.True(Miss(Vec.Zero, target, tv, Vec.Zero, Vacuum, s) < 0.5);
        }

        [Fact]
        public void ShootersSpeedShortensTheFlight()
        {
            var target = new Vec(0, 0, 1000);
            Assert.True(Solve(Origin, new Vec(0, 0, 250), target, Vec.Zero, Vec.Zero, Vacuum, out Solution s));
            Assert.Equal(1000.0 / 1250.0, s.TimeOfFlight, 3);
            Assert.True((s.AimPoint - target).Length < 0.01);
        }

        [Fact]
        public void ShootersSidewaysDriftIsTakenOut()
        {
            // Moving right at 100 m/s, the rounds drift right too: aim left of the target.
            var target = new Vec(0, 0, 800);
            var gunVel = new Vec(100, 0, 200);
            Assert.True(Solve(Origin, gunVel, target, Vec.Zero, Vec.Zero, Vacuum, out Solution s));
            Assert.True(s.AimPoint.X < -50, s.AimPoint.ToString());
            Assert.True(Miss(gunVel, target, Vec.Zero, Vec.Zero, Vacuum, s) < 0.5);
        }

        [Fact]
        public void TurningTargetWithDragAndGravityIsHit()
        {
            var target = new Vec(150, 80, 700);
            var tv = new Vec(-180, 20, 60);
            var ta = new Vec(30, 50, -10); // pulling about 6 g
            var gunVel = new Vec(0, 0, 220);
            Assert.True(Solve(Origin, gunVel, target, tv, ta, Cannon, out Solution s));
            Assert.True(Miss(gunVel, target, tv, ta, Cannon, s) < 1.0);
        }

        [Fact]
        public void DragMakesTheFlightLonger()
        {
            var target = new Vec(0, 0, 1500);
            Assert.True(Solve(Origin, Vec.Zero, target, Vec.Zero, Vec.Zero, Gravity, out Solution plain));
            Assert.True(Solve(Origin, Vec.Zero, target, Vec.Zero, Vec.Zero, Cannon, out Solution dragged));
            Assert.True(dragged.TimeOfFlight > plain.TimeOfFlight);
            Assert.True(dragged.AimPoint.Y > plain.AimPoint.Y); // longer flight, more drop to aim over
        }

        [Fact]
        public void EverySolutionItReturnsHitsTheTarget()
        {
            // Sweep receding, crossing and closing targets with drag; any solution returned must be a hit.
            var b = new Ballistics(600, 0.0002, 0);
            var rnd = new Random(7);
            for (int i = 0; i < 300; i++)
            {
                var target = new Vec(rnd.Next(-400, 400), rnd.Next(-200, 200), rnd.Next(200, 1500));
                var tv = new Vec(rnd.Next(-300, 300), rnd.Next(-100, 100), rnd.Next(-300, 300));
                var gunVel = new Vec(0, 0, rnd.Next(100, 300));
                if (!Solve(Origin, gunVel, target, tv, Vec.Zero, b, out Solution s)) continue;
                double range = s.Intercept.Length;
                Assert.True(Miss(gunVel, target, tv, Vec.Zero, b, s) <= Math.Max(MaxMiss, range * MaxMissFraction) + 0.5, $"case {i}");
            }
        }

        [Fact]
        public void NoMuzzleVelocityHasNoSolution()
        {
            Assert.False(Solve(Origin, Vec.Zero, new Vec(0, 0, 500), Vec.Zero, Vec.Zero, new Ballistics(0, 0, 1), out _));
        }

        [Fact]
        public void TargetBeyondTheRoundsReachHasNoSolution()
        {
            var slowDraggy = new Ballistics(150, 0.05, 1);
            Assert.False(Solve(Origin, Vec.Zero, new Vec(0, 0, 6000), Vec.Zero, Vec.Zero, slowDraggy, out _));
        }
    }
}

using System;
using NOWT;
using Xunit;
using static NOWT.GunLeadMath;
using static NOWT.NotchMath;

namespace NOWT.Tests
{
    public class NotchMathTests
    {
        private static readonly Vec North = new Vec(0, 0, 1);

        [Fact]
        public void BeamIsPerpendicularToTheThreat()
        {
            var v = new Vec(100, 0, 200);
            var toThreat = new Vec(3000, 500, 4000);
            Assert.True(BeamDirection(v, toThreat, North, out Vec d));
            Assert.Equal(0, Vec.Dot(d, toThreat.Normalized), 6);
            Assert.Equal(1, d.Length, 6);
        }

        [Fact]
        public void ThreatAheadBeamsToTheSideYouAlreadyDrift()
        {
            // Flying north, drifting east, missile dead ahead: beam due east.
            Assert.True(BeamDirection(new Vec(20, 0, 250), new Vec(0, 0, 10000), North, out Vec d));
            Assert.Equal(1, d.X, 6);
            Assert.Equal(0, d.Z, 6);
        }

        [Fact]
        public void ThreatAbeamLeavesYourPathAlone()
        {
            var v = new Vec(0, 0, 250);
            Assert.True(BeamDirection(v, new Vec(8000, 0, 0), North, out Vec d));
            Assert.Equal(0, RadialSpeed(v, new Vec(8000, 0, 0)), 6);
            Assert.Equal(1, d.Z, 6);
        }

        [Fact]
        public void NeverPointsBehindTheNose()
        {
            // Flying north but sliding backwards (tail slide): the beam is flipped forward.
            Assert.True(BeamDirection(new Vec(0, 0, -50), new Vec(8000, 0, 0), North, out Vec d));
            Assert.True(Vec.Dot(d, North) > 0);
        }

        [Theory]
        [InlineData(0, 0, 250)]   // straight at it
        [InlineData(0, 0, -250)]  // straight away
        [InlineData(0, 0, 0)]     // stopped
        public void NoDirectionAlongTheLine(double x, double y, double z)
            => Assert.False(BeamDirection(new Vec(x, y, z), new Vec(0, 0, 9000), North, out _));

        [Theory]
        [InlineData(0, false, true)]    // perfect beam
        [InlineData(1.5, false, true)]  // inside the entry tolerance
        [InlineData(2.5, false, false)] // not in yet...
        [InlineData(2.5, true, true)]   // ...but stays in once in (hysteresis)
        [InlineData(3.5, true, false)]  // out past the exit tolerance
        [InlineData(90, true, false)]   // head on
        public void BeamingWithHysteresis(double offBeamDeg, bool was, bool expected)
            => Assert.Equal(expected, StillBeaming(was, Heading(offBeamDeg), new Vec(9000, 0, 0)));

        [Fact]
        public void TooSlowIsNotBeaming() => Assert.False(IsBeaming(new Vec(0, 0, 0.5), new Vec(9000, 0, 0), BeamExit));

        // Threat to the east; flying north, turned offBeamDeg toward it.
        private static Vec Heading(double offBeamDeg)
        {
            double a = offBeamDeg * Math.PI / 180;
            return new Vec(250 * Math.Sin(a), 0, 250 * Math.Cos(a));
        }

        [Fact]
        public void RadialSpeedIsSpeedAlongTheLine()
            => Assert.Equal(250 * Math.Cos(Math.PI / 3), RadialSpeed(new Vec(250 * Math.Sin(Math.PI / 3), 0, 250 * Math.Cos(Math.PI / 3)), new Vec(0, 0, 5000)), 6);
    }
}

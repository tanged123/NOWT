using System;
using System.Collections.Generic;
using System.Linq;
using NOWT.Tweaks;
using Xunit;

namespace NOWT.Tests
{
    public class CountermeasureTonesTests
    {
        public static IEnumerable<object[]> All() => new[]
        {
            new object[] { CountermeasureTones.Flares() }, new object[] { CountermeasureTones.Ecm() }, new object[] { CountermeasureTones.Both() },
        };

        [Theory]
        [MemberData(nameof(All))]
        public void Short_InRange_AndSilentAtBothEnds(float[] s)
        {
            Assert.InRange((double)s.Length / CountermeasureTones.SampleRate, 0.1, 0.6);
            Assert.All(s, x => Assert.InRange(x, -0.81f, 0.81f)); // false for NaN too
            Assert.InRange(s.Max(Math.Abs), 0.79f, 0.81f);
            Assert.InRange(Math.Abs(s[0]), 0f, 0.02f);
            Assert.InRange(Math.Abs(s[s.Length - 1]), 0f, 0.02f);
        }

        [Fact]
        public void Ecm_Rises_AndStaysUnderTheLockBeep()
        {
            float[] s = CountermeasureTones.Ecm();
            double start = Pitch(s, 0.02, 0.08), end = Pitch(s, 0.2, 0.26);
            Assert.InRange(start, 300, 500);
            Assert.InRange(end, 650, 900); // the lock tone beeps at 1200 Hz
        }

        [Fact]
        public void Flares_ArePopsWithAGapBetween()
        {
            float[] s = CountermeasureTones.Flares();
            double first = Loudness(s, 0, 0.03), gap = Loudness(s, 0.1, 0.13), second = Loudness(s, 0.13, 0.16);
            Assert.True(first > 4 * gap, $"{first} {gap}");
            Assert.True(second > 4 * gap, $"{second} {gap}");
        }

        /// <summary>Upward zero crossings per second between two times (s).</summary>
        private static double Pitch(float[] s, double from, double to)
        {
            int n = 0;
            for (int i = At(from); i < At(to); i++) if (s[i] < 0 && s[i + 1] >= 0) n++;
            return n / (to - from);
        }

        private static double Loudness(float[] s, double from, double to) =>
            Math.Sqrt(s.Skip(At(from)).Take(At(to) - At(from)).Average(x => (double)x * x));

        private static int At(double t) => (int)(t * CountermeasureTones.SampleRate);
    }
}

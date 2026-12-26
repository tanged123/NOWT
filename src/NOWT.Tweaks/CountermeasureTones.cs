using System;

namespace NOWT.Tweaks
{
    /// <summary>
    /// The two sounds for switching countermeasures, synthesized (game-free, unit tested):
    ///   Flares - two soft, airy pops, each falling in pitch, like flares leaving the rack;
    ///   Ecm    - one smooth electronic sweep rising in pitch.
    /// One is noisy and falls, the other is a clean tone and rises, so they are told apart without looking.
    /// Both are short and never repeat, unlike the game's missile warning and NOWT's lock tones.
    /// </summary>
    internal static class CountermeasureTones
    {
        public const int SampleRate = 44100;
        private const double TwoPi = Math.PI * 2;
        private const double Peak = 0.8;

        public static float[] Flares()
        {
            const double gap = 0.13, pop = 0.12;
            var s = new double[(int)(SampleRate * (gap + pop))];
            var rng = new Random(11);
            foreach (double start in new[] { 0.0, gap })
            {
                double phase = 0, air = 0;
                int from = (int)(start * SampleRate), n = (int)(pop * SampleRate);
                for (int i = 0; i < n && from + i < s.Length; i++)
                {
                    double t = (double)i / SampleRate;
                    phase += TwoPi * (150 + 230 * Math.Exp(-t * 35)) / SampleRate; // thump: 380 Hz falling to 150
                    air += 0.25 * (rng.NextDouble() * 2 - 1 - air);                // soft noise
                    s[from + i] += (0.7 * Math.Sin(phase) + 1.4 * air) * Envelope(t, pop, 26);
                }
            }
            return Finish(s);
        }

        public static float[] Ecm()
        {
            const double len = 0.28;
            var s = new double[(int)(SampleRate * len)];
            double phase = 0;
            for (int i = 0; i < s.Length; i++)
            {
                double t = (double)i / SampleRate, k = t / len;
                phase += TwoPi * (320 * Math.Pow(2.6, k)) / SampleRate; // 320 to 830 Hz: under the 1200 Hz lock beep
                double warble = 0.75 + 0.25 * Math.Sin(TwoPi * 32 * t);
                s[i] = (Math.Sin(phase) + 0.35 * Math.Sin(2 * phase)) * warble * Envelope(t, len, 3);
            }
            return Finish(s);
        }

        /// <summary>Both, one after the other: flares and ECM together.</summary>
        public static float[] Both()
        {
            float[] a = Flares(), b = Ecm();
            var s = new float[a.Length + b.Length];
            a.CopyTo(s, 0);
            b.CopyTo(s, a.Length);
            return s;
        }

        /// <summary>4 ms fade in, exponential decay, 15 ms fade out: starts and ends at silence, so no clicks.</summary>
        private static double Envelope(double t, double len, double decay) =>
            Math.Min(1, t / 0.004) * Math.Exp(-t * decay) * Math.Max(0, Math.Min(1, (len - t) / 0.015));

        private static float[] Finish(double[] s)
        {
            double top = 0;
            foreach (double x in s) top = Math.Max(top, Math.Abs(x));
            var f = new float[s.Length];
            for (int i = 0; i < s.Length; i++) f[i] = (float)(s[i] / top * Peak);
            return f;
        }
    }
}

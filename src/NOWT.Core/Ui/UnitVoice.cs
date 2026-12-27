using System;

namespace NOWT
{
    /// <summary>
    /// A voice of its own for every unit on Overwatch's radio (no Unity types, so it is unit tested). Overwatch has far
    /// fewer recorded voices than callsigns, and some of them are nearly the same voice, so neighbours in a flight could
    /// sound like one person. Each callsign gets a pitch that never changes, and neighbours get different ones.
    /// </summary>
    internal static class UnitVoice
    {
        // For the first four of a callsign (1-1, 2-1, 3-1, 4-1), higher and lower in turn. The first two, heard together
        // most, are the furthest apart: at 7% each way the two most alike neighbours measured as different speakers,
        // while a step of 3 or 4% between them changed nothing. Further from 1 a voice sounds like an effect.
        private static readonly float[] Pitches = { 1.07f, 0.93f, 1.04f, 0.96f };

        /// <summary>
        /// How much higher (above 1) or lower the unit "Viper 2-1" speaks than its recording, the same every time.
        /// 1 for a name without a number.
        /// </summary>
        public static float Pitch(string callsign)
        {
            if (!Numbers(callsign, out string word, out int flight, out int wingman)) return 1f;
            float pitch = Pitches[(flight + wingman + 2) % Pitches.Length];
            // One recorded voice serves many callsigns: every other word swaps high and low.
            int letters = 0;
            foreach (char c in word) letters += char.ToUpperInvariant(c);
            return letters % 2 == 0 ? pitch : 2f - pitch;
        }

        /// <summary>"Viper 2-1" into its word, 2 and 1; the last is 0 in "Anvil 2".</summary>
        private static bool Numbers(string callsign, out string word, out int flight, out int wingman)
        {
            word = "";
            flight = wingman = 0;
            string name = (callsign ?? "").Trim();
            int space = name.LastIndexOf(' ');
            if (space <= 0) return false;
            word = name.Substring(0, space);
            string[] numbers = name.Substring(space + 1).Split('-');
            return numbers.Length <= 2 && Small(numbers[0], out flight) && (numbers.Length == 1 || Small(numbers[1], out wingman));
        }

        private static bool Small(string digits, out int number) => int.TryParse(digits, out number) && number >= 0 && number < 1000;

        /// <summary>
        /// The recording at another pitch, as a new array: played faster or slower by the same share, which at these
        /// small steps only sounds like somebody else. The recording itself when nothing changes.
        /// </summary>
        public static float[] AtPitch(float[] samples, float pitch)
        {
            if (samples == null || samples.Length < 2 || pitch <= 0f || pitch == 1f) return samples;
            var made = new float[Math.Max(1, (int)(samples.Length / pitch))];
            for (int i = 0; i < made.Length; i++)
            {
                double at = i * (double)pitch;
                int before = Math.Min((int)at, samples.Length - 2);
                float share = Math.Min(1f, (float)(at - before));
                made[i] = samples[before] + (samples[before + 1] - samples[before]) * share;
            }
            return made;
        }
    }
}

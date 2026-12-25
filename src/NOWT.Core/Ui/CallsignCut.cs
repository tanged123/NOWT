using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace NOWT
{
    /// <summary>
    /// Takes your callsign out of Overwatch's radio, in the recordings and in their captions (no Unity types, so it is
    /// unit tested). Overwatch only ever calls you "Falcon 1-1", which clashes with whatever a WSO voice pack calls you.
    /// Where the callsign is the whole point of a sentence, the sentence goes with it.
    /// </summary>
    internal static class CallsignCut
    {
        /// <summary>Overwatch's recordings are all 24 kHz mono; every position here counts those samples.</summary>
        public const int Rate = 24000;

        /// <summary>A stretch of a recording, from Start up to End.</summary>
        internal readonly struct Span
        {
            public readonly int Start, End;
            public Span(int start, int end) { Start = start; End = end; }
        }

        private const int Fade = 96;                   // 4 ms, so a cut doesn't click
        private const int Gap = Rate / 40;             // the breath left where words are cut mid sentence
        private const int Shortest = Rate / 50;        // Overwatch refuses a shorter clip
        private const int Window = Rate / 50;          // loudness is taken over 20 ms
        private const float Quiet = 0.012f;            // RMS under the voices' room tone
        private const int Pause = Rate / 5;            // a pause between sentences; between words it is shorter
        private const int LookBack = Rate * 19 / 10;   // "Your callsign is" takes 0.9 s, the pause before it up to 0.4 s
        private const int LookEnd = Rate * 3 / 10;

        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        private const string Any = @"Falcon (?:one[- ][a-z]+(?:-[a-z]+)?|1-\d+)";

        private static readonly Regex CallsignIs = new Regex("your callsign is " + Any, Options);
        private static readonly Regex InboundTo = new Regex($"{Any} is inbound to support\\. {Any}, you're", Options);
        private static readonly Regex TellsOthers = new Regex(Any + @" is inbound\. Falcon, keep", Options);

        /// <summary>
        /// The recordings Overwatch has no callsign position for (its own list covers the rest), by the start of their
        /// SHA-256, found by speech recognition and cut at the quietest point nearby. Null when this isn't one of them.
        /// </summary>
        public static Span[] Unlisted(string sha256)
        {
            if (sha256 == null || sha256.Length < KeyLength) return null;
            return Measured.TryGetValue(sha256.Substring(0, KeyLength).ToLowerInvariant(), out Span span) ? new[] { span } : null;
        }

        private const int KeyLength = 12;

        private static readonly Dictionary<string, Span> Measured = new Dictionary<string, Span>
        {
            // "Copy, Falcon one-one! Get here fast!"
            ["ec657e748aa0"] = new Span(14252, 38128),
            ["b7615cd96137"] = new Span(9025, 30211),
            ["b7442b3ed11d"] = new Span(11788, 37919),
            ["844936763417"] = new Span(12287, 35925),
            ["986a27fc87c5"] = new Span(14578, 36168),
            ["fd5b40939c69"] = new Span(10856, 35509),
            ["34e7e081a190"] = new Span(11553, 40316),
            ["3255d86320d3"] = new Span(11511, 39698),
            ["3f7e333f9559"] = new Span(9600, 35519),
            ["f946896f9f1d"] = new Span(12596, 36290),
            ["70daefdaafa6"] = new Span(15379, 44159),
            ["21db7b95b3dd"] = new Span(11654, 35039),
            // "Falcon one-one," alone, before "Roger, airborne."
            ["ec81d4ab296d"] = new Span(0, 32280),
            ["53f67d7a886a"] = new Span(0, 23160),
            ["d513a17e729f"] = new Span(0, 28920),
            // "Falcon one-one, Overwatch.", and the same for the next three players
            ["91a33f8ffef4"] = new Span(0, 21820),
            ["fbd758b601c3"] = new Span(0, 21820),
            ["7fd6de40520e"] = new Span(0, 21820),
            ["2d6363f218d0"] = new Span(0, 29279),
            ["382a8b257f30"] = new Span(0, 18252),
            ["7a475de693af"] = new Span(0, 27920),
        };

        /// <summary>
        /// What to cut from a recording, given its words and where the callsign is in it. Usually just those places;
        /// more where the rest of the sentence makes no sense without it:
        /// "Your callsign is X." goes whole, "X is inbound to support. X, you're supporting Orca one" starts at "you're",
        /// and a call that turns to tell others "X is inbound" ends before it.
        /// </summary>
        public static Span[] Cuts(string text, float[] samples, IReadOnlyList<Span> callsigns)
        {
            var cuts = new List<Span>();
            foreach (Span s in callsigns)
            {
                int end = Math.Min(s.End, samples.Length);
                int start = Math.Max(s.Start, cuts.Count > 0 ? cuts[cuts.Count - 1].End : 0);
                if (end > start) cuts.Add(new Span(start, end));
            }
            if (cuts.Count == 0) return cuts.ToArray();
            text = text ?? "";
            int last = cuts.Count - 1;
            if (cuts.Count == 2 && InboundTo.IsMatch(text)) return new[] { new Span(cuts[0].Start, cuts[1].End) };
            if (cuts.Count == 2 && TellsOthers.IsMatch(text)) cuts[last] = new Span(PauseBefore(samples, cuts[last].Start), samples.Length);
            else if (cuts.Count == 1 && CallsignIs.IsMatch(text)) cuts[0] = new Span(PauseBefore(samples, cuts[0].Start), cuts[0].End);
            return cuts.ToArray();
        }

        /// <summary>
        /// Where the sentence that reaches <paramref name="at"/> begins: the end of the longest pause in the two seconds
        /// before, or <paramref name="at"/> itself when there is none.
        /// </summary>
        public static int PauseBefore(float[] samples, int at)
        {
            int from = Math.Max(0, at - LookBack), to = Math.Min(at - LookEnd, samples.Length - Window);
            int best = 0, bestEnd = at, run = 0;
            // steps of half a window: fine enough for a pause ten times as long
            for (int i = from; i <= to; i += Window / 2)
            {
                double sum = 0;
                for (int k = i; k < i + Window; k++) sum += samples[k] * samples[k];
                run = Math.Sqrt(sum / Window) < Quiet ? run + Window / 2 : 0;
                if (run >= Pause && run > best) { best = run; bestEnd = i; }
            }
            return bestEnd;
        }

        /// <summary>The longest stretch of complete silence, where a silent callsign was put between two recordings.</summary>
        public static Span Silence(float[] samples)
        {
            int start = 0, length = 0, from = 0;
            for (int i = 0; i <= samples.Length; i++)
            {
                if (i < samples.Length && samples[i] == 0f) continue;
                if (i - from > length) { start = from; length = i - from; }
                from = i + 1;
            }
            return new Span(start, start + length);
        }

        /// <summary>The recording without <paramref name="cuts"/> (in order, not overlapping).</summary>
        public static float[] Cut(float[] samples, IReadOnlyList<Span> cuts)
        {
            var kept = new List<float>(samples.Length);
            int at = 0;
            foreach (Span cut in cuts)
            {
                Keep(kept, samples, at, cut.Start);
                if (cut.Start > 0 && cut.End < samples.Length) kept.AddRange(new float[Gap]);
                at = cut.End;
            }
            Keep(kept, samples, at, samples.Length);
            while (kept.Count < Shortest) kept.Add(0f);
            return kept.ToArray();
        }

        private static void Keep(List<float> kept, float[] samples, int from, int to)
        {
            int count = to - from, edge = Math.Min(Fade, count / 2);
            for (int i = 0; i < count; i++)
            {
                // the recording's own first and last samples stay as they are
                float gain = 1f;
                if (from > 0 && i < edge) gain = (float)i / edge;
                if (to < samples.Length && count - 1 - i < edge) gain = Math.Min(gain, (float)(count - 1 - i) / edge);
                kept.Add(samples[from + i] * gain);
            }
        }

        /// <summary>
        /// A caption without your callsign, matching what is left of the recording. <paramref name="slot"/> is your number
        /// in the flight (1 for Falcon 1-1), so the others in a co-op game keep theirs.
        /// </summary>
        public static string Caption(string text, int slot)
        {
            if (string.IsNullOrEmpty(text) || slot < 1 || text.IndexOf("Falcon", StringComparison.OrdinalIgnoreCase) < 0) return text;
            string you = $@"\bFalcon (?:one[- ]{Number(slot).Replace("-", "[- ]")}|1-{slot})\b(?!-)";
            string s = Regex.Replace(text, $@"{you} is inbound to support\. (?={you}, you're)", "", Options);
            s = Regex.Replace(s, $@"\s*[^.!?]*\b{you} is inbound\. Falcon, keep [^.!?]*[.!?]", "", Options);
            s = Regex.Replace(s, $@"[,.] your callsign is {you}\.", ".", Options);
            s = Regex.Replace(s, $@"(^|[.!?]\s+){you}[,.!]\s+(\w)", m => m.Groups[1].Value + m.Groups[2].Value.ToUpperInvariant(), Options);
            s = Regex.Replace(s, $@"(?<!traffic ahead), {you}(?=[.,!?])", "", Options).Trim();
            return s.Length == 0 ? text : s;
        }

        private static readonly string[] Small =
        {
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen",
            "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"
        };
        private static readonly string[] Tens = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };

        private static string Number(int n) =>
            n < 20 ? Small[n] : n > 99 ? n.ToString() : Tens[n / 10] + (n % 10 == 0 ? "" : "-" + Small[n % 10]);
    }
}

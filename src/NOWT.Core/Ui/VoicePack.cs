using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace NOWT
{
    /// <summary>
    /// A pack of recorded radio lines for NO Aces High's squadrons, and who says which line in whose voice (no Unity
    /// types, so it is unit tested). The pack's index is a text file with one recording a line, four fields apart by
    /// tabs: squadron, speaker, sound file, and the line as the mod writes it.
    ///
    /// The squadron is a hand-made squadron's name, or "*" for the lines every generated squadron shares. The speaker is
    /// a pilot's callsign ("Wolf 1"; "Remora*" for every callsign that starts so), "-" for a controller, or, under "*",
    /// a voice from the pool: "m1", "m2", "f1", "f2", a man's or a woman's, the 1s also with the lines only a leader
    /// has. The line keeps the mod's placeholders ("{target}"), which stand for anything. A "#women" line lists the
    /// first names that get a woman's voice; a "#radio" line says the recordings already sound like a radio. Other "#" lines and lines that don't parse are skipped.
    /// </summary>
    internal sealed class VoicePack
    {
        /// <summary>The squadron field of the lines all generated squadrons share.</summary>
        public const string Shared = "*";

        /// <summary>The speaker field of a controller's line.</summary>
        public const string Controller = "-";

        internal sealed class Line
        {
            public string Squadron, Speaker, File;
            private Regex text;
            private string template;

            public Line(string squadron, string speaker, string file, string template)
            {
                Squadron = squadron;
                Speaker = speaker;
                File = file;
                this.template = template;
            }

            /// <summary>This recording says that line, whatever names the mod put in it.</summary>
            public bool Says(string line) => (text ??= Pattern(template)).IsMatch(line);

            private static Regex Pattern(string template) => new Regex(
                "^" + Regex.Replace(Regex.Escape(template.Trim()), @"\\\{[A-Za-z]+\}", ".*") + "$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        public readonly List<Line> Lines = new List<Line>();
        /// <summary>The recordings already sound like a radio, so they need no filter on top.</summary>
        public bool HasRadioEffect { get; private set; }

        private readonly HashSet<string> women = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static VoicePack Parse(IEnumerable<string> index)
        {
            var pack = new VoicePack();
            foreach (string row in index)
            {
                string[] f = row.Split('\t');
                if (f[0] == "#women" && f.Length > 1)
                    foreach (string name in f[1].Split(',')) pack.women.Add(name.Trim());
                if (f[0].Trim() == "#radio") pack.HasRadioEffect = true;
                if (row.StartsWith("#", StringComparison.Ordinal) || f.Length != 4) continue;
                if (Array.TrueForAll(f, x => x.Trim().Length > 0)) pack.Lines.Add(new Line(f[0].Trim(), f[1].Trim(), f[2].Trim(), f[3]));
            }
            return pack;
        }

        /// <summary>The hand-made squadron has recordings of its own.</summary>
        public bool Has(string squadron) => squadron != Shared && Lines.Exists(l => Same(l.Squadron, squadron));

        /// <summary>
        /// Voices from the pool for a generated squadron's pilots, in their order: the leader gets a 1, the others
        /// take turns between the voices their first names allow, starting with the 2s, so neighbours differ.
        /// </summary>
        public string[] Cast(IList<string> pilotNames, int leader)
        {
            var voices = new string[pilotNames.Count];
            int men = 0, others = 0;
            for (int i = 0; i < voices.Length; i++)
            {
                string first = (pilotNames[i] ?? "").Trim().Split(' ')[0];
                bool woman = women.Contains(first);
                int turn = i == leader ? 1 : woman ? others++ : men++;
                voices[i] = (woman ? "f" : "m") + (turn % 2 == 0 ? "2" : "1");
            }
            return voices;
        }

        /// <summary>
        /// The recordings that fit a spoken line, best first by kind: the speaker's own from their squadron, a
        /// controller's, then the pool's in the voice the speaker was cast in. A pilot of a squadron with its own
        /// recordings never borrows a pool voice, and nobody speaks in another pilot's. Empty when none fits.
        /// </summary>
        public List<Line> For(string squadron, string speaker, string voice, string line)
        {
            var fits = new List<Line>();
            if (string.IsNullOrWhiteSpace(line)) return fits;
            string said = line.Trim();
            bool own = squadron != null && Has(squadron);
            if (own) fits = Lines.FindAll(l => Same(l.Squadron, squadron) && (l.Speaker == Controller || Is(l.Speaker, speaker)) && l.Says(said));
            if (fits.Count > 0) return fits;
            return Lines.FindAll(l => l.Squadron == Shared && (l.Speaker == Controller || (!own && l.Speaker == voice)) && l.Says(said));
        }

        /// <summary>
        /// The recordings a squadron with these pilots can use at all: its own and the controllers', and for a generated
        /// one the pool's voices that its pilots' names allow. The rest needn't be loaded. In the order to load them: the
        /// controllers' first, because a controller announces the squadron, then as the index has them.
        /// </summary>
        public List<Line> Needed(string squadron, IEnumerable<string> pilotNames)
        {
            bool own = squadron != null && Has(squadron);
            var kinds = own ? new HashSet<char>() : new HashSet<char>(Cast(new List<string>(pilotNames), 0).Select(v => v[0]));
            return Lines.FindAll(l => l.Squadron == Shared
                ? l.Speaker == Controller || kinds.Contains(l.Speaker[0])
                : own && Same(l.Squadron, squadron)).OrderBy(l => l.Speaker == Controller ? 0 : 1).ToList();
        }

        private static bool Is(string pattern, string callsign)
        {
            if (string.IsNullOrEmpty(callsign)) return false;
            return pattern.EndsWith("*", StringComparison.Ordinal)
                ? callsign.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.OrdinalIgnoreCase)
                : Same(pattern, callsign);
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}

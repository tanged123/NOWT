using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace NOWT
{
    /// <summary>
    /// Which aircraft are variants of one airframe, so the hangar can show them as one tile (game-free, unit tested).
    /// Aircraft with the same letters and number belong together whichever mod they come from: an F-16M and an F-16XL
    /// are the "F-16" family without being listed anywhere, and so would an F-15C and an F-15EX be. Relatives with
    /// another designation are in the table below, or in the modpack's records. The player's own list comes before all.
    /// </summary>
    internal static class AircraftFamilies
    {
        /// <summary>What the player's list says for an aircraft that keeps a tile of its own.</summary>
        public const string Alone = "none";

        /// <summary>
        /// Relatives whose letters or number differ: designation, then the family it belongs to. One of another type stands
        /// alone under its own, though it is built on the same airframe: the B-75, BG-280 and KRB-67 bombers, the FQ-20 drone.
        /// </summary>
        private static readonly Dictionary<string, string> Relatives = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["E/F-20"] = "FS-20",
            ["AC-75"] = "C-75", ["KC-75"] = "C-75",
            ["AH-90"] = "UH-90" // the Super Ibis is built on the Ibis
        };

        /// <summary>
        /// What sets a variant apart, for the ones whose name doesn't say (their mods call every one "Vortex" or "Ifrit").
        /// </summary>
        private static readonly Dictionary<string, string> Notes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["FS-20"] = "Original VTOL", ["FS-20A"] = "Runway, more fuel", ["FS-20AHS"] = "Runway, tailplanes", ["FS-20B"] = "Original VTOL", ["FS-20C"] = "Carrier, wide wing",
            ["FS-20CHS"] = "Carrier, tailplanes", ["FS-20T"] = "Delta wing VTOL", ["FS-20NA"] = "Night attack", ["FS-20E"] = "Twin engine, two seats",
            ["FS-20EX"] = "More thrust, two seats", ["E/F-20G"] = "Electronic warfare", ["FQ-20A"] = "Unmanned",
            ["KR-67"] = "Original", ["KR-67A"] = "Original", ["KR-67B"] = "Two seats", ["KR-67NG"] = "Tailless", ["KRB-67A"] = "Delta wing", ["KRB-67B"] = "Delta, two seats",
            ["KR-67U"] = "Unmanned", ["KR-67-X2"] = "Swing wing, two seats", ["KR-67EKT"] = "Forward-swept wing", ["KR-67Z"] = "Scramjet",
            ["C-75"] = "Original", ["C-75V"] = "VTOL", ["C-75S"] = "Fast transport", ["AC-75"] = "Gunship", ["KC-75"] = "Tanker"
        };

        /// <summary>Letters (T/A, FS), then a number, then whatever marks the variant. The hyphen may be missing ("YAL1").</summary>
        private static readonly Regex Pattern = new Regex(@"(?<![A-Za-z0-9/-])([A-Za-z]+(?:/[A-Za-z]+)?)[- ]?(\d+)", RegexOptions.CultureInvariant);

        /// <summary>The designation without its variant: "KR-67-X2" is "KR-67", "Alkyon AB-4" is "AB-4". Null without one ("Rafale M").</summary>
        public static string Designation(string s)
        {
            Match m = Pattern.Match(s ?? "");
            return m.Success ? $"{m.Groups[1].Value.ToUpperInvariant()}-{m.Groups[2].Value}" : null;
        }

        /// <summary>The family an aircraft belongs to, or null for one that has no designation or stands alone.</summary>
        /// <param name="recorded">The family that the modpack's records give it, or null.</param>
        public static string Of(string code, string name, IReadOnlyDictionary<string, string> own = null, string recorded = null)
        {
            if (own != null && AircraftGroups.Find(own, code, name, out string family)) return family == Alone ? null : family;
            if (!string.IsNullOrEmpty(recorded)) return recorded;
            string designation = Designation(code) ?? Designation(name);
            return designation != null && Relatives.TryGetValue(designation, out family) ? family : designation;
        }

        /// <summary>
        /// The families of a list's aircraft. One that goes by its designation joins the recorded family of an aircraft with
        /// the same one: the player's "Su-27 = Su-33" puts the Su-27 among the recorded Flankers, where the Su-33 is.
        /// </summary>
        public static string[] OfAll(IReadOnlyList<(string code, string name, string recorded)> aircraft, IReadOnlyDictionary<string, string> own = null)
        {
            var joined = new Dictionary<string, string>();
            foreach ((string code, string name, string recorded) in aircraft)
                if (!string.IsNullOrEmpty(recorded) && Of(code, name) is string designation) joined[designation] = recorded;
            var families = new string[aircraft.Count];
            for (int i = 0; i < families.Length; i++)
            {
                families[i] = Of(aircraft[i].code, aircraft[i].name, own, aircraft[i].recorded);
                if (families[i] != null && joined.TryGetValue(families[i], out string family)) families[i] = family;
            }
            return families;
        }

        /// <summary>
        /// A recorded family's name as a list shows an aircraft, code and quiet words: "MQ-53 Mantis" next to an MQ-53 is
        /// "MQ-53" and "Mantis". One that doesn't begin with the code stays whole.
        /// </summary>
        public static (string name, string rest) Split(string title, string code) =>
            !string.IsNullOrEmpty(code) && title.StartsWith(code + " ", StringComparison.OrdinalIgnoreCase) ? (code, title.Substring(code.Length + 1)) : (title, "");

        /// <summary>
        /// The player's own list, "Su-35 = Su-33, F-16XL = none". A family is named by any member's designation. Parts that
        /// can't be read are left out and added to <paramref name="bad"/>.
        /// </summary>
        public static Dictionary<string, string> Parse(string text, List<string> bad = null)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in (text ?? "").Split(',', ';'))
            {
                string part = raw.Trim();
                if (part.Length == 0) continue;
                int eq = part.LastIndexOf('=');
                string who = eq > 0 ? part.Substring(0, eq).Trim() : "", to = eq > 0 ? part.Substring(eq + 1).Trim() : "";
                bool alone = to.Equals(Alone, StringComparison.OrdinalIgnoreCase);
                string family = alone ? Alone : Of(to, null);
                if (who.Length > 0 && family != null) d[who] = family;
                else bad?.Add(part);
            }
            return d;
        }

        /// <summary>
        /// The member a family goes by: the one whose code is the family's name, or else the first, which is the
        /// cheapest in the game's order. Its group decides where the family's tile stands.
        /// </summary>
        public static int Lead(string family, IReadOnlyList<string> codes)
        {
            for (int i = 0; i < codes.Count; i++)
                if (string.Equals(codes[i], family, StringComparison.OrdinalIgnoreCase)) return i;
            return 0;
        }

        /// <summary>
        /// An aircraft's name without its code, which some mods put last: "F-16M King Viper" and "Skua MR-7" become
        /// "King Viper" and "Skua". Empty when the name is only the code.
        /// </summary>
        public static string WithoutCode(string code, string name)
        {
            code = code ?? "";
            name = name ?? "";
            if (code.Length == 0) return name;
            if (name.StartsWith(code, StringComparison.OrdinalIgnoreCase)) return name.Substring(code.Length).Trim(' ', '-');
            return name.EndsWith(" " + code, StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - code.Length).Trim(' ', '-') : name;
        }

        /// <summary>A few words on a variant: ours if we have them, else what its name adds to its code ("King Viper").</summary>
        public static string Note(string code, string name)
        {
            code = code ?? "";
            if (Notes.TryGetValue(code, out string note)) return note;
            name = name ?? "";
            return WithoutCode(code, name);
        }
    }
}

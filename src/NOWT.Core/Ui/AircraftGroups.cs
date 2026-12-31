using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>The hangar roster's groups, in the order they show.</summary>
    internal enum AircraftGroup { Fighters, Attack, Bombers, Drones, Superheavies, Helicopters, Support, Subs, Superplanes }

    /// <summary>What sorting an aircraft nobody has listed goes by, read from its definition and prefab.</summary>
    internal struct AircraftTraits
    {
        public bool helicopter;         // flies on the game's helicopter autopilot
        public bool cargo;              // tiltwing, cargo ramp or cargo door
        public float antiSurface, antiAir; // the definition's role, 0..1 each
        public float mass;              // kg
        public float maxSpeed;          // m/s
    }

    /// <summary>
    /// Sorts aircraft into the hangar roster's groups (game-free, unit tested). The player's own list comes first, then
    /// what the modpack's records say (ModCompat.ModpackBalance), then the aircraft known by designation, then a guess
    /// from the aircraft's traits, so a new mod's aircraft still lands somewhere sensible. A new aircraft of the modpack
    /// gets its group in the pack's records, not here: the list below is for playing without the pack.
    /// </summary>
    internal static class AircraftGroups
    {
        public const int Count = 9;

        /// <summary>A bomber rather than an attack aircraft from this mass up (kg).</summary>
        private const float BomberMass = 30000f;

        /// <summary>Slower than this (m/s) and without a role of its own: an attack aircraft, not a fighter.</summary>
        private const float FighterSpeed = 250f;

        private static readonly Dictionary<string, AircraftGroup> Known = Table(
            (AircraftGroup.Fighters, "FS-3 FS-12 FS-20 FS-41 KR-33 KR-44 KR-67 F-16 F-22 F-99 FR-80 MIG-21 MIG-29"),
            // the Ace Combat aircraft (Macmillan-Albastru-Electrice) and Project Wingman's Mk.1
            (AircraftGroup.Superplanes, "ADA-01 ADF-01 ADF-11 ADFX-02 ASF-X CFA-44 EA-36 X-02 XFA-27 XFA-33 PW-MK PW-MK1"),
            // light attack and trainers too
            (AircraftGroup.Attack, "CI-22 T/A-30 VT-7 A-19 A-55 OA-27 SB-3 A-10 SU-25 SU-34"),
            (AircraftGroup.Bombers, "SFB-81 AB-4 PB-22 B-52 B-75 BG-280 KRB-67"),
            (AircraftGroup.Drones, "Q-4 FQ-20 FQ-102 FQ-106 QS-46 MS-17"),
            // the giants, whether they carry bombs or cargo: Centurion, Praetor, C-31F, Courier
            (AircraftGroup.Superheavies, "MRB-100 SB-150 C-31 JFD-28"),
            (AircraftGroup.Helicopters, "UH-90 SAH-24 SAH-46 RAH-72 AH-16 AH-31 BT-01 KA-50 KA50 VL-85 SH-52"),
            // transports, gunships, radar, jamming and patrol aircraft, the laser 747
            (AircraftGroup.Support, "VL-49 EW-1 EW-25 C-75 MC-260 E-9 P-5 YAL-1 P-220 P220 MR-7"),
            // the Submarine Pack's boats, which are flown like aircraft: Borei, Ohio, Akula, Columbia, Belgorod
            (AircraftGroup.Subs, "B955 OHIO A941 C826 K329"));

        private static Dictionary<string, AircraftGroup> Table(params (AircraftGroup group, string designations)[] rows)
        {
            var d = new Dictionary<string, AircraftGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
                foreach (string s in row.designations.Split(' ')) d[s] = row.group;
            return d;
        }

        /// <summary>
        /// The group for an aircraft: the player's choice, else the modpack's (<paramref name="packs"/>, null without one),
        /// else the known list, else a guess from its traits.
        /// </summary>
        public static AircraftGroup Of(string code, string name, AircraftTraits traits, IReadOnlyDictionary<string, AircraftGroup> own = null,
            string packs = null)
        {
            if (own != null && Find(own, code, name, out AircraftGroup g)) return g;
            if (packs != null && PackGroup(packs, out g)) return g;
            return Find(Known, code, name, out g) ? g : Guess(traits);
        }

        /// <summary>The pack's headings begin with our names: "Attack and trainers" is Attack.</summary>
        private static bool PackGroup(string heading, out AircraftGroup group)
        {
            for (int i = 0; i < Count; i++)
            {
                group = (AircraftGroup)i;
                if (heading.StartsWith(group.ToString(), StringComparison.Ordinal)) return true;
            }
            group = default;
            return false;
        }

        public static AircraftGroup Guess(AircraftTraits t)
        {
            if (t.helicopter) return AircraftGroup.Helicopters;
            if (t.cargo) return AircraftGroup.Support;
            if (t.antiSurface > 1.5f * t.antiAir) return t.mass >= BomberMass ? AircraftGroup.Bombers : AircraftGroup.Attack;
            bool noRole = t.antiSurface <= 0f && t.antiAir <= 0f;
            return noRole && t.maxSpeed > 0f && t.maxSpeed < FighterSpeed ? AircraftGroup.Attack : AircraftGroup.Fighters;
        }

        /// <summary>
        /// The player's own list, "KR-44 = Attack, F-16M = Fighters". Group names may be cut short ("Heli"). Parts that
        /// can't be read are left out and added to <paramref name="bad"/>.
        /// </summary>
        public static Dictionary<string, AircraftGroup> Parse(string text, List<string> bad = null)
        {
            var d = new Dictionary<string, AircraftGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in (text ?? "").Split(',', ';'))
            {
                string part = raw.Trim();
                if (part.Length == 0) continue;
                int eq = part.LastIndexOf('=');
                string who = eq > 0 ? part.Substring(0, eq).Trim() : "";
                if (who.Length > 0 && GroupNamed(part.Substring(eq + 1).Trim(), out AircraftGroup g)) d[who] = g;
                else bad?.Add(part);
            }
            return d;
        }

        private static bool GroupNamed(string s, out AircraftGroup group)
        {
            group = default;
            if (s.Length < 3) return false;
            for (int i = 0; i < Count; i++)
            {
                group = (AircraftGroup)i;
                if (group.ToString().StartsWith(s, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>The entry with the longest designation that the aircraft's code or name has.</summary>
        internal static bool Find<T>(IReadOnlyDictionary<string, T> list, string code, string name, out T found)
        {
            found = default;
            int best = 0;
            foreach (KeyValuePair<string, T> e in list)
                if (e.Key.Length > best && (Has(code, e.Key) || Has(name, e.Key))) { best = e.Key.Length; found = e.Value; }
            return best > 0;
        }

        /// <summary>
        /// "F-16" fits "F-16M King Viper" (a variant) but not "F-161": no further digit may follow. A maker's name may
        /// come first ("Alkyon AB-4").
        /// </summary>
        private static bool Has(string s, string designation)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = s.IndexOf(designation, StringComparison.OrdinalIgnoreCase); i >= 0;
                 i = s.IndexOf(designation, i + 1, StringComparison.OrdinalIgnoreCase))
            {
                int end = i + designation.Length;
                if ((i == 0 || s[i - 1] == ' ') && (end == s.Length || !char.IsDigit(s[end]))) return true;
            }
            return false;
        }
    }
}

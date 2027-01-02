using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace NOWT
{
    /// <summary>A heading of the encyclopedia's list, and the shorter text on its filter button.</summary>
    internal readonly struct UnitGroup
    {
        public readonly string heading, filter;
        public UnitGroup(string heading, string filter = null) { this.heading = heading; this.filter = filter ?? heading; }
    }

    /// <summary>Where a unit stands in the encyclopedia: its group's place in the category's list, and what it is in plain words.</summary>
    internal readonly struct UnitKind
    {
        public readonly int group;
        public readonly string label;
        public UnitKind(int group, string label) { this.group = group; this.label = label; }
    }

    /// <summary>What the game knows about a missile or bomb that says what it is for.</summary>
    internal struct MunitionTraits
    {
        public bool nuclear, bomb, shell;
        public float antiAir, antiMissile, antiRadar, antiSurface; // the game's own ratings, 0 to 1
        public float range; // m
    }

    /// <summary>
    /// Sorts the encyclopedia's vehicles, ships, buildings and missiles into groups a reader looks for. The modpack
    /// guide's class decides where it has one; otherwise the unit's code or name, then the game's own type, which modded
    /// units often keep from the unit they were copied from. No game or Unity types.
    /// </summary>
    internal static class UnitGroups
    {
        public static readonly UnitGroup[] Vehicles =
        {
            new UnitGroup("ARMOUR"), new UnitGroup("LIGHT VEHICLES AND DRONES", "LIGHT"), new UnitGroup("ARTILLERY AND MISSILES", "ARTILLERY"),
            new UnitGroup("AIR DEFENCE MISSILES", "SAM"), new UnitGroup("AIR DEFENCE GUNS AND LASERS", "AA GUNS"),
            new UnitGroup("RADAR AND FIRE CONTROL", "RADAR"), new UnitGroup("SUPPLY AND ENGINEERS", "SUPPORT"),
        };

        public static readonly UnitGroup[] Ships =
        {
            new UnitGroup("CARRIERS"), new UnitGroup("BATTLESHIPS"), new UnitGroup("CRUISERS"), new UnitGroup("DESTROYERS"),
            new UnitGroup("FRIGATES AND CORVETTES", "FRIGATES"), new UnitGroup("PATROL BOATS", "PATROL"), new UnitGroup("SUBMARINES"),
            new UnitGroup("LANDING AND SUPPLY", "SUPPORT"), new UnitGroup("AIRBORNE CARRIERS", "AIRBORNE"),
        };

        public static readonly UnitGroup[] Buildings =
        {
            new UnitGroup("DEFENCES"), new UnitGroup("RADAR"), new UnitGroup("HANGARS"), new UnitGroup("FACTORIES"),
            new UnitGroup("DEPOTS AND AMMUNITION", "DEPOTS"), new UnitGroup("CIVILIAN"),
        };

        public static readonly UnitGroup[] Missiles =
        {
            new UnitGroup("AGAINST AIRCRAFT AND MISSILES", "ANTI-AIR"), new UnitGroup("AGAINST RADARS", "ANTI-RADAR"),
            new UnitGroup("AGAINST GROUND AND SHIPS", "GROUND AND SHIPS"), new UnitGroup("LONG-RANGE STRIKE", "LONG RANGE"),
            new UnitGroup("BOMBS"), new UnitGroup("GUIDED SHELLS", "SHELLS"), new UnitGroup("NUCLEAR"),
        };

        /// <summary>A strike weapon that reaches this far (m) is a long-range one.</summary>
        public const float LongRange = 50000f;

        private static readonly Dictionary<string, int> vehicleClasses = new Dictionary<string, int>
        {
            ["Tank"] = 0, ["Fighting vehicle"] = 0, ["Troop carrier"] = 0, ["Anti-tank"] = 0,
            ["Light vehicle"] = 1, ["Ground drone"] = 1, ["Reconnaissance"] = 1,
            ["Artillery"] = 2, ["Ballistic missiles"] = 2, ["Cruise missiles"] = 2, ["Anti-ship missiles"] = 2, ["Attack drones"] = 2,
            ["Gun emplacement"] = 2, ["Railgun, anti-surface"] = 2,
            ["Radar SAM"] = 3, ["Infrared SAM"] = 3, ["Laser-guided SAM"] = 3, ["Interceptor drones"] = 3,
            ["Air defence gun"] = 4, ["Laser defence"] = 4, ["Railgun, anti-air"] = 4,
            ["Radar"] = 5, ["Fire control"] = 5, ["Railgun fire control"] = 5, ["Jammer"] = 5,
            ["Supply"] = 6, ["Engineer"] = 6,
        };

        // as the pack guide reads them (tools/pack-guide/build.py in the modpack)
        private static readonly Dictionary<string, string> vehicleCodes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SAM R"] = "Radar SAM", ["SAM IR"] = "Infrared SAM", ["AAA"] = "Air defence gun", ["SPAAG"] = "Air defence gun",
            ["AA"] = "Air defence gun", ["LADS"] = "Laser defence", ["RDR"] = "Radar", ["CMD"] = "Fire control",
            ["TBM"] = "Ballistic missiles", ["MLRS"] = "Artillery", ["ARTY"] = "Artillery", ["MBT"] = "Tank",
            ["FRCV"] = "Fighting vehicle", ["IFV"] = "Fighting vehicle", ["APC"] = "Troop carrier", ["AT"] = "Anti-tank",
            ["MRAP"] = "Light vehicle", ["LCV25"] = "Light vehicle", ["CRV"] = "Light vehicle", ["UGV"] = "Ground drone",
            ["CEV"] = "Engineer", ["FUEL"] = "Supply", ["AMMO"] = "Supply", ["TRK"] = "Supply",
        };

        private static readonly Dictionary<string, string> vehicleTypes = new Dictionary<string, string>
        {
            ["TRUCK"] = "Supply", ["UGV"] = "Ground drone", ["LCV"] = "Light vehicle", ["AFV"] = "Fighting vehicle", ["MBT"] = "Tank",
            ["ART"] = "Artillery", ["AAA"] = "Air defence gun", ["IR_SAM"] = "Infrared SAM", ["R_SAM"] = "Radar SAM", ["RDR"] = "Radar",
        };

        /// <param name="guideClass">The pack guide's class, or "".</param>
        /// <param name="code">The unit's short code in the game, such as "SAM R".</param>
        /// <param name="type">The name of the game's VehicleType.</param>
        public static UnitKind Vehicle(string guideClass, string code, string type)
        {
            if (vehicleClasses.TryGetValue(guideClass ?? "", out int group)) return new UnitKind(group, guideClass);
            if (!vehicleCodes.TryGetValue(code ?? "", out string label) && !vehicleTypes.TryGetValue(type ?? "", out label)) label = "Light vehicle";
            return new UnitKind(vehicleClasses[label], label);
        }

        // in this order: a battlecruiser isn't a cruiser, and an escort carrier isn't an escort
        private static readonly (string word, int group, string label)[] shipWords =
        {
            ("submarine", 6, "Submarine"), ("airborne", 8, "Airborne carrier"), ("carrier", 0, "Carrier"), ("battlecruiser", 1, "Battlecruiser"), ("battleship", 1, "Battleship"),
            ("cruiser", 2, "Cruiser"), ("destroyer", 3, "Destroyer"), ("frigate", 4, "Frigate"), ("corvette", 4, "Corvette"),
            ("patrol", 5, "Patrol boat"), ("gunboat", 5, "Patrol boat"), ("attack craft", 5, "Patrol boat"), ("landing", 7, "Landing craft"),
            ("supply", 7, "Supply ship"), ("support", 7, "Support ship"),
        };

        private static readonly Dictionary<string, string> shipTypes = new Dictionary<string, string>
        {
            ["CV"] = "carrier", ["LHA"] = "carrier", ["LFD"] = "landing", ["DDG"] = "destroyer", ["FFG"] = "frigate", ["FFL"] = "corvette",
            ["LC"] = "landing", ["PB"] = "patrol",
        };

        /// <param name="type">The name of the game's ShipType.</param>
        public static UnitKind Ship(string guideClass, string name, string type)
        {
            shipTypes.TryGetValue(type ?? "", out string byType);
            foreach (string text in new[] { guideClass, name, byType })
                foreach ((string word, int group, string label) in shipWords)
                    if (text != null && text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return new UnitKind(group, label);
            return new UnitKind(7, "Ship");
        }

        private static readonly Regex boatArms = new Regex(@"(\d+) VLS\W+(\d+) tubes", RegexOptions.IgnoreCase);

        /// <summary>
        /// The Submarine Pack describes its boats for whoever steers them ("16 VLS • 8 tubes. G surface/dive ..."). Only
        /// computers do here, so this keeps what the boat has and leaves the keys out. Any other text stays as it is.
        /// </summary>
        public static string BoatDescription(string text)
        {
            Match m = boatArms.Match(text ?? "");
            if (!m.Success) return text ?? "";
            string tubes = m.Groups[2].Value + " torpedo tubes";
            return m.Groups[1].Value == "0" ? $"A submarine with {tubes}." : $"A submarine with {m.Groups[1].Value} missile silos and {tubes}.";
        }

        /// <param name="type">The name of the game's BuildingType.</param>
        /// <param name="armed">It has weapons, whatever it was copied from.</param>
        public static UnitKind Building(string type, bool armed)
        {
            if (armed) return new UnitKind(0, "Defence");
            switch (type)
            {
                case "DEF": return new UnitKind(0, "Defence");
                case "RDR": return new UnitKind(1, "Radar");
                case "HGR": return new UnitKind(2, "Hangar");
                case "FAC": return new UnitKind(3, "Factory");
                case "DEP": return new UnitKind(4, "Depot");
                case "AMMO": return new UnitKind(4, "Ammunition");
                default: return new UnitKind(5, "Civilian");
            }
        }

        public static UnitKind Missile(MunitionTraits m)
        {
            if (m.nuclear) return new UnitKind(6, m.bomb ? "Nuclear bomb" : "Nuclear");
            if (m.bomb) return new UnitKind(4, "Bomb");
            if (m.shell) return new UnitKind(5, "Guided shell");
            float air = Math.Max(m.antiAir, m.antiMissile), ground = m.antiSurface;
            if (m.antiRadar > 0f && m.antiRadar > air && m.antiRadar > ground) return new UnitKind(1, "Anti-radar");
            if (air > ground) return new UnitKind(0, "Anti-air");
            return m.range >= LongRange ? new UnitKind(3, "Long-range strike") : new UnitKind(2, "Ground and ships");
        }

        /// <summary>What a weapon is good against, best first: every target it is at least half as good at as at its best.</summary>
        public static string Targets(float antiAir, float antiMissile, float antiSurface, float antiRadar)
        {
            var all = new List<(float rating, string name)>
            {
                (antiAir, "aircraft"), (antiMissile, "missiles"), (antiSurface, "ground and ships"), (antiRadar, "radars")
            };
            float best = 0f;
            foreach ((float rating, string _) in all) best = Math.Max(best, rating);
            if (best <= 0f) return "";
            all.RemoveAll(t => t.rating < best * 0.5f);
            var names = new List<string>();
            while (all.Count > 0) // a stable sort: equal ratings stay in the order above
            {
                int top = 0;
                for (int i = 1; i < all.Count; i++) if (all[i].rating > all[top].rating) top = i;
                names.Add(all[top].name);
                all.RemoveAt(top);
            }
            return string.Join(", ", names);
        }

        /// <summary>The game's short word for how a missile finds its target, in plain ones. Unknown words stay as they are.</summary>
        public static string Guidance(string seeker)
        {
            switch (seeker)
            {
                case "IR": return "Heat seeking";
                case "ARH": return "Its own radar";
                case "SARH": return "The launcher's radar";
                case "ARAD": return "Homes in on radars";
                case "Laser": return "Follows a laser";
                case "INS": return "Flies to a set point";
                case "INS / Opt.": return "Set point, then camera";
                case "Optical": return "Camera";
                default: return seeker ?? "";
            }
        }
    }
}

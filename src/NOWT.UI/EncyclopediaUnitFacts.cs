using System;
using System.Collections.Generic;
using static NOWT.UI.EncyclopediaKit;

namespace NOWT.UI
{
    /// <summary>
    /// The unit page's right side: the figures that matter for its kind, what a launcher needs next to it, its weapons
    /// with their reach and targets, and from the modpack's guide (UnitFacts) where it comes from and what was changed.
    /// </summary>
    internal static partial class EncyclopediaUnits
    {
        /// <summary>
        /// What a missile's or bomb's prefab says about it, worked out as the game's own page does. A modded one may lack
        /// a part; the figures that need it are left out.
        /// </summary>
        private class MissileFigures
        {
            public WeaponInfo info;
            public MunitionTraits traits;
            public string seeker = "";
            public float yield, topSpeed, burnTime; // kg TNT, m/s, s

            private const float NuclearYield = 100000f; // kg; the largest ordinary bomb is far under it, the smallest nuclear one far over

            public static MissileFigures Of(MissileDefinition d)
            {
                var f = new MissileFigures();
                try
                {
                    Missile m = d.unitPrefab != null ? d.unitPrefab.GetComponentInChildren<Missile>() : null;
                    if (m == null) return f;
                    f.info = m.GetWeaponInfo();
                    f.yield = WeaponFacts.Yield(m, f.info != null && f.info.nuclear);
                    var guide = m.GetComponent<MissileSeeker>();
                    if (guide != null) f.seeker = guide.GetSeekerType() ?? "";
                    f.traits.shell = guide is InertialSeekerShell || guide is OpticalSeekerShell;
                    f.traits.nuclear = f.yield >= NuclearYield;
                    if (f.info != null)
                    {
                        RoleIdentity good = f.info.effectiveness;
                        f.traits.nuclear |= f.info.nuclear;
                        f.traits.bomb = f.info.bomb || f.info.glideBomb;
                        f.traits.antiAir = good.antiAir;
                        f.traits.antiMissile = good.antiMissile;
                        f.traits.antiRadar = good.antiRadar;
                        f.traits.antiSurface = good.antiSurface;
                        f.traits.range = f.info.targetRequirements.maxRange;
                    }
                    f.burnTime = m.GetTotalBurnTime();
                    f.topSpeed = m.GetTopSpeed(0f, 0f);
                }
                catch (Exception e) { Plugin.Log.LogInfo($"Encyclopedia: some figures of {d.name} are missing: {e.Message}"); }
                return f;
            }
        }

        private static void ShowFacts()
        {
            sheet.Clear();
            UnitDefinition d = current.def;
            UnitFacts f = current.facts;
            string priceNow = UnitConverter.ValueReading(current.price), priceBefore = f.PriceBefore is float p ? UnitConverter.ValueReading(p) : null;

            var figures = new List<(string, string)> { ("Price", FactSheet.Change(priceBefore, priceNow)) };
            void Add(string key, string value) { if (!string.IsNullOrEmpty(value)) figures.Add((key, value)); }
            if (current.missile != null) AddMissile(Add, (MissileDefinition)d, current.missile);
            else AddUnit(Add, d);
            Add("Length", UnitConverter.DimensionReading(d.length));
            Add("Width", UnitConverter.DimensionReading(d.width));
            Add("Height", UnitConverter.DimensionReading(d.height));
            float y = sheet.Figures(figures, 8f);
            if (current.missile != null)
            {
                y = sheet.Row("Good against", Targets(current.missile.info), y);
                y = sheet.Row("Finds its target by", UnitGroups.Guidance(current.missile.seeker), y);
            }

            if (f.Note.Length > 0)
            {
                y = sheet.Section(current.def is AircraftDefinition ? "WHO SAILS IT" : "TO WORK, IT NEEDS", y); // a submarine's note says who can
                y = sheet.Paragraph(MissionsScreen.Esc(f.Note), y + 4f);
            }
            if (current.missile == null) y = ShowWeapons(y);
            if (f.Known)
            {
                y = sheet.Section("WHERE IT COMES FROM", y);
                y = sheet.Row("Mod", f.Modded ? f.Mod : "None, it is the game's own", y);
                y = sheet.Row(f.Modded ? "Author" : "Studio", f.Author, y);
            }
            if (priceBefore != null || f.Why.Length > 0)
            {
                y = sheet.Section("CHANGED FOR BALANCE", y);
                string text = priceBefore != null ? $"<color=#F2C14E>{FactSheet.ChangeNote("Price", priceBefore, priceNow)}</color> " : "";
                y = sheet.Paragraph(text + MissionsScreen.Esc(f.Why), y + 4f);
            }
            sheet.Finish(y);
        }

        private static void AddMissile(Action<string, string> add, MissileDefinition d, MissileFigures m)
        {
            if (m.traits.range > 0f) add("Range", UnitConverter.DistanceReading(m.traits.range));
            if (m.topSpeed > 0f) add("Top speed", UnitConverter.SpeedReading(m.topSpeed));
            if (m.burnTime > 0f) add("Motor burns for", $"{m.burnTime:0.#} s");
            if (m.yield > 0f) add("Warhead", UnitConverter.YieldReading(m.yield) + " TNT");
            if (d.mass > 0f) add("Weight", UnitConverter.WeightReading(d.mass));
            add("Radar signature", d.radarSize.ToString("0.####"));
        }

        private static void AddUnit(Action<string, string> add, UnitDefinition d)
        {
            Unit unit = UnitToRead(d);
            if (unit is GroundVehicle v) add("Top speed", UnitConverter.SpeedReadingGround(v.GetTopSpeed() / 3.6f));
            if (d is ShipDefinition s && s.shipInfo != null) add("Top speed", UnitConverter.SpeedReading(s.shipInfo.topSpeed / 3.6f));
            var boat = d as AircraftDefinition; // a submarine
            if (boat != null) add("Top speed", UnitConverter.SpeedReading(boat.aircraftInfo.maxSpeed / 3.6f));
            float radar = unit != null && unit.radar != null ? unit.radar.GetRadarRange() : 0f;
            if (radar > 0f) add("Radar range", UnitConverter.DistanceReading(radar));
            if (boat == null) add("Armour tier", d.armorTier.ToString("0.#")); // a boat's is left over from the plane it was made from
            float mass = boat != null ? boat.aircraftInfo.emptyWeight : d.mass;
            if (mass > 0f && !(d is BuildingDefinition)) add("Weight", UnitConverter.WeightReading(mass));
            if (d is VehicleDefinition)
            {
                bool drop = d.IsAirdroppable, sling = d.CanSlingLoad;
                add("Moved by air", drop && sling ? "Airdrop or sling" : drop ? "Airdrop" : sling ? "Sling" : "No");
            }
        }

        /// <summary>The unit that stands there, or its prefab when the game couldn't set it up.</summary>
        private static Unit UnitToRead(UnitDefinition d) =>
            shown != null && shown.definition == d ? shown : d.unitPrefab != null ? d.unitPrefab.GetComponent<Unit>() : null;

        private static string Targets(WeaponInfo w) => w == null ? ""
            : UnitGroups.Targets(w.effectiveness.antiAir, w.effectiveness.antiMissile, w.effectiveness.antiSurface, w.effectiveness.antiRadar);

        /// <summary>One line per weapon, the longest reach first: how many rounds, how far, against what.</summary>
        private static float ShowWeapons(float y)
        {
            var order = new List<WeaponInfo>();
            var rounds = new Dictionary<WeaponInfo, int>();
            void Add(WeaponInfo w, int count)
            {
                if (!rounds.ContainsKey(w)) { rounds[w] = 0; order.Add(w); }
                rounds[w] += count;
            }
            if (current.def is AircraftDefinition boat)
                foreach ((WeaponInfo weapon, int count) in SubHunt.ArmsOf(boat)) Add(weapon, count);
            else
                foreach (WeaponStation s in UnitToRead(current.def)?.weaponStations ?? new List<WeaponStation>())
                    if (s?.WeaponInfo != null) Add(s.WeaponInfo, s.FullAmmo);
            if (order.Count == 0) return y;
            order.Sort((a, b) => b.targetRequirements.maxRange.CompareTo(a.targetRequirements.maxRange));
            y = sheet.Section("WEAPONS", y);
            foreach (WeaponInfo w in order)
            {
                var parts = new List<string>();
                string against = Targets(w);
                if (against.Length > 0) parts.Add(against);
                if (w.targetRequirements.maxRange > 0f) parts.Add(UnitConverter.DistanceReading(w.targetRequirements.maxRange));
                if (rounds[w] > 0) parts.Add("× " + rounds[w]);
                y = sheet.Row(string.IsNullOrEmpty(w.weaponName) ? w.name : w.weaponName, parts.Count > 0 ? string.Join("   ", parts) : "-", y);
            }
            return y;
        }
    }
}

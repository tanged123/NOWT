using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Weapons for an aircraft that isn't there yet, only its definition: what each hardpoint set may carry, what it is to
    /// carry, and the figures that come of it. Nothing is built or mounted, so it costs next to nothing in a running
    /// battle; <see cref="AircraftFitting"/> is the one with a real aircraft.
    /// </summary>
    internal sealed class PrefabFitting
    {
        public readonly AircraftDefinition kind;
        public readonly HardpointSet[] sets;
        public readonly List<WeaponMount>[] options;
        public Loadout.Mount[] mounts;

        /// <summary>0 to 1.</summary>
        public float fuel;

        private readonly float bodyMass, tanks, thrust, power;

        /// <summary>Null when the aircraft has nothing to fit. side and from may be null: then only what fits it counts.</summary>
        public static PrefabFitting For(AircraftDefinition kind, FactionHQ side = null, Airbase from = null)
        {
            Aircraft a = kind != null && kind.unitPrefab != null ? kind.unitPrefab.GetComponent<Aircraft>() : null;
            HardpointSet[] sets = a != null && a.weaponManager != null ? a.weaponManager.hardpointSets : null;
            return sets != null && sets.Length > 0 ? new PrefabFitting(kind, sets, side, from) : null;
        }

        private PrefabFitting(AircraftDefinition kind, HardpointSet[] sets, FactionHQ side, Airbase from)
        {
            this.kind = kind;
            this.sets = sets;
            options = Array.ConvertAll(sets, s => AircraftFitting.WeaponsFor(s)
                .FindAll(m => WeaponChecker.MountAllowedHQ(m, side) && WeaponChecker.MountAllowedAirbase(m, from)));
            mounts = new Loadout.Mount[sets.Length];
            fuel = kind.aircraftParameters != null ? kind.aircraftParameters.DefaultFuelLevel : 1f;
            foreach (UnitPart p in kind.unitPrefab.GetComponentsInChildren<UnitPart>(true)) bodyMass += p.mass;
            foreach (FuelTank t in kind.unitPrefab.GetComponentsInChildren<FuelTank>(true)) tanks += t.GetCapacity();
            try
            {
                // the engines that sign up with their aircraft once it flies; fans and rotors are driven by these
                foreach (IEngine e in kind.unitPrefab.GetComponentsInChildren<IEngine>(true))
                {
                    if (!(e is Turbofan || e is Turbojet || e is TurbineEngine || e is ConstantSpeedProp)) continue;
                    if (e is IThrustSource t) thrust += t.GetMaxThrust();
                    if (e is IPowerSource p) power += p.GetMaxPower();
                }
                if (kind.unitPrefab.TryGetComponent(out DuctedThrustSystem ducts)) thrust = ducts.GetMaxThrust();
            }
            catch (Exception e) { Plugin.Log.LogInfo($"Weapon picker: {kind.unitName}'s engines have no figures yet: {e.Message}"); }
        }

        public WeaponMount this[int set] => mounts[set].WeaponMount;

        /// <summary>The set whose weapon keeps this one from carrying any, or -1.</summary>
        public int BlockedBy(int set) => FittingRules.BlockedBy(set, Weapons(mounts), NeedsEmpty);

        private IReadOnlyList<byte> NeedsEmpty(int set) => sets[set].precludingHardpointSets;

        private static WeaponMount[] Weapons(Loadout.Mount[] of) => Array.ConvertAll(of, m => m.WeaponMount);

        /// <summary>
        /// Takes a whole loadout. A set drops a weapon it may not carry, or that a weapon on another set rules out;
        /// first is the set that was changed last, whose weapon stays.
        /// </summary>
        /// <param name="allowed">A rule on top of what fits; null for none.</param>
        public void Fit(Loadout.Mount[] want, int first = -1, Func<int, WeaponMount, bool> allowed = null)
        {
            WeaponMount[] settled = FittingRules.Settle(Weapons(want), sets.Length,
                (i, w) => options[i].Contains(w) && (allowed == null || allowed(i, w)), NeedsEmpty, first);
            var now = new Loadout.Mount[sets.Length];
            for (int i = 0; i < now.Length; i++) now[i] = settled[i] != null ? want[i].Clone() : Loadout.Mount.Empty;
            mounts = now;
        }

        /// <summary>Puts one weapon, or null for none, on the sets of a row; sets it rules out are emptied.</summary>
        public void Fit(PylonRow row, WeaponMount weapon)
        {
            var want = (Loadout.Mount[])mounts.Clone();
            want[row.first] = Loadout.Mount.FromWeaponMountSafe(weapon);
            if (row.Pair) want[row.second] = Loadout.Mount.FromWeaponMountSafe(weapon);
            Fit(want, row.first);
        }

        public Loadout ToLoadout() => new Loadout(mounts.Select(m => m.Clone()).ToList());

        /// <summary>A loadout with this weapon on the sets of a row and nothing else, to ask its price.</summary>
        public Loadout Only(PylonRow row, WeaponMount weapon)
        {
            var one = new List<Loadout.Mount>();
            for (int i = 0; i < sets.Length; i++)
                one.Add(i == row.first || i == row.second ? Loadout.Mount.FromWeaponMountSafe(weapon) : Loadout.Mount.Empty);
            return new Loadout(one);
        }

        // ---------- saved loadouts ----------

        /// <summary>The weapons of a saved loadout; one the aircraft can't carry any more is left out and counted.</summary>
        public Loadout.Mount[] From(SavedLoadout d, out int missing)
        {
            missing = 0;
            var want = new Loadout.Mount[sets.Length];
            for (int i = 0; i < want.Length && i < d.mounts.Count; i++)
            {
                string name = d.mounts[i] ?? "";
                if (name.Length == 0) continue;
                WeaponMount m = options[i].Find(o => o.name == name);
                if (m == null) { missing++; continue; }
                string units = i < d.cargo.Count ? d.cargo[i] ?? "" : "";
                want[i] = m.Cargo ? new Loadout.Mount(m, new CargoLoad(units.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList()))
                    : new Loadout.Mount(m);
            }
            return want;
        }

        public SavedLoadout ToSaved(string name, IEnumerable<PylonRow> rows)
        {
            var d = new SavedLoadout { name = name, fuel = fuel, value = UnitConverter.ValueReading(Value(mounts)) };
            for (int i = 0; i < sets.Length; i++)
            {
                d.hardpoints.Add(sets[i].name ?? "");
                d.mounts.Add(this[i] != null ? this[i].name : "");
                d.cargo.Add(string.Join(",", Units(mounts[i])));
            }
            List<string> parts = rows.Where(r => this[r.first] != null).Select(r => Describe(mounts[r.first])).ToList();
            parts.Add($"{fuel * 100f:0}% fuel");
            d.summary = string.Join(" · ", parts);
            return d;
        }

        public static string Describe(Loadout.Mount m)
        {
            if (m.WeaponMount == null) return "Empty";
            int units = Units(m).Count;
            return units > 0 ? $"Cargo, {units} {(units == 1 ? "unit" : "units")}" : HangarScreen.Pretty(m.WeaponMount.mountName ?? m.WeaponMount.name);
        }

        private static List<string> Units(Loadout.Mount m) => m.CargoLoad?.CarriedUnits ?? new List<string>();

        public static bool Same(Loadout.Mount[] a, Loadout.Mount[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if (a[i].WeaponMount != b[i].WeaponMount || !Units(a[i]).SequenceEqual(Units(b[i]))) return false;
            return true;
        }

        // ---------- figures ----------

        /// <summary>In millions, as the game prices a loadout.</summary>
        private float Value(IReadOnlyList<Loadout.Mount> of)
        {
            float sum = 0f;
            for (int i = 0; i < sets.Length && i < of.Count; i++)
            {
                if (of[i].WeaponMount == null) continue;
                sum += WeaponChecker.GetMountCost(of[i].WeaponMount, sets[i]);
                foreach (string key in Units(of[i]))
                    if (Encyclopedia.Lookup.TryGetValue(key, out UnitDefinition u)) sum += u.value;
            }
            return sum;
        }

        public float Value(Loadout of) => Value(of.mounts);

        /// <summary>Weapons and cargo, in kilograms.</summary>
        public float Load
        {
            get
            {
                float sum = 0f;
                for (int i = 0; i < sets.Length; i++)
                {
                    WeaponMount m = this[i];
                    if (m == null) continue;
                    sum += sets[i].hardpoints.Count * (m.emptyMass + (m.info != null && !m.Cargo ? m.info.massPerRound * m.ammo : 0f));
                    foreach (string key in Units(mounts[i]))
                        if (Encyclopedia.Lookup.TryGetValue(key, out UnitDefinition u)) sum += u.mass;
                }
                return sum;
            }
        }

        public string Rcs
        {
            get
            {
                float sum = kind.radarSize;
                for (int i = 0; i < sets.Length; i++) if (this[i] != null) sum += sets[i].hardpoints.Count * this[i].RCS;
                return sum.ToString("0.0###");
            }
        }

        /// <summary>Thrust to weight, or power to weight for a propeller or rotor, with the tanks at <see cref="fuel"/>.</summary>
        public string Push(out bool byPower)
        {
            float mass = bodyMass + tanks * fuel + Load;
            byPower = power > 0f;
            if (mass <= 0f) return "-";
            if (byPower) return UnitConverter.PowerToWeightReading(power * 0.001f / mass);
            return thrust > 0f ? (thrust / (mass * 9.81f)).ToString("0.00") : "-";
        }
    }
}

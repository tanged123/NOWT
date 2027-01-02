using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// The groups of the cargo panel's list, in the order they stand in: soldiers first, since a transport carries them most
    /// and they are the lightest. They are coarser than the encyclopedia's (<see cref="UnitGroups"/>), which decides about
    /// every vehicle that isn't named here. No game or Unity types.
    /// </summary>
    internal static class CargoGroups
    {
        public const int Infantry = 0, Armour = 1, Light = 2, Artillery = 3, AirDefence = 4, Supply = 5, Containers = 6;

        public static readonly string[] Names =
        {
            "Infantry", "Armour", "Light vehicles", "Artillery", "Air defence", "Supply", "Containers",
        };

        /// <summary>UnitGroups.Vehicles, one by one: armour, light, artillery, SAM, AA guns, radar, supply.</summary>
        private static readonly int[] ofVehicles = { Armour, Light, Artillery, AirDefence, AirDefence, AirDefence, Supply };

        /// <summary>Classes of the pack guide that the encyclopedia has no group of its own for and lists as light vehicles.</summary>
        private static readonly Dictionary<string, int> guideClasses = new Dictionary<string, int>
        {
            ["Gun emplacement"] = Artillery, ["Railgun, anti-surface"] = Artillery, ["Cruise missiles"] = Artillery,
            ["Anti-ship missiles"] = Artillery, ["Attack drones"] = Artillery,
            ["Railgun, anti-air"] = AirDefence, ["Railgun fire control"] = AirDefence, ["Interceptor drones"] = AirDefence,
        };

        // The NO Infantry mod: its squads and what they set up are vehicles to the game, without a type of their own.
        private const string Squad = "LEO_INF_", FieldGun = "LEO_FIELD_";
        private static readonly Dictionary<string, int> fieldUnits = new Dictionary<string, int>
        {
            ["LEO_FIELD_AA23"] = AirDefence, ["LEO_FIELD_HMG127"] = AirDefence, // a 20 mm PIVADS, whatever its key says
            ["LEO_FIELD_HOWITZER155"] = Artillery, ["LEO_AMMO_CACHE"] = Supply,
        };

        /// <param name="key">The unit's key in the game.</param>
        /// <param name="vehicle">False for containers and pallets, which don't drive.</param>
        /// <param name="guideClass">The pack guide's class, or "".</param>
        /// <param name="code">The unit's short code in the game.</param>
        /// <param name="type">The name of the game's VehicleType.</param>
        public static int Of(string key, bool vehicle, string guideClass, string code, string type)
        {
            key = key ?? "";
            if (fieldUnits.TryGetValue(key, out int group)) return group;
            if (key.StartsWith(Squad, StringComparison.Ordinal) || key.StartsWith(FieldGun, StringComparison.Ordinal)) return Infantry;
            if (guideClasses.TryGetValue(guideClass ?? "", out group)) return group;
            return vehicle ? ofVehicles[UnitGroups.Vehicle(guideClass, code, type).group] : Containers;
        }
    }
}

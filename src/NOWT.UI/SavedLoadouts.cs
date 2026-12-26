using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>One saved loadout, one JSON file next to our DLLs ("Loadout - CI-22 Cricket - Ground strike.json").</summary>
    [Serializable]
    internal class SavedLoadout
    {
        public int version = 1;
        public string name = "";
        public string aircraft = "";      // the aircraft's asset name: only that aircraft lists the file
        public string aircraftName = "";  // its display name, for people reading the file
        public List<string> hardpoints = new List<string>(); // per hardpoint set, in the game's order
        public List<string> mounts = new List<string>();     // the fitted mount's asset name per set, "" = empty
        public string livery = "";
        public float fuel = -1f;
        public int flares = -1, chaff = -1, decoys = -1;   // CNO-EVIL's counts, -1 = not saved
        public string value = "", summary = "";
        [NonSerialized] public string path;
    }

    /// <summary>
    /// The saved loadouts' files. The hangar and the encyclopedia both list, save and delete them, so one saved in either
    /// place is offered in the other.
    /// </summary>
    internal static class SavedLoadouts
    {
        private const string FilePrefix = "Loadout - ";

        /// <summary>Goes up with every change, so a screen knows when to read its list again.</summary>
        public static int Version { get; private set; }

        private static string Dir => Path.GetDirectoryName(typeof(SavedLoadouts).Assembly.Location);

        /// <summary>The aircraft's saved loadouts by name. A file that can't be read is logged and left out.</summary>
        public static List<SavedLoadout> Read(AircraftDefinition def)
        {
            var saved = new List<SavedLoadout>();
            if (def == null) return saved;
            try
            {
                foreach (string file in Directory.GetFiles(Dir, FilePrefix + "*.json"))
                {
                    try
                    {
                        var d = JsonUtility.FromJson<SavedLoadout>(File.ReadAllText(file));
                        if (d == null || d.aircraft != def.name) continue;
                        d.path = file;
                        saved.Add(d);
                    }
                    catch (Exception e) { Plugin.Log.LogWarning($"Saved loadout {Path.GetFileName(file)} can't be read: {e.Message}"); }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Saved loadouts: {e.Message}"); }
            saved.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            return saved;
        }

        /// <summary>Saves a loadout for this aircraft, over an older one of the same name. Throws if the file can't be written.</summary>
        public static void Write(AircraftDefinition def, SavedLoadout d)
        {
            d.aircraft = def.name;
            d.aircraftName = def.unitName ?? def.name;
            string path = FileFor(def, d.name);
            File.WriteAllText(path, JsonUtility.ToJson(d, true));
            Version++;
            Plugin.Log.LogInfo($"Saved loadout '{d.name}' for {def.name} to {path}");
        }

        /// <summary>Throws if the file can't be deleted.</summary>
        public static void Delete(SavedLoadout d)
        {
            Version++; // also when it fails: the file may be gone already
            File.Delete(d.path);
        }

        /// <summary>
        /// The file to save this loadout in. The same name replaces the old one, but two names can clean up to one file
        /// name ("CAS/SEAD" and "CAS_SEAD"): then the second gets a number instead of overwriting the first.
        /// </summary>
        private static string FileFor(AircraftDefinition def, string name)
        {
            string raw = $"{FilePrefix}{def.unitName ?? def.name} - {name}";
            foreach (char c in Path.GetInvalidFileNameChars()) raw = raw.Replace(c, '_');
            string path = Path.Combine(Dir, raw + ".json");
            for (int n = 2; HoldsAnother(path, def, name); n++) path = Path.Combine(Dir, $"{raw} ({n}).json");
            return path;
        }

        private static bool HoldsAnother(string path, AircraftDefinition def, string name)
        {
            if (!File.Exists(path)) return false;
            try
            {
                var d = JsonUtility.FromJson<SavedLoadout>(File.ReadAllText(path));
                return d != null && (d.aircraft != def.name || !string.Equals(d.name, name, StringComparison.OrdinalIgnoreCase));
            }
            catch (ArgumentException) { return false; } // not a readable loadout: replace it
        }
    }
}

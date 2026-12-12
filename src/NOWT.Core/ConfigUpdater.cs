using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using HarmonyLib;

namespace NOWT
{
    /// <summary>
    /// Brings a module's .cfg up to date when a new NOWT version runs for the first time.
    /// BepInEx already adds new settings by itself, but a setting the player never touched keeps the old
    /// version's default for ever, and renamed or removed settings stay in the file. On a version change this:
    ///  - moves every setting whose value is still the old version's default to the new default
    ///    (the old defaults are read from the "# Default value:" comments the old version wrote);
    ///  - keeps every value the player changed, and logs where the default moved under it;
    ///  - drops settings this version no longer has;
    ///  - backs the old file up first (name.cfg.vOLD.bak) if anything changed.
    /// Use: var u = ConfigUpdater.Begin(Config, Name); (bind the settings); u.Finish();
    /// Begin must run before the first Bind: binding rewrites the file and its default comments.
    /// </summary>
    internal sealed class ConfigUpdater
    {
        private sealed class OldEntry { public string Default, Value; }

        private static readonly Regex HeaderVersion = new Regex(@"^## Settings file was created by plugin .* v(\S+)\s*$");

        private readonly ConfigFile cfg;
        private readonly string owner, oldText, oldVersion;
        private readonly Dictionary<ConfigDefinition, OldEntry> old = new Dictionary<ConfigDefinition, OldEntry>();

        private ConfigUpdater(ConfigFile cfg, string owner)
        {
            this.cfg = cfg;
            this.owner = owner;
            try
            {
                if (!File.Exists(cfg.ConfigFilePath)) return; // first install: nothing to update
                oldText = File.ReadAllText(cfg.ConfigFilePath);
                oldVersion = Parse(oldText, old);
            }
            catch (Exception e)
            {
                NowtCore.Log.LogWarning($"{owner}: couldn't read the old settings file to update it: {e.Message}");
                oldText = null;
            }
        }

        public static ConfigUpdater Begin(ConfigFile cfg, string owner) => new ConfigUpdater(cfg, owner);

        /// <summary>Reads a BepInEx .cfg: each setting's value and the default written above it. Returns the header's version.</summary>
        private static string Parse(string text, Dictionary<ConfigDefinition, OldEntry> into)
        {
            string version = null, section = null, pendingDefault = null;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("##"))
                {
                    Match m = HeaderVersion.Match(line);
                    if (m.Success && version == null) version = m.Groups[1].Value;
                    continue;
                }
                if (line.StartsWith("# Default value:"))
                {
                    pendingDefault = line.Substring("# Default value:".Length).Trim();
                    continue;
                }
                if (line.StartsWith("#")) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    section = line.Substring(1, line.Length - 2);
                    pendingDefault = null;
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0 || section == null) continue;
                string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                try { into[new ConfigDefinition(section, key)] = new OldEntry { Default = pendingDefault, Value = value }; }
                catch (ArgumentException) { } // a key BepInEx itself would refuse
                pendingDefault = null;
            }
            return version;
        }

        /// <summary>
        /// A setting's value in the file as it was before binding, or null if it wasn't there. Use it to carry a
        /// renamed or replaced setting's choice over, since Finish drops settings that are no longer bound.
        /// </summary>
        public string OldValue(string section, string key)
        {
            try { return old.TryGetValue(new ConfigDefinition(section, key), out OldEntry o) ? o.Value : null; }
            catch (ArgumentException) { return null; }
        }

        public void Finish()
        {
            if (oldText == null || oldVersion == NowtCore.Version) return;
            try { Update(); }
            catch (Exception e) { NowtCore.Log.LogError($"{owner}: updating settings from v{oldVersion} failed: {e}"); }
        }

        private void Update()
        {
            var moved = new List<string>();
            var kept = new List<string>();
            foreach (ConfigDefinition def in cfg.Keys)
            {
                if (!old.TryGetValue(def, out OldEntry o) || o.Default == null) continue; // new setting: BepInEx already wrote its default
                ConfigEntryBase entry = cfg[def];
                Type t = entry.SettingType;
                if (!TryConvert(o.Default, t, out object oldDefault)) continue;
                if (Equals(oldDefault, entry.DefaultValue)) continue; // default didn't change
                string name = $"[{def.Section}] {def.Key}";
                string newDefault = TomlTypeConverter.ConvertToString(entry.DefaultValue, t);
                if (Equals(entry.BoxedValue, oldDefault))
                {
                    entry.BoxedValue = entry.DefaultValue;
                    moved.Add($"{name}: {o.Default} -> {newDefault}");
                }
                else
                {
                    kept.Add($"{name}: kept your {TomlTypeConverter.ConvertToString(entry.BoxedValue, t)} (default {o.Default} -> {newDefault})");
                }
            }

            var orphans = AccessTools.Property(typeof(ConfigFile), "OrphanedEntries")?.GetValue(cfg, null) as Dictionary<ConfigDefinition, string>;
            var removed = new List<string>();
            if (orphans != null)
            {
                foreach (KeyValuePair<ConfigDefinition, string> kv in orphans) removed.Add($"[{kv.Key.Section}] {kv.Key.Key} = {kv.Value}");
                orphans.Clear();
            }

            string from = oldVersion ?? "an older version";
            if (moved.Count > 0 || removed.Count > 0)
            {
                string backup = $"{cfg.ConfigFilePath}.v{oldVersion ?? "old"}.bak";
                try { File.WriteAllText(backup, oldText); }
                catch (Exception e) { NowtCore.Log.LogWarning($"{owner}: couldn't back up old settings to {backup}: {e.Message}"); }
                NowtCore.Log.LogInfo($"{owner}: settings updated from {from} to {NowtCore.Version} (old file kept as {Path.GetFileName(backup)}).");
            }
            else
            {
                NowtCore.Log.LogInfo($"{owner}: settings checked after update from {from} to {NowtCore.Version}; nothing to change.");
            }
            foreach (string s in moved) NowtCore.Log.LogInfo($"  new default {s}");
            foreach (string s in kept) NowtCore.Log.LogInfo($"  {s}");
            foreach (string s in removed) NowtCore.Log.LogInfo($"  removed old setting {s}");

            cfg.Save(); // also stamps the new version in the header, so this runs once per update
        }

        private static bool TryConvert(string s, Type t, out object value)
        {
            try { value = TomlTypeConverter.ConvertToValue(s, t); return true; }
            catch { value = null; return false; }
        }
    }
}

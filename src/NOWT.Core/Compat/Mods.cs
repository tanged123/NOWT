using System;
using System.IO;
using BepInEx;
using BepInEx.Bootstrap;

namespace NOWT
{
    /// <summary>
    /// Finds other BepInEx plugins NOWT works with. Look a plugin up in a mission (or later), not in Awake:
    /// by then every plugin has loaded, whatever the load order.
    /// </summary>
    internal static class Mods
    {
        /// <summary>
        /// The loaded plugin whose GUID, display name or DLL file name matches any of the given names
        /// (case-insensitive), or null. Several names, so a mod that renames one in an update is still found.
        /// </summary>
        public static PluginInfo Find(params string[] names)
        {
            try
            {
                foreach (var kv in Chainloader.PluginInfos)
                {
                    PluginInfo info = kv.Value;
                    string file = info?.Location != null ? Path.GetFileNameWithoutExtension(info.Location) : null;
                    foreach (string n in names)
                    {
                        if (string.Equals(kv.Key, n, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(info?.Metadata?.Name, n, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(file, n, StringComparison.OrdinalIgnoreCase))
                            return info;
                    }
                }
            }
            catch (Exception e) { NowtCore.Log.LogWarning($"Mod lookup failed: {e.Message}"); }
            return null;
        }
    }
}

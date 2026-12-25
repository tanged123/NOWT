using System;
using System.Reflection;

namespace NOWT
{
    /// <summary>
    /// Finds other mods' types by full name. AccessTools.TypeByName lists every type of every loaded
    /// assembly on each call, and twice when the mod isn't installed: with a large mod list NOWT's own
    /// lookups added about 15 seconds to the game's start. Asking each assembly for the name is a hash lookup.
    /// </summary>
    public static class LoadedTypes
    {
        /// <summary>The type with this full name (namespace included), or null when no loaded assembly has it.</summary>
        public static Type Find(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, throwOnError: false);
                if (type != null) return type;
            }
            return null;
        }
    }
}

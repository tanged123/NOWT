using System;
using System.Reflection;
using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>
    /// Mirage weaves each RPC's body into a method named UserCode_&lt;Rpc&gt;_&lt;hash&gt;, and the hash
    /// changes between game builds (0.35 renamed them all), so find it by name prefix.
    /// </summary>
    internal static class MirageRpc
    {
        public static MethodBase UserCode(Type type, string rpc)
        {
            string prefix = "UserCode_" + rpc + "_";
            foreach (MethodInfo m in AccessTools.GetDeclaredMethods(type))
                if (m.Name.StartsWith(prefix, StringComparison.Ordinal)) return m;
            Plugin.Log.LogWarning($"Can't find {type.Name}.{rpc}'s body; that patch is off.");
            return null;
        }
    }
}

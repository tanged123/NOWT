using System.Reflection;
using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>
    /// Keeps mods that add units of their own to every match out of the main menu's world. The Submarine Pack sends each
    /// side two boats, which nobody sees there and whose missiles can be nuclear.
    /// </summary>
    internal static class MenuQuiet
    {
        private static bool installed;

        /// <summary>Once, before the first menu world: by then every plugin is loaded, whatever the order.</summary>
        public static void Install()
        {
            if (installed) return;
            installed = true;
            System.Type director = LoadedTypes.Find("Akula941.FactionSubDirector");
            if (director == null) return; // not installed
            MethodInfo launch = AccessTools.Method(director, "SpawnPairForFaction");
            if (launch == null)
            {
                Plugin.Log.LogWarning("Main menu world: the Submarine Pack launches its boats another way now, they may show up behind the menu.");
                return;
            }
            try { new Harmony(Plugin.Guid + ".menu").Patch(launch, prefix: new HarmonyMethod(typeof(MenuQuiet), nameof(NotBehindTheMenu))); }
            catch (System.Exception e) { Plugin.Log.LogWarning($"Main menu world: can't keep the Submarine Pack's boats out: {e.Message}"); }
        }

        private static bool NotBehindTheMenu() => !NowtCore.MenuWorld;
    }
}

using System;
using System.Reflection;
using HarmonyLib;

namespace NOWT
{
    /// <summary>
    /// Blueprinter loads most aircraft mods while the main menu starts. For that it hosts a small mission of its own and
    /// returns to the menu; when it finds another mission there, it gives up and leaves out everything it was loading.
    /// By reflection only (Blueprinter.Api.CurrentState): without the mod, or with that member renamed, nothing waits.
    /// </summary>
    internal static class BlueprinterCompat
    {
        private static bool bound;
        private static MethodInfo current;
        private static MenuWorldLoad.Mods last = MenuWorldLoad.Mods.Loading;

        /// <summary>Whether it is still loading. Once it has ended the answer stays the same until the game is closed.</summary>
        public static MenuWorldLoad.Mods State()
        {
            if (last != MenuWorldLoad.Mods.Loading) return last;
            try
            {
                if (!bound)
                {
                    bound = true;
                    Type api = LoadedTypes.Find("Blueprinter.Api");
                    current = api == null ? null : AccessTools.PropertyGetter(api, "CurrentState");
                    if (api != null && current == null)
                        NowtCore.Log.LogWarning("Blueprinter: its loading state can't be read (renamed in an update?), so the main menu world doesn't wait for it.");
                }
                last = current == null ? MenuWorldLoad.Mods.Done : MenuWorldLoad.ModsFrom(current.Invoke(null, null)?.ToString());
            }
            catch (Exception e)
            {
                last = MenuWorldLoad.Mods.Done;
                NowtCore.Log.LogWarning($"Blueprinter: its loading state can't be read, so the main menu world doesn't wait for it: {e.Message}");
            }
            return last;
        }
    }
}

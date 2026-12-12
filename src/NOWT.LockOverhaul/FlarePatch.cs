using HarmonyLib;

namespace NOWT.LockOverhaul
{
    /// <summary>
    /// Flares register on the aircraft that fired them through Unit.AddIRSource (IRFlare.LaunchFlare), on every
    /// client, the same hook the game's own IR seeker listens to. The seeker reacts if it is its target.
    /// </summary>
    [HarmonyPatch(typeof(Unit), nameof(Unit.AddIRSource))]
    internal static class FlarePatch
    {
        private static void Postfix(Unit __instance, IRSource source) => Seeker.OnIRSource(__instance, source);
    }
}

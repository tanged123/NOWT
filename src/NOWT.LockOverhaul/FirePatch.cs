using HarmonyLib;
using Rewired;

namespace NOWT.LockOverhaul
{
    /// <summary>
    /// The game polls "Fire" every frame (PilotPlayerState) and fires while it reads true. With a handled
    /// missile selected, Seeker decides what it reads. Low priority so it runs after NOWT-Tweaks' FireGuard
    /// and sees the button only when FireGuard lets it through.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.GetButton), new[] { typeof(string) })]
    internal static class FirePatch
    {
        [HarmonyPriority(Priority.Low)]
        private static void Postfix(string actionName, ref bool __result)
        {
            if (actionName != "Fire") return;
            __result = Seeker.FilterFire(__result);
        }
    }
}

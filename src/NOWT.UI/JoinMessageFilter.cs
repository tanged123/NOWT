using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>Drop the top-left "joined the game", "joined (faction)" and "Disconnected" messages.</summary>
    [HarmonyPatch]
    internal static class JoinMessageFilter
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(MessageManager), nameof(MessageManager.JoinMessage))]
        private static bool Join() => !Plugin.Cfg.HideJoinMessages.Value || ModCompat.UiPlus.OwnsHud;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MessageManager), nameof(MessageManager.DisconnectedMessage))]
        private static bool Disconnected() => !Plugin.Cfg.HideJoinMessages.Value || ModCompat.UiPlus.OwnsHud;

    }

    /// <summary>The faction-join RPC body (Mirage weaves it into a generated name).</summary>
    [HarmonyPatch]
    internal static class JoinFactionMessageFilter
    {
        private static System.Reflection.MethodBase TargetMethod() => MirageRpc.UserCode(typeof(MessageManager), "RpcPlayerJoinFactionMessage");

        private static bool Prepare() => TargetMethod() != null;

        private static bool Prefix() => !Plugin.Cfg.HideJoinMessages.Value || ModCompat.UiPlus.OwnsHud;
    }
}

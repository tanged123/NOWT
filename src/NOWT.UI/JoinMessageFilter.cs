using HarmonyLib;

namespace NOWT.UI
{
    /// <summary>Drop the top-left "joined the game", "joined (faction)" and "Disconnected" messages.</summary>
    [HarmonyPatch]
    internal static class JoinMessageFilter
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(MessageManager), nameof(MessageManager.JoinMessage))]
        private static bool Join() => !Plugin.Cfg.HideJoinMessages.Value || !HudShare.Runs(Plugin.Cfg.KeepFeeds);

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MessageManager), nameof(MessageManager.DisconnectedMessage))]
        private static bool Disconnected() => !Plugin.Cfg.HideJoinMessages.Value || !HudShare.Runs(Plugin.Cfg.KeepFeeds);

        // The faction-join RPC body (Mirage weaves it into this generated name).
        [HarmonyPrefix]
        [HarmonyPatch(typeof(MessageManager), "UserCode_RpcPlayerJoinFactionMessage_156835807")]
        private static bool JoinFaction() => !Plugin.Cfg.HideJoinMessages.Value || !HudShare.Runs(Plugin.Cfg.KeepFeeds);
    }
}

using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>The game's "$X (+$Y)" funds popup: the new HUD's funds counter replaces it.</summary>
    [HarmonyPatch(typeof(AllocationDisplay), nameof(AllocationDisplay.Show))]
    internal static class AllocationDisplayPatch
    {
        private static bool Prefix(AllocationDisplay __instance)
        {
            if (!HudRoot.Visible || !Plugin.Cfg.HudFunds.Value) return true;
            if (__instance.gameObject.activeSelf) __instance.gameObject.SetActive(false);
            return false;
        }
    }

    /// <summary>
    /// The game's "RANK n" / "+1 aircraft" banner, in style B: green B612 Mono with glow, no dark
    /// gradient behind it. Sounds and timing stay the game's.
    /// </summary>
    internal static class RankBanner
    {
        private static readonly AccessTools.FieldRef<KillDisplay, TextMeshProUGUI> RankTextRef =
            AccessTools.FieldRefAccess<KillDisplay, TextMeshProUGUI>("rankText");
        private static readonly AccessTools.FieldRef<KillDisplay, Image> RankBackRef =
            AccessTools.FieldRefAccess<KillDisplay, Image>("rankBackground");

        private static KillDisplay styled;

        internal static void Restyle(KillDisplay kd)
        {
            if (kd == null || kd == styled || !HudRoot.Visible) return;
            var t = RankTextRef(kd);
            var back = RankBackRef(kd);
            if (t == null) return;
            styled = kd;
            t.font = HudB.Font;
            t.fontStyle = FontStyles.Normal;
            t.color = HudB.Ink;
            t.characterSpacing = 4f;
            HudB.Glow(t);
            if (back != null) back.color = new Color(0f, 0f, 0f, 0f);
        }

        internal static bool IsStyled(KillDisplay kd) => kd != null && kd == styled;
    }

    /// <summary>Rank flash: restyle, and skip the game's dark text shadow.</summary>
    [HarmonyPatch(typeof(KillDisplay), "RefreshRankUpTextShadow")]
    internal static class RankShadowPatch
    {
        private static bool Prefix(KillDisplay __instance)
        {
            RankBanner.Restyle(__instance);
            return !RankBanner.IsStyled(__instance);
        }
    }

    /// <summary>"+1 aircraft" flash shares the rank banner.</summary>
    [HarmonyPatch(typeof(KillDisplay), nameof(KillDisplay.FlashNewAircraft))]
    internal static class NewAircraftFlashPatch
    {
        private static void Postfix()
        {
            var kd = SceneSingleton<KillDisplay>.i;
            if (kd != null) RankBanner.Restyle(kd);
        }
    }
}

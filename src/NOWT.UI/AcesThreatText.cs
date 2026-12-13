using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// NO Aces High draws its plain threat gauge (the one used when UI Plus isn't hosting it) with a label style
    /// copied from GUI.skin.label, which word-wraps. Its longer readings ("ACE THREAT · HIGH · ACES MAY LAUNCH")
    /// don't fit the 280 px gauge, so they wrap onto a second line inside a box one line tall and the two lines
    /// overlap. While its ThreatBar.DrawImgui runs, this turns word wrap off on the skin's label style, so the
    /// text stays on one line, centred over the gauge; the skin is put back right after. NO Aces High's own
    /// drawing and settings are otherwise untouched. Off with "NO Aces High Integration" (nowt.core.cfg).
    /// Without NO Aces High (or if the method is renamed) the patch isn't applied.
    /// </summary>
    [HarmonyPatch]
    internal static class AcesThreatText
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = AccessTools.TypeByName("NOAcesHigh.ThreatBar");
            target = t != null ? AccessTools.Method(t, "DrawImgui") : null;
            return target != null;
        }

        private static MethodBase TargetMethod() => target;

        private static void Prefix(out bool? __state)
        {
            __state = null;
            if (!NowtCore.Cfg.AcesHighIntegration.Value) return;
            GUIStyle label = GUI.skin.label;
            __state = label.wordWrap;
            label.wordWrap = false;
        }

        private static void Finalizer(bool? __state)
        {
            if (__state.HasValue) GUI.skin.label.wordWrap = __state.Value;
        }
    }
}

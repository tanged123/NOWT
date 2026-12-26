using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// What Undertow writes at the top of the screen in an aircraft that hunts submarines, where NOWT's weapon cameras are.
    /// • Its notes ("LT-324 away", "Buoy away") become lines of <see cref="GameMessages"/>, under the cameras.
    /// • Its warnings (a magnetic contact, the sonar cable) keep their own look, and move below those lines.
    /// Off with "Game Messages". If an update renames something, Undertow's boxes stay as they were.
    /// </summary>
    internal static class UndertowNotices
    {
        private const float OwnY = 150f, Gap = 8f; // where Undertow starts, on a screen 1080 high
        private const float Seconds = 5f;

        private static Func<object> station;
        private static AccessTools.FieldRef<object, string> notice;
        private static AccessTools.FieldRef<object, float> until;
        private static bool looked;

        /// <summary>Takes a note Undertow is about to draw. Called while the messages show.</summary>
        internal static void Collect()
        {
            if (!looked) Look();
            if (station == null || !GameMessages.Replacing) return;
            object s = station();
            if (!(s as UnityEngine.Object) || Time.unscaledTime >= until(s)) return;
            until(s) = 0f; // Undertow draws it until then
            GameMessages.AddNote(Tidy(notice(s)), Seconds);
        }

        /// <summary>"LT-324 away → ahead 600 m  left 0" to "LT-324 away · ahead 600 m · left 0".</summary>
        internal static string Tidy(string text) => (text ?? "").Replace(" → ", " · ").Replace("  · ", " · ").Replace("  ", " · ");

        private static void Look()
        {
            looked = true;
            Type type = LoadedTypes.Find("Undertow.Display.AswStation");
            if (type == null) return; // not installed
            try
            {
                notice = AccessTools.FieldRefAccess<string>(type, "notice");
                until = AccessTools.FieldRefAccess<float>(type, "noticeUntil");
                MethodInfo instance = AccessTools.PropertyGetter(type, "Instance") ?? throw new MissingMemberException("Instance");
                station = AccessTools.MethodDelegate<Func<object>>(instance);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Undertow's notes stay where Undertow draws them: {e.Message}");
            }
        }

        /// <summary>Its warnings start below the messages instead of on the weapon cameras.</summary>
        [HarmonyPatch]
        internal static class Warnings
        {
            private static MethodBase target;

            private static bool Prepare()
            {
                if (target == null)
                {
                    Type type = LoadedTypes.Find("Undertow.Display.AswStation");
                    target = type != null ? AccessTools.DeclaredMethod(type, "Cues") : null;
                }
                return target != null;
            }

            private static MethodBase TargetMethod() => target;

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
            {
                bool moved = false;
                foreach (CodeInstruction c in code)
                {
                    if (!moved && c.opcode == OpCodes.Ldc_R4 && (float)c.operand == OwnY)
                    {
                        moved = true;
                        c.opcode = OpCodes.Call;
                        c.operand = AccessTools.Method(typeof(Warnings), nameof(Top));
                    }
                    yield return c;
                }
                if (!moved) Plugin.Log.LogWarning("Undertow's sonar warnings may show over the weapon cameras (changed in an update?).");
            }

            private static float Top() =>
                GameMessages.Replacing && Feeds.Visible ? Mathf.Max(GameMessages.Y, GameMessages.Bottom + Gap) : OwnY;
        }
    }
}

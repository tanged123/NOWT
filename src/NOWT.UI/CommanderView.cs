using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The handover between NOWT's screens and an RTS mod's command view (<see cref="ModCompat.GroundControl"/>).
    /// • On the way in, the airbase and hangar screens go before the RTS mod takes the game's map: they had moved the map
    ///   into their own frame, and putting it back later would pull it out of the RTS mod's window.
    /// • The view doesn't open under NOWT's other menus (faction choice, pause, settings): those need an answer first.
    /// • While a NOWT menu is up, nothing of the RTS mod is drawn. The airbase screen's COMMAND button is the way in.
    /// Without an RTS mod no patch is applied.
    /// </summary>
    internal static class CommanderView
    {
        private const string Controller = "GroundControlRts.CommanderModeController";

        private static MethodInfo Find(string method)
        {
            Type t = LoadedTypes.Find(Controller);
            return t != null ? AccessTools.Method(t, method) : null;
        }

        /// <summary>May the command view open now? If so, NOWT's airbase and hangar screens are already gone.</summary>
        private static bool StepAside()
        {
            foreach (Canvas c in MenuMark.Open)
            {
                if (c == null || SpawnScreen.Owns(c) || HangarScreen.Owns(c)) continue;
                Plugin.Log.LogInfo($"The command view stays shut: the menu {c.name} is open.");
                return false;
            }
            SpawnScreen.StepAside();
            HangarScreen.StepAside();
            return true;
        }

        [HarmonyPatch]
        private static class Enter
        {
            private static MethodBase target;
            private static bool Prepare() => (target = Find("Activate")) != null;
            private static MethodBase TargetMethod() => target;
            private static bool Prefix() => !ModCompat.GroundControl.Enabled || ModCompat.GroundControl.CommanderActive || StepAside();
            private static void Finalizer() => ModCompat.GroundControl.Refresh();
        }

        [HarmonyPatch]
        private static class Leave
        {
            private static MethodBase target;
            private static bool Prepare() => (target = Find("Deactivate")) != null;
            private static MethodBase TargetMethod() => target;
            private static void Finalizer() => ModCompat.GroundControl.Refresh();
        }

        [HarmonyPatch]
        private static class Draw
        {
            private static MethodBase target;
            private static bool Prepare() => (target = Find("OnGUI")) != null;
            private static MethodBase TargetMethod() => target;

            private static bool Prefix()
            {
                if (!ModCompat.GroundControl.Enabled) return true;
                return ModCompat.GroundControl.CommanderActive ? !MenuClicks.MenuOpen : !MenuCover.Active;
            }
        }
    }

    /// <summary>
    /// The Mercator's "TNK Tanker orbit" hint sits on a canvas above everything, so <see cref="MenuCover"/> takes it for a
    /// loading curtain. It points at a button of the game's big map, which NOWT's menus hide.
    /// </summary>
    [HarmonyPatch]
    internal static class MercatorTankerHint
    {
        private static MethodBase target;

        private static bool Prepare()
        {
            Type t = LoadedTypes.Find("JP.MercatorVtol.KCService");
            target = t != null ? AccessTools.Method(t, "ShowHint") : null;
            return target != null;
        }

        private static MethodBase TargetMethod() => target;

        // false: the mod then switches the hint's canvas off
        private static bool Prefix(ref bool __result)
        {
            if (!MenuCover.Active && !ModCompat.GroundControl.CommanderActive) return true;
            __result = false;
            return false;
        }
    }
}

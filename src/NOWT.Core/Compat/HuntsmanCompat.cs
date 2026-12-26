using System;
using HarmonyLib;

namespace NOWT
{
    /// <summary>
    /// The FR-80 Huntsman mod adds its towed decoy as a countermeasure named "TOW" whose label tells whether the
    /// decoy is out ("TOW OUT") or has drawn a missile ("TOW CAP"). It writes that label into the game's own
    /// countermeasure box, which NOWT's HUD replaces, so the systems line reads it here.
    ///
    /// By reflection only (EchoStation.Label / Out); a renamed member means the plain "TOW" with one warning.
    /// </summary>
    internal static class HuntsmanCompat
    {
        private const string StationType = "NukeOps.NX.EchoStation";

        private static Type type; // set on the first TOW station seen
        private static Func<Countermeasure, string> label;
        private static Func<Countermeasure, bool> isOut;

        /// <summary>The towed decoy's label and whether it is out; false for every other countermeasure.</summary>
        public static bool Tow(Countermeasure cm, out string text, out bool deployed)
        {
            text = null;
            deployed = false;
            if (cm == null) return false;
            Type t = cm.GetType();
            if (t != type && !Bind(t)) return false;
            if (label == null) return false;
            try
            {
                text = label(cm);
                deployed = isOut(cm);
                return !string.IsNullOrEmpty(text);
            }
            catch (Exception e)
            {
                label = null;
                NowtCore.Log.LogWarning($"FR-80 Huntsman: its towed decoy's state can't be shown: {e.Message}");
                return false;
            }
        }

        private static bool Bind(Type t)
        {
            if (t.FullName != StationType) return false;
            type = t;
            var labelGet = AccessTools.PropertyGetter(t, "Label");
            var outGet = AccessTools.PropertyGetter(t, "Out");
            if (labelGet == null || outGet == null)
            {
                NowtCore.Log.LogWarning("FR-80 Huntsman: its towed decoy's state can't be read (renamed in an update?): the HUD shows TOW only.");
                return true;
            }
            label = cm => (string)labelGet.Invoke(cm, null);
            isOut = cm => (bool)outGet.Invoke(cm, null);
            return true;
        }
    }
}

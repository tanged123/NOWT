using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// NO Aces High has an ace say "I'm hit! Still flying." whenever its health drops, even when the hit has finished the
    /// jet and the pilot ejects seconds later. This holds that line back for a moment and then lets it through only if the
    /// jet really flies on (<see cref="DamageCall"/>). For one that doesn't, the squadron's own lines about the loss
    /// follow as before. Without NO Aces High, or with the integration off, nothing changes.
    /// </summary>
    [HarmonyPatch]
    internal static class AcesDamageCall
    {
        private const string Event = "memberDamaged"; // the mod's name for it: "this ace has been hit and flies on"

        private static MethodBase target;
        private static FieldInfo aircraftOf;
        private static readonly AccessTools.FieldRef<FuelTank, bool> OnFire = AccessTools.FieldRefAccess<FuelTank, bool>("onFire");
        private static bool broken;

        private static bool Prepare()
        {
            if (target != null) return true;
            Type director = LoadedTypes.Find("NOAcesHigh.RadioDirector"), member = LoadedTypes.Find("NOAcesHigh.AceMember");
            if (director == null) return false; // not installed, or before 1.7, which has no such line
            MethodInfo request = AccessTools.Method(director, "Request");
            aircraftOf = member != null ? AccessTools.Field(member, "Aircraft") : null;
            if (request == null || aircraftOf == null || !Has(request, "key", typeof(string)) || !Has(request, "speaker", member)
                || !Has(request, "delay", typeof(float)) || !Has(request, "stillTrue", typeof(Func<bool>)))
            {
                Plugin.Log.LogWarning("NO Aces High's damage lines can't be checked (renamed in an update?): an ace may say it flies on and eject.");
                return false;
            }
            target = request;
            return true;
        }

        private static bool Has(MethodInfo m, string name, Type type) =>
            Array.Exists(m.GetParameters(), p => p.Name == name && p.ParameterType == type);

        private static MethodBase TargetMethod() => target;

        private static void Prefix(string key, object speaker, ref float delay, ref Func<bool> stillTrue)
        {
            if (broken || key != Event || speaker == null || !NowtCore.Cfg.AcesHighIntegration.Value) return;
            Func<bool> theirs = stillTrue;
            delay = Mathf.Max(delay, DamageCall.Wait);
            stillTrue = () => FliesOn(speaker) && (theirs == null || theirs()); // asked when the line's turn comes
        }

        private static bool FliesOn(object member)
        {
            if (broken) return true;
            try
            {
                var a = aircraftOf.GetValue(member) as Aircraft;
                if (a == null || a.disabled) return false;
                Pilot pilot = a.pilots != null && a.pilots.Length > 0 ? a.pilots[0] : null;
                bool burning = a.GetFuelTanks().Exists(t => t != null && OnFire(t));
                float lost = a.partDamageTracker != null ? a.partDamageTracker.GetDetachedRatio() : 0f;
                float nose = a.cockpit != null && a.rb != null ? Vector3.Dot(a.cockpit.xform.forward, a.rb.linearVelocity.normalized) : 1f;
                return DamageCall.FliesOn(pilot != null && !pilot.dead && !pilot.ejected && !a.HasEjected(), burning, lost, nose);
            }
            catch (Exception e)
            {
                broken = true;
                Plugin.Log.LogWarning($"NO Aces High's damage lines aren't checked for this session: {e.Message}");
                return true;
            }
        }
    }
}

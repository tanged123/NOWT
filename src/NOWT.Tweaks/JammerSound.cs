using HarmonyLib;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Your own radar jammer is as loud outside the cockpit as in it. The game plays it from a point on the aircraft
    /// that fades from 5 m away, so the chase camera hears little of it, and turns it down further as the capacitor
    /// empties. Its pitch still drops with the capacitor. Only the sound changes, never the jamming.
    /// </summary>
    [HarmonyPatch(typeof(RadarJammer), nameof(RadarJammer.Fire))]
    internal static class JammerSound
    {
        private const float GameSpatialBlend = 1f; // RadarJammer.Awake

        private static void Postfix(Aircraft ___aircraft, AudioSource ___dischargeSource, float ___volumeMultiplier)
        {
            // The game switches the source off when the camera is too far away to show the aircraft in detail.
            if (___dischargeSource == null || !___dischargeSource.enabled) return;
            if (!GameManager.IsLocalAircraft(___aircraft) || !Plugin.AllowedHere()) return;
            float setting = Plugin.Cfg.JammerVolume.Value;
            if (setting <= 0f)
            {
                ___dischargeSource.spatialBlend = GameSpatialBlend;
                return;
            }
            ___dischargeSource.spatialBlend = 0f;
            // Fire has just set the pitch to the share of power the jammer got.
            ___dischargeSource.volume = JammerMath.Volume(___dischargeSource.pitch, ___volumeMultiplier, setting);
        }
    }
}

using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Stops game HUD elements that sit on world points wobbling when the camera swings fast.
    ///
    /// CameraStateManager moves the camera in its LateUpdate (execution order 2). The game's HUD passes
    /// that project world points onto the screen run before that: in Update (flight HUD centre and
    /// velocity vector, objective markers, RWR icons, missile notch marker) or in LateUpdate at order 0
    /// (unit markers, hit markers, weapon display: gun lead, CCIP, seeker circles, target arrow; airbase,
    /// runway outline and glideslope). They are drawn with last frame's view, trail the camera by a frame
    /// and catch up when it stops.
    ///
    /// Each of those methods gets a first-priority prefix that skips it and queues the instance.
    /// <see cref="Flush"/>, called from Runner.LateUpdate (order 100, after the camera), runs every
    /// queued call once. Each method still runs exactly once per frame, just after the camera moves
    /// instead of before. If a deferred call throws, that method goes back to the game's own timing.
    /// Deferral only happens while Flush ran last frame, so if the runner ever stops the game's own
    /// passes come back on the next frame.
    /// </summary>
    internal static class AfterCamera
    {
        private struct Pending
        {
            public MonoBehaviour Owner;
            public DeferredMethod Method;
        }

        private static readonly List<Pending> queue = new List<Pending>();
        private static bool replaying;
        private static int lastFlushFrame = -1;

        /// <summary>Queue a call for after the camera. False: run it now as usual.</summary>
        internal static bool Queue(MonoBehaviour owner, DeferredMethod method)
        {
            if (replaying || method.Broken || !Plugin.Cfg.HudMarkerSync.Value) return false;
            if (Time.frameCount - lastFlushFrame > 1) return false;
            queue.Add(new Pending { Owner = owner, Method = method });
            return true;
        }

        /// <summary>
        /// True while owner's call this frame is queued for after the camera and not yet replayed: a postfix on
        /// the skipped call should do nothing and wait for the replay.
        /// </summary>
        internal static bool Deferred(MonoBehaviour owner)
        {
            if (replaying) return false;
            for (int i = 0; i < queue.Count; i++)
                if (queue[i].Owner == owner) return true;
            return false;
        }

        /// <summary>Called from Runner.LateUpdate, after the camera has moved this frame.</summary>
        public static void Flush()
        {
            lastFlushFrame = Time.frameCount;
            if (queue.Count == 0) return;
            replaying = true;
            try
            {
                for (int i = 0; i < queue.Count; i++)
                {
                    Pending p = queue[i];
                    if (p.Owner == null || !p.Owner.isActiveAndEnabled || p.Method.Broken) continue;
                    try { p.Method.Invoke(p.Owner); }
                    catch (Exception e)
                    {
                        p.Method.Broken = true;
                        Plugin.Log.LogError($"HUD sync: {p.Method.Name} failed after the camera and is back on the game's own timing: {e}");
                    }
                }
            }
            finally
            {
                queue.Clear();
                replaying = false;
            }
        }
    }

    internal abstract class DeferredMethod
    {
        public string Name;
        public bool Broken;
        public abstract void Invoke(MonoBehaviour owner);
    }

    /// <summary>A private instance method (Update / LateUpdate) of T that is run after the camera.</summary>
    internal sealed class DeferredMethod<T> : DeferredMethod where T : MonoBehaviour
    {
        private readonly Action<T> call;

        public DeferredMethod(string method)
        {
            Name = typeof(T).Name + "." + method;
            call = AccessTools.MethodDelegate<Action<T>>(AccessTools.Method(typeof(T), method));
        }

        public override void Invoke(MonoBehaviour owner) => call((T)owner);

        /// <summary>Harmony prefix body: false skips the original now (it was queued for after the camera).</summary>
        public bool Prefix(T owner) => !AfterCamera.Queue(owner, this);
    }

    // The patches. Priority.First so other prefixes on the same method see __runOriginal = false on the
    // skipped call and can ignore it; they then run normally on the deferred call.

    /// <summary>Unit markers, hit markers, target arrow, weapon display (lead, CCIP, seeker), target select.</summary>
    [HarmonyPatch(typeof(CombatHUD), "LateUpdate")]
    internal static class DeferCombatHud
    {
        private static readonly DeferredMethod<CombatHUD> M = new DeferredMethod<CombatHUD>("LateUpdate");
        [HarmonyPriority(Priority.First)] private static bool Prefix(CombatHUD __instance) => M.Prefix(__instance);
    }

    /// <summary>HUD centre (boresight cross), velocity vector, pitch ladder and compass.</summary>
    [HarmonyPatch(typeof(FlightHud), "Update")]
    internal static class DeferFlightHud
    {
        private static readonly DeferredMethod<FlightHud> M = new DeferredMethod<FlightHud>("Update");
        [HarmonyPriority(Priority.First)] private static bool Prefix(FlightHud __instance) => M.Prefix(__instance);
    }

    /// <summary>Airbase / taxi marker, runway outline, glideslope.</summary>
    [HarmonyPatch(typeof(AirbaseOverlay), "LateUpdate")]
    internal static class DeferAirbaseOverlay
    {
        private static readonly DeferredMethod<AirbaseOverlay> M = new DeferredMethod<AirbaseOverlay>("LateUpdate");
        [HarmonyPriority(Priority.First)] private static bool Prefix(AirbaseOverlay __instance) => M.Prefix(__instance);
    }

    /// <summary>Mission objective and waypoint markers.</summary>
    [HarmonyPatch(typeof(ObjectiveOverlayManager), "Update")]
    internal static class DeferObjectiveOverlays
    {
        private static readonly DeferredMethod<ObjectiveOverlayManager> M = new DeferredMethod<ObjectiveOverlayManager>("Update");
        [HarmonyPriority(Priority.First)] private static bool Prefix(ObjectiveOverlayManager __instance) => M.Prefix(__instance);
    }

    /// <summary>RWR direction icons and jammer icons.</summary>
    [HarmonyPatch(typeof(RadarWarning), "Update")]
    internal static class DeferRadarWarning
    {
        private static readonly DeferredMethod<RadarWarning> M = new DeferredMethod<RadarWarning>("Update");
        [HarmonyPriority(Priority.First)] private static bool Prefix(RadarWarning __instance) => M.Prefix(__instance);
    }

    /// <summary>Incoming-missile list and its notch indicator on the screen.</summary>
    [HarmonyPatch(typeof(ThreatList), "Update")]
    internal static class DeferThreatList
    {
        private static readonly DeferredMethod<ThreatList> M = new DeferredMethod<ThreatList>("Update");
        [HarmonyPriority(Priority.First)] private static bool Prefix(ThreatList __instance) => M.Prefix(__instance);
    }
}

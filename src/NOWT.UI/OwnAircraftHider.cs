using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOWT.UI
{
    /// <summary>
    /// Keeps your own aircraft out of the target camera's picture. The game's target camera sits on your
    /// aircraft, so at some angles its view of the target passes through your own wings or fuselage and the
    /// screen goes dark grey (the game does this too). While a target camera renders (the game's, which also
    /// feeds the cockpit screen, and NOWT's Hd one), every renderer of your aircraft is switched off, and switched
    /// back on as soon as that camera is done. Any other camera starting to render restores them first, so the
    /// main view can never lose your aircraft.
    /// </summary>
    internal static class OwnAircraftHider
    {
        private const float RefreshEvery = 2f; // seconds; parts break off and loadouts change

        private static readonly HashSet<Camera> cameras = new HashSet<Camera>();
        private static readonly List<Renderer> hidden = new List<Renderer>();
        private static Aircraft aircraft, cachedFor;
        private static Renderer[] renderers = new Renderer[0];
        private static float refreshAt;
        private static bool hooked;

        /// <summary>Hide <paramref name="ac"/> from these cameras from now on (call every frame; null cameras are skipped).</summary>
        public static void Use(Aircraft ac, Camera a, Camera b)
        {
            aircraft = ac;
            cameras.Clear();
            if (a != null) cameras.Add(a);
            if (b != null) cameras.Add(b);
            if (!hooked)
            {
                RenderPipelineManager.beginCameraRendering += OnBegin;
                RenderPipelineManager.endCameraRendering += OnEnd;
                hooked = true;
            }
        }

        private static void OnBegin(ScriptableRenderContext context, Camera c)
        {
            Restore(); // never carry a hidden aircraft into another camera
            if (!Plugin.Cfg.TargetCamHidesOwnAircraft.Value || c == null || !cameras.Contains(c)) return;
            if (aircraft == null || aircraft.disabled) return;
            try
            {
                if (cachedFor != aircraft || Time.unscaledTime >= refreshAt)
                {
                    renderers = aircraft.GetComponentsInChildren<Renderer>(false);
                    cachedFor = aircraft;
                    refreshAt = Time.unscaledTime + RefreshEvery;
                }
                foreach (Renderer r in renderers)
                {
                    if (r == null || r.forceRenderingOff) continue;
                    r.forceRenderingOff = true;
                    hidden.Add(r);
                }
            }
            catch (System.Exception e)
            {
                Restore();
                Plugin.Log.LogWarning($"HUD: couldn't hide your aircraft from the target camera: {e.Message}");
            }
        }

        private static void OnEnd(ScriptableRenderContext context, Camera c) => Restore();

        private static void Restore()
        {
            if (hidden.Count == 0) return;
            foreach (Renderer r in hidden)
                if (r != null) r.forceRenderingOff = false;
            hidden.Clear();
        }
    }
}

using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.Tweaks
{
    /// <summary>
    /// G-LOC you can see coming. The game draws its G effects (vignette, grey-out, dimming to black, muffled
    /// sound) only in the cockpit view. In the chase and other views nothing shows until the pilot passes out,
    /// and then the screen cuts straight to black. This postfix on the game's GLOC.SimulateGLOC draws the
    /// effects from the same blood pressure in every view ("G Effects In Every View"). With "Gradual G Effects" it
    /// uses <see cref="GForceVisionMath"/>'s curve, which starts earlier and eases in, in the cockpit too.
    /// This only draws: how much G the pilot takes is <see cref="PilotSkillGloc"/>'s.
    ///
    /// The post-process settings are URP types NOWT doesn't reference, so they are reached by reflection: the
    /// GLOC's colorAdjustments.saturation and vignette.intensity, each a VolumeParameter with a value property.
    /// If any of them is missing, the tweak turns itself off and logs one warning.
    /// </summary>
    [HarmonyPatch(typeof(GLOC), nameof(GLOC.SimulateGLOC))]
    internal static class GForceVision
    {
        private static readonly FieldInfo ColorField = AccessTools.Field(typeof(GLOC), "colorAdjustments");
        private static readonly FieldInfo VignetteField = AccessTools.Field(typeof(GLOC), "vignette");
        private static readonly AccessTools.FieldRef<GLOC, Image> BlackRef = AccessTools.FieldRefAccess<GLOC, Image>("blackoutImage");

        private static Param saturation, intensity;
        private static bool failed;

        /// <summary>A URP VolumeParameter&lt;float&gt; field on a volume component, set through reflection.</summary>
        private sealed class Param
        {
            private readonly FieldInfo field;
            private readonly PropertyInfo value;

            private Param(FieldInfo field, PropertyInfo value) { this.field = field; this.value = value; }

            public static Param Find(object component, string name)
            {
                FieldInfo f = component != null ? AccessTools.Field(component.GetType(), name) : null;
                object p = f?.GetValue(component);
                PropertyInfo v = p != null ? AccessTools.Property(p.GetType(), "value") : null;
                return v != null && v.PropertyType == typeof(float) ? new Param(f, v) : null;
            }

            public void Set(object component, float v) => value.SetValue(field.GetValue(component), v, null);
        }

        private static void Postfix(GLOC __instance, float __result)
        {
            if (failed) return;
            bool cockpit = CameraStateManager.cameraMode == CameraMode.cockpit;
            var cfg = Plugin.Cfg;
            if (cockpit ? !cfg.GradualGEffects.Value : !cfg.GEffectsInEveryView.Value) return; // leave it to the game
            if (ModCompat.AcesHigh.IntroCinematic) return; // NO Aces High's intro camera isn't the pilot's eyes
            try
            {
                object color = ColorField?.GetValue(__instance), vignette = VignetteField?.GetValue(__instance);
                Image black = BlackRef(__instance);
                if (saturation == null) saturation = Param.Find(color, "saturation");
                if (intensity == null) intensity = Param.Find(vignette, "intensity");
                if (saturation == null || intensity == null || black == null)
                    throw new MissingMemberException("GLOC post-process settings not found");

                GForceVisionMath.Vision v = GForceVisionMath.For(__result);
                saturation.Set(color, v.Saturation);
                intensity.Set(vignette, v.Vignette);
                bool show = v.Black > 0.001f;
                if (black.enabled != show) black.enabled = show;
                black.color = new Color(0f, 0f, 0f, v.Black);
                AudioMixerVolume.SetMasterAudioFilterStrength(v.AudioCutoff);
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogWarning($"G effects: couldn't draw them ({e.Message}); the game's own are back.");
            }
        }
    }
}

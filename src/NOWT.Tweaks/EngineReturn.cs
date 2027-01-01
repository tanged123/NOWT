using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.Tweaks
{
    /// <summary>
    /// "Soft Engine Return": no boom when the view swings back behind your own supersonic aircraft.
    ///
    /// Above Mach 1 the game silences an aircraft while the camera is outside its Mach cone (SonicBoomManager), and
    /// switches every engine sound back on in one step when the camera comes back in. For the aircraft the camera rides
    /// along with, that step is heard as a boom each time you look ahead and back. The silence stays; the sounds now
    /// fade in. The real boom recording is also kept from playing for that aircraft. Booms of other aircraft, and of
    /// your own in the flyby view, where it really passes the camera, stay as they are.
    ///
    /// The engine code writes its volumes every frame. Turning them down afterwards would let the sound thread catch the
    /// full volume in between, so those writes themselves go through <see cref="SetVolume"/>. Sounds whose volume
    /// nobody writes (rockets, wing sweep) are turned up in <see cref="LateTick"/>.
    /// </summary>
    internal static class EngineReturn
    {
        private const float FadeSeconds = 0.8f;

        private static readonly AccessTools.FieldRef<Unit, List<AudioSource>> Sounds =
            AccessTools.FieldRefAccess<Unit, List<AudioSource>>("dopplerSounds");

        private struct Level
        {
            public float Wanted;  // the volume the game asked for
            public float Applied; // what the source was given
        }

        private static readonly Dictionary<AudioSource, Level> fading = new Dictionary<AudioSource, Level>();
        private static readonly List<AudioSource> order = new List<AudioSource>(); // the same sources, to walk while the levels change
        private static float startedAt;
        private static bool logged;

        private static bool On => Plugin.Cfg.SoftEngineReturn.Value && Plugin.AllowedHere();

        /// <summary>The aircraft the camera moves along with, or null (flyby, free camera, map).</summary>
        private static Aircraft RidingWith()
        {
            CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
            if (cam == null || cam.currentState == null) return null;
            if (cam.currentState != cam.chaseState && cam.currentState != cam.orbitState && cam.currentState != cam.cockpitState) return null;
            return cam.followingUnit as Aircraft;
        }

        // ================= The fade =================

        private static float Gain() => FadeInMath.Gain(Time.unscaledTime - startedAt, FadeSeconds);

        private static void Begin(List<AudioSource> sounds)
        {
            End();
            startedAt = Time.unscaledTime;
            foreach (AudioSource s in sounds)
            {
                // Only what was silent: at the moment of passing Mach 1 the game "unmutes" sounds that were never muted.
                if (s == null || !s.mute || fading.ContainsKey(s)) continue;
                fading.Add(s, default);
                order.Add(s);
                Give(s, s.volume);
            }
            if (order.Count == 0 || logged) return;
            logged = true;
            Plugin.Log.LogInfo($"Engine sound fades back in behind the aircraft ({order.Count} sounds).");
        }

        private static void Give(AudioSource s, float wanted)
        {
            s.volume = wanted * Gain();
            fading[s] = new Level { Wanted = wanted, Applied = s.volume };
        }

        /// <summary>Gives every source the volume the game last asked for.</summary>
        private static void End()
        {
            foreach (AudioSource s in order)
                if (s != null && fading.TryGetValue(s, out Level l) && s.volume == l.Applied) s.volume = l.Wanted;
            fading.Clear();
            order.Clear();
        }

        internal static void LateTick()
        {
            if (order.Count == 0) return;
            if (Time.unscaledTime - startedAt >= FadeSeconds)
            {
                End();
                return;
            }
            foreach (AudioSource s in order)
            {
                if (s == null) continue;
                Level l = fading[s];
                // Another mod's engine code wrote it directly: that is the volume to fade to.
                Give(s, s.volume == l.Applied ? l.Wanted : s.volume);
            }
        }

        /// <summary>Stands in for "source.volume = value" in the game's engine sound code.</summary>
        private static void SetVolume(AudioSource source, float value)
        {
            if (fading.Count > 0 && fading.ContainsKey(source)) Give(source, value);
            else source.volume = value;
        }

        /// <summary>Stands in for reading "source.volume" there: some sounds approach their volume step by step from it.</summary>
        private static float GetVolume(AudioSource source) =>
            fading.Count > 0 && fading.TryGetValue(source, out Level l) ? l.Wanted : source.volume;

        // ================= Patches =================

        [HarmonyPatch(typeof(Unit), nameof(Unit.SetSoundsMuted))]
        internal static class Unmute
        {
            private static void Prefix(Unit __instance, bool muted)
            {
                if (!(__instance is Aircraft) || !On || RidingWith() != __instance) return;
                if (muted) End();
                else Begin(Sounds(__instance)); // turned down before the game switches them on
            }
        }

        [HarmonyPatch]
        internal static class EngineVolumes
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                Type burner = AccessTools.Inner(typeof(JetNozzle), "Afterburner");
                MethodBase[] all =
                {
                    AccessTools.Method(typeof(Aircraft), "UpdateAudio"),
                    AccessTools.Method(typeof(Turbofan), "Animate"),
                    AccessTools.Method(typeof(Turbojet), "Animate"),
                    burner == null ? null : AccessTools.Method(burner, "Run"),
                    burner == null ? null : AccessTools.Method(burner, "Audio"),
                };
                foreach (MethodBase m in all)
                {
                    if (m != null) yield return m;
                    else Plugin.Log.LogWarning("Soft Engine Return: an engine sound method is missing in this game version.");
                }
            }

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
            {
                code = Transpilers.MethodReplacer(code, AccessTools.PropertySetter(typeof(AudioSource), nameof(AudioSource.volume)),
                    AccessTools.Method(typeof(EngineReturn), nameof(SetVolume)));
                return Transpilers.MethodReplacer(code, AccessTools.PropertyGetter(typeof(AudioSource), nameof(AudioSource.volume)),
                    AccessTools.Method(typeof(EngineReturn), nameof(GetVolume)));
            }
        }

        /// <summary>
        /// The game skips the boom recording of an aircraft whose speed the camera shares. While riding along, hand it
        /// exactly that speed for the check: the camera's own value is scaled in slow motion and can be a frame old.
        /// Client Effects swaps the recording in the same place, so this holds for its recordings too.
        /// First in, last out, so Theater Command's patch of the same kind nests inside this one.
        /// </summary>
        [HarmonyPatch(typeof(SonicBoomManager), nameof(SonicBoomManager.ManageSonicBooms))]
        internal static class NoOwnBoom
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(out Vector3? __state)
            {
                __state = null;
                if (!On) return;
                Aircraft own = RidingWith();
                if (own == null || own.rb == null) return;
                CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
                __state = cam.cameraVelocity;
                cam.cameraVelocity = own.rb.velocity;
            }

            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Vector3? __state)
            {
                if (__state.HasValue) SceneSingleton<CameraStateManager>.i.cameraVelocity = __state.Value;
            }
        }
    }
}

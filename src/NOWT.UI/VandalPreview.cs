using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Keeps the QS-46 Vandal mod's wings still in the hangar. Its folding wings and its engine pods hang on sprung
    /// hinges. In flight the mod braces them to the fuselage with extra joints (its Braces class), but it doesn't run
    /// that for the aircraft on show in the hangar, so there the wings kept flapping and rocked the whole aircraft on
    /// its wheels (about twice a second; seen with 1.5.0, and 1.4.1 has the same code).
    ///
    /// This runs the mod's own braces for the aircraft on show, and nothing else of the mod's: flying is untouched.
    /// By reflection only: without the mod nothing happens, and if an update renames something the wings flap again,
    /// with one line in the log.
    /// </summary>
    internal sealed class VandalPreview : MonoBehaviour
    {
        private const string DriverType = "QS46Vandal.AircraftDriver", BracesType = "QS46Vandal.Braces";

        private static bool failed;

        private Action<bool, float> step; // Braces.Step(wings spread, seconds)

        /// <summary>Braces the aircraft on show if it is a Vandal.</summary>
        public static void Attach(Aircraft shown)
        {
            if (failed || shown == null) return;
            Component driver = shown.GetComponent("AircraftDriver");
            if (driver == null || driver.GetType().FullName != DriverType) return;
            try
            {
                Type braces = driver.GetType().Assembly.GetType(BracesType, throwOnError: true);
                ConstructorInfo create = AccessTools.Constructor(braces, new[] { driver.GetType() });
                MethodInfo stepMethod = AccessTools.Method(braces, "Step", new[] { typeof(bool), typeof(float) });
                if (create == null || stepMethod == null) throw new MissingMemberException(BracesType, create == null ? "constructor" : "Step");
                object made = create.Invoke(new object[] { driver });
                shown.gameObject.AddComponent<VandalPreview>().step =
                    (Action<bool, float>)Delegate.CreateDelegate(typeof(Action<bool, float>), made, stepMethod);
                Plugin.Log.LogInfo("QS-46 Vandal: wings braced in the hangar.");
            }
            catch (Exception e) { Fail(e); }
        }

        private void FixedUpdate()
        {
            if (step == null) return;
            try { step(true, Time.fixedDeltaTime); }
            catch (Exception e)
            {
                step = null;
                Fail(e);
            }
        }

        private static void Fail(Exception e)
        {
            failed = true;
            Plugin.Log.LogWarning($"QS-46 Vandal: its wings can't be braced in the hangar and may flap there (changed in an update?): {(e.InnerException ?? e).Message}");
        }
    }

    [HarmonyPatch(typeof(AircraftSelectionMenu), "SpawnPreview")]
    internal static class VandalPreviewPatch
    {
        private static void Postfix(Aircraft ___previewAircraft) => VandalPreview.Attach(___previewAircraft);
    }
}

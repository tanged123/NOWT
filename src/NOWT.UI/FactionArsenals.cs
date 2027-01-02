using System;
using System.Reflection;
using NuclearOption.SavedMission;

namespace NOWT.UI
{
    /// <summary>
    /// The mission option of Equalizer that keeps each side to its own aircraft, ships and vehicles. Equalizer says which
    /// missions it fits and whether it is on, and writes the choice into the mission's tags.
    /// </summary>
    internal static class FactionArsenals
    {
        private static bool looked;
        private static Func<Mission, bool> fits, isOn;
        private static Action<Mission, bool> turn;

        /// <summary>Whether to offer the option: an Equalizer that has it is installed, and it fits the mission.</summary>
        public static bool Fit(Mission mission)
        {
            Look();
            return fits != null && isOn != null && turn != null && mission.missionSettings != null && fits(mission);
        }

        public static bool On(Mission mission) => isOn(mission);

        public static void Turn(Mission mission, bool on)
        {
            if (on != On(mission)) turn(mission, on);
        }

        private static void Look()
        {
            if (looked) return;
            looked = true;
            Type type = LoadedTypes.Find("EqualizerMod.FactionArsenals");
            fits = Bind<Func<Mission, bool>>(type, "Fits", typeof(Mission));
            isOn = Bind<Func<Mission, bool>>(type, "IsOn", typeof(Mission));
            turn = Bind<Action<Mission, bool>>(type, "Turn", typeof(Mission), typeof(bool));
        }

        private static T Bind<T>(Type type, string name, params Type[] parameters) where T : Delegate
        {
            MethodInfo method = type?.GetMethod(name, parameters);
            return method == null ? null : (T)Delegate.CreateDelegate(typeof(T), method);
        }
    }
}

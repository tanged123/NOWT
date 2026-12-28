using System;
using System.Collections.Generic;
using System.Reflection;
using NuclearOption.SavedMission;

namespace NOWT.UI
{
    /// <summary>
    /// The mission option of Equalizer that keeps each side to its own aircraft, ships and vehicles. It is a tag on the
    /// mission; Equalizer acts on it when the mission starts and says which missions it fits.
    /// </summary>
    internal static class FactionArsenals
    {
        private static bool looked;
        private static Func<Mission, bool> fits;
        private static string tag;

        /// <summary>Whether to offer the option: an Equalizer that has it is installed, and it fits the mission.</summary>
        public static bool Fit(Mission mission)
        {
            Look();
            return fits != null && mission.missionSettings != null && fits(mission);
        }

        public static bool On(Mission mission) => mission.missionSettings.Tags?.Exists(IsOurs) == true;

        public static void Turn(Mission mission, bool on)
        {
            if (on == On(mission)) return;
            List<MissionTag> tags = mission.missionSettings.Tags ??= new List<MissionTag>();
            if (on) tags.Add(new MissionTag(tag, MissionTag.GetCustomTagColor(tag)));
            else tags.RemoveAll(IsOurs);
        }

        private static bool IsOurs(MissionTag t) => string.Equals(t.Tag, tag, StringComparison.OrdinalIgnoreCase);

        private static void Look()
        {
            if (looked) return;
            looked = true;
            Type type = LoadedTypes.Find("EqualizerMod.FactionArsenals");
            tag = type?.GetField("Tag")?.GetValue(null) as string;
            MethodInfo method = type?.GetMethod("Fits", new[] { typeof(Mission) });
            if (tag != null && method != null) fits = (Func<Mission, bool>)Delegate.CreateDelegate(typeof(Func<Mission, bool>), method);
        }
    }
}

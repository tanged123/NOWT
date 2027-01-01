using System;
using System.IO;

namespace NOWT.UI
{
    /// <summary>The liveries the player starred, kept in a text file beside the saved loadouts.</summary>
    internal static class StarredLiveries
    {
        private const string FileName = "Starred liveries.txt";
        private static StarredNames names;

        private static string FilePath => Path.Combine(SavedLoadouts.Dir, FileName);

        public static StarredNames Names => names ?? (names = Read());

        private static StarredNames Read()
        {
            try
            {
                if (File.Exists(FilePath)) return StarredNames.Parse(File.ReadAllLines(FilePath));
            }
            catch (Exception e) { Plugin.Log.LogWarning($"{FileName} can't be read: {e.Message}"); }
            return StarredNames.Parse(new string[0]);
        }

        /// <summary>Stars the aircraft's livery or takes its star away. One that can't be saved still counts until the game closes.</summary>
        public static void Toggle(string aircraft, string livery)
        {
            Names.Toggle(aircraft, livery);
            try { File.WriteAllLines(FilePath, Names.Lines()); }
            catch (Exception e) { Plugin.Log.LogWarning($"{FileName} can't be saved: {e.Message}"); }
        }
    }
}

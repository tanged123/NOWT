using System.Collections.Generic;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Finds pieces of the game's flat HUD where the game puts them. Searching the whole scene for one took about
    /// 19 ms with many mods installed, several times in the frame in which the player gets into an aircraft, and also
    /// found the templates that mods keep of their aircraft's HUD.
    /// </summary>
    internal static class GameHudParts
    {
        private static readonly List<Transform> roots = new List<Transform>();

        /// <summary>All pieces of this kind on the HUD, switched-off ones too.</summary>
        public static List<T> All<T>() where T : Component
        {
            FindRoots();
            var found = new List<T>();
            foreach (Transform root in roots) found.AddRange(root.GetComponentsInChildren<T>(true));
            roots.Clear();
            return found;
        }

        /// <summary>The first piece of this kind on the HUD, or null.</summary>
        public static T First<T>() where T : Component
        {
            List<T> all = All<T>();
            return all.Count > 0 ? all[0] : null;
        }

        private static void FindRoots()
        {
            roots.Clear();
            FlightHud flight = SceneSingleton<FlightHud>.i;
            if (flight != null)
            {
                Add(flight.transform);
                Add(flight.GetHUDCenter()); // the aircraft's own gauges are made here
                Add(flight.HMDCenter);
            }
            CombatHUD combat = SceneSingleton<CombatHUD>.i;
            if (combat != null) Add(combat.transform);
            HUDAppManager apps = SceneSingleton<HUDAppManager>.i;
            if (apps != null) Add(apps.transform);
        }

        /// <summary>Keep the roots apart, so that nothing is found twice.</summary>
        private static void Add(Transform root)
        {
            if (root == null) return;
            foreach (Transform r in roots) if (root.IsChildOf(r)) return;
            roots.RemoveAll(r => r.IsChildOf(root));
            roots.Add(root);
        }
    }
}

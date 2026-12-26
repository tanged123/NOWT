using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Puts the Submarine Pack's boats in the water, for the test range and the encyclopedia. The pack only launches its own near an airbase
    /// of their side, which the range's enemy doesn't have, so this launches one the same way with the pack's own code
    /// (by reflection: it isn't a dependency). If a member it needs is missing, <see cref="Ready"/> is false.
    /// </summary>
    internal static class SubHunt
    {
        private const float FromSurface = 1.55f; // m the deck starts above the water, as the pack launches them

        private static bool looked, ready, lookedForController;
        private static Type controller, captain;
        private static MethodInfo conventionalLoadout, bind;
        private static FieldInfo deckY, controllerAi;

        private static Type Controller
        {
            get
            {
                if (!lookedForController) controller = LoadedTypes.Find("Akula941.SubController");
                lookedForController = true;
                return controller;
            }
        }

        /// <summary>One of the pack's submarines, which the game takes for aircraft.</summary>
        public static bool IsBoat(UnitDefinition d) =>
            d is AircraftDefinition && Controller != null && d.unitPrefab != null && d.unitPrefab.GetComponent(controller) != null;

        /// <summary>What the pack arms a computer's boat with, by weapon and rounds. Empty if its classes changed.</summary>
        public static IEnumerable<(WeaponInfo weapon, int rounds)> ArmsOf(AircraftDefinition d)
        {
            if (!Ready) yield break;
            foreach (Loadout.Mount m in ((Loadout)conventionalLoadout.Invoke(null, new object[] { d })).mounts)
                if (m.WeaponMount != null && m.WeaponMount.info != null) yield return (m.WeaponMount.info, m.WeaponMount.ammo);
        }

        /// <summary>
        /// For a boat that is only looked at: it lies on the sea, where the pack would otherwise put it on a cradle above
        /// the ground. Call before its first frame.
        /// </summary>
        public static void ShowAfloat(Aircraft boat)
        {
            boat.networked = false; // as the game marks an aircraft on show; the pack then leaves its engines and sonar off
            Component c = boat.GetComponent(controller);
            FieldInfo afloat = AccessTools.Field(controller, "WaterPreview");
            if (c != null && afloat != null) afloat.SetValue(c, true);
        }

        /// <summary>The pack is installed and its boats can be launched.</summary>
        public static bool Ready
        {
            get
            {
                if (looked) return ready;
                looked = true;
                if (Controller == null) return false; // not installed
                captain = LoadedTypes.Find("Akula941.SubAIController");
                Type director = LoadedTypes.Find("Akula941.FactionSubDirector");
                conventionalLoadout = director == null ? null : AccessTools.Method(director, "BuildConventionalLoadout");
                bind = captain == null ? null : AccessTools.Method(captain, "Bind");
                deckY = AccessTools.Field(controller, "deckY");
                controllerAi = AccessTools.Field(controller, "ai");
                ready = conventionalLoadout != null && bind != null && deckY != null && controllerAi != null;
                if (!ready) Plugin.Log.LogWarning("Test range: the Submarine Pack's classes changed, its boats can't be hunted.");
                return ready;
            }
        }

        /// <summary>
        /// The deep water nearest to a place, with room to sail ahead; false if there is none within 30 km. The pack's own
        /// search isn't used: it takes sea without a floor, which is most of the map, for no water at all.
        /// </summary>
        /// <param name="taken">Places it must keep away from.</param>
        public static bool FindWater(Vector3 near, IReadOnlyCollection<Vector3> taken, out Vector3 at, out float yaw)
        {
            const float Reach = 30000f, Room = 900f, Way = 3000f, Apart = 1500f; // m
            float heading = 0f;
            bool Usable(Vector3 p)
            {
                if (taken.Any(t => Vector2.Distance(new Vector2(t.x, t.z), new Vector2(p.x, p.z)) < Apart) || !DeepWater.Around(p, Room)) return false;
                for (heading = 0f; heading < 360f; heading += 30f)
                    if (DeepWater.At(p + Quaternion.Euler(0f, heading, 0f) * Vector3.forward * (Way / 2f))
                        && DeepWater.At(p + Quaternion.Euler(0f, heading, 0f) * Vector3.forward * Way)) return true;
                return false;
            }
            bool found = DeepWater.Find(near, Reach, Usable, out at);
            yaw = heading;
            return found;
        }

        /// <summary>Launches one on the surface with conventional weapons; it dives by itself. Null if the game refuses.</summary>
        public static Aircraft Launch(AircraftDefinition d, FactionHQ hq, Vector3 at, float yaw, string name, float skill)
        {
            Component model = d.unitPrefab.GetComponent(controller);
            if (model == null) return null;
            at.y = Datum.LocalSeaY + FromSurface - (float)deckY.GetValue(model);
            var load = (Loadout)conventionalLoadout.Invoke(null, new object[] { d });
            Aircraft boat = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null, d.unitPrefab, load, 1f, default(LiveryKey),
                at.ToGlobalPosition(), Quaternion.Euler(0f, yaw, 0f), Vector3.zero, null, hq, name, skill, 0.5f);
            if (boat == null) return null;
            Component c = boat.GetComponent(controller), ai = boat.GetComponent(captain);
            if (ai == null) ai = boat.gameObject.AddComponent(captain);
            controllerAi.SetValue(c, ai);
            bind.Invoke(ai, new object[] { c, hq, at.ToGlobalPosition() });
            return boat;
        }
    }
}

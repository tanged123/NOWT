using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// The real model of StarFront's weapons. Their prefabs hold a white cylinder, and its ArtSlot puts the model in
    /// the cylinder's place once the weapon is in the world. A display that only reads the prefab would show the cylinder.
    ///
    /// By reflection only. If an update renames something, those weapons show the cylinder again, with one warning.
    /// </summary>
    internal static class StandIns
    {
        private static bool looked;
        private static Type slot;
        private static FieldInfo model;
        private static Func<string, GameObject> find;

        /// <summary>The model that replaces this weapon's stand-in, or null for a weapon that has none.</summary>
        public static GameObject ModelOf(WeaponMount mount)
        {
            if (!looked) Look();
            if (find == null || mount == null) return null;
            GameObject round = mount.info != null ? mount.info.weaponPrefab : null;
            try
            {
                Component art = (round != null ? round.GetComponent(slot) : null)
                    ?? (mount.prefab != null ? mount.prefab.GetComponentInChildren(slot, true) : null);
                return art != null ? find((string)model.GetValue(art)) : null;
            }
            catch (Exception e) { Fail(e.Message); return null; }
        }

        private static void Look()
        {
            looked = true;
            slot = LoadedTypes.Find("StarFront.ArtSlot");
            if (slot == null) return;
            try
            {
                model = AccessTools.DeclaredField(slot, "Model") ?? throw new MissingFieldException("Model");
                find = AccessTools.MethodDelegate<Func<string, GameObject>>(
                    AccessTools.DeclaredMethod(slot, "Find", new[] { typeof(string) }) ?? throw new MissingMethodException("Find"));
            }
            catch (Exception e) { Fail(e.Message); }
        }

        private static void Fail(string why)
        {
            find = null;
            NowtCore.Log.LogWarning($"StarFront's weapons show a white cylinder in the hangar: {why}");
        }
    }
}

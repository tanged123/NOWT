using System;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>Figures about a weapon that the hangar, the encyclopedia and the loadout picker show alike.</summary>
    internal static class WeaponFacts
    {
        private static readonly AccessTools.FieldRef<Gun, float> FireRate = AccessTools.FieldRefAccess<Gun, float>("fireRate");

        /// <summary>The warhead in kg of TNT; 0 without one, and for a shell too small to show as more than "0kg".</summary>
        public static float Blast(WeaponMount m)
        {
            WeaponInfo info = m.info;
            Missile missile = info != null && info.weaponPrefab != null ? info.weaponPrefab.GetComponent<Missile>() : null;
            float blast = missile != null ? missile.GetYield() : info != null ? info.blastDamage : 0f;
            if (blast <= 0f) blast = NavalStores.YieldOf(m);
            return blast >= 0.5f ? blast : 0f;
        }

        /// <summary>Rounds a minute of a gun in a pod, or of one built into the aircraft; 0 when it can't be found.</summary>
        public static float RoundsPerMinute(WeaponMount m, GameObject aircraft)
        {
            Gun gun = m.prefab != null ? m.prefab.GetComponentInChildren<Gun>(true) : null;
            if (gun == null && aircraft != null) gun = Array.Find(aircraft.GetComponentsInChildren<Gun>(true), g => g.info == m.info);
            return gun != null ? FireRate(gun) : 0f;
        }

        /// <summary>The game's drawing of a weapon without a model, without the black ground it has.</summary>
        public static Sprite Drawing(WeaponMount m) => m.info != null ? Ui.LineIcon(m.info.weaponIcon, onlyOnBlack: true) : null;
    }
}

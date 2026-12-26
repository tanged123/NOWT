using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// What the hangar shows for weapons against submarines, which come from two mods and tell the game little.
    /// Undertow's mounts carry no model, no type and no blast figure: it hangs the models on the aircraft by itself.
    /// The Submarine Pack's are missiles with a part of its own on them that makes them a torpedo or a depth charge.
    ///
    /// By reflection only. If an update renames something, those weapons show their icon and "OTHER", with one warning.
    /// </summary>
    internal static class NavalStores
    {
        public const string Torpedo = "TORPEDO", DepthCharge = "DEPTH CHARGE", Sonobuoy = "SONOBUOY";

        private static bool looked;
        private static Func<string, string, string> modelOf; // mount key and name to "DCB-200", "LT-324" ...
        private static Func<string, bool> isDepthCharge, isBuoyPack;
        private static Func<string, GameObject> visualOf;
        private static Action<Transform, bool> buildBuoy;
        private static IDictionary catalogue; // model to its encyclopedia entry
        private static MethodInfo yieldOf;
        private static GameObject buoy;

        /// <summary>Its type, or null for a weapon that isn't one of these.</summary>
        public static string TypeOf(WeaponMount mount)
        {
            if (mount == null) return null;
            GameObject round = mount.info != null ? mount.info.weaponPrefab : null;
            if (round != null)
            {
                if (round.GetComponent("AswRound") != null) return Torpedo;
                if (round.GetComponent("AswDepthBomb") != null) return DepthCharge;
                if (round.GetComponent("AswSonobuoy") != null) return Sonobuoy;
            }
            if (!OfUndertow(mount)) return null;
            return Ask(() =>
            {
                if (isBuoyPack(mount.jsonKey)) return Sonobuoy;
                string model = modelOf(mount.jsonKey, mount.mountName);
                return model == null ? null : isDepthCharge(model) ? DepthCharge : Torpedo;
            });
        }

        /// <summary>The model of one of Undertow's weapons; for a pack of sonobuoys, one buoy. Null for other weapons.</summary>
        public static GameObject ModelOf(WeaponMount mount)
        {
            if (!OfUndertow(mount)) return null;
            return Ask(() =>
            {
                if (isBuoyPack(mount.jsonKey)) return Buoy();
                string model = modelOf(mount.jsonKey, mount.mountName);
                return model != null ? visualOf(model) : null;
            });
        }

        /// <summary>The blast of one of Undertow's rounds in kilograms of TNT, or 0 if it isn't known.</summary>
        public static float YieldOf(WeaponMount mount)
        {
            if (!OfUndertow(mount)) return 0f;
            return Ask(() =>
            {
                string model = modelOf(mount.jsonKey, mount.mountName);
                return model != null && catalogue.Contains(model) ? (float)yieldOf.Invoke(catalogue[model], null) : 0f;
            });
        }

        private static GameObject Buoy()
        {
            if (buoy != null) return buoy;
            var shelf = new GameObject("NOWT.Sonobuoy"); // switched off, so that the buoy isn't seen in the world
            shelf.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(shelf);
            buoy = new GameObject("Buoy");
            buoy.transform.SetParent(shelf.transform, false);
            buildBuoy(buoy.transform, false);
            return buoy;
        }

        private static bool OfUndertow(WeaponMount mount)
        {
            if (mount == null || mount.jsonKey == null || !mount.jsonKey.StartsWith("UT_", StringComparison.Ordinal)) return false;
            if (!looked) Look();
            return modelOf != null;
        }

        private static T Ask<T>(Func<T> question)
        {
            try { return question(); }
            catch (Exception e) { Fail(e.Message); return default; }
        }

        private static void Look()
        {
            looked = true;
            try
            {
                Type fittings = Find("Undertow.Content.AirStoreFittings"), entries = Find("Undertow.Content.EncyclopediaCatalog");
                isDepthCharge = Bind<Func<string, bool>>(fittings, "IsDepthCharge");
                isBuoyPack = Bind<Func<string, bool>>(Find("Undertow.Acoustics.BuoyPacks"), "IsPack");
                visualOf = Bind<Func<string, GameObject>>(Find("Undertow.Stores.StoreDrill"), "VisualPrefab");
                buildBuoy = Bind<Action<Transform, bool>>(Find("Undertow.Content.SonobuoyVisual"), "Preview");
                catalogue = (IDictionary)(AccessTools.Field(entries, "ByModel") ?? throw new MissingFieldException("ByModel")).GetValue(null);
                yieldOf = AccessTools.PropertyGetter(AccessTools.Inner(entries, "Entry"), "YieldKg") ?? throw new MissingMemberException("YieldKg");
                modelOf = Bind<Func<string, string, string>>(fittings, "ResolveAirWeaponModel"); // last: set means all is there
            }
            catch (Exception e) { Fail(e.Message); }
        }

        private static Type Find(string name) => LoadedTypes.Find(name) ?? throw new TypeLoadException(name);

        private static T Bind<T>(Type type, string method) where T : Delegate =>
            AccessTools.MethodDelegate<T>(AccessTools.DeclaredMethod(type, method) ?? throw new MissingMethodException(type.FullName, method));

        private static void Fail(string why)
        {
            modelOf = null;
            NowtCore.Log.LogWarning($"Undertow's weapons show no model and type in the hangar: {why}");
        }
    }
}

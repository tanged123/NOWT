using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// Fades out the parts of the game's HUD that the new HUD replaces, using CanvasGroups (alpha 0)
    /// so the game's own logic (stall horn, fuel warnings, lock markers) keeps running untouched.
    ///  - weapons: the weapon readout and the countermeasure box;
    ///  - flight: the centre flight readouts (speed, altitude, AoA, Mach, G, fuel and throttle arcs,
    ///    heading tape, pitch ladder, gear light). Warnings, autopilot lights, target markers, the velocity
    ///    vector and the cockpit's screens (MFDs) are kept.
    /// </summary>
    internal static class GameHudHider
    {
        private static readonly AccessTools.FieldRef<CombatHUD, WeaponStatus> WeaponStatusRef =
            AccessTools.FieldRefAccess<CombatHUD, WeaponStatus>("weaponStatus");
        private static readonly AccessTools.FieldRef<CombatHUD, GameObject> CmBackgroundRef =
            AccessTools.FieldRefAccess<CombatHUD, GameObject>("countermeasureBackground");
        private static readonly AccessTools.FieldRef<WeaponStatus, GameObject> WeaponPanelRef =
            AccessTools.FieldRefAccess<WeaponStatus, GameObject>("weaponPanel");
        private static readonly string[] CmParts = { "countermeasureImage", "countermeasureName", "countermeasureAmmo" };
        private static readonly string[] FlightHudParts = { "compass", "pitchCompassCenter", "pitchCompass" };

        /// <summary>HUD apps the new HUD replaces (by class name, so a missing class just gets skipped).</summary>
        private static readonly HashSet<string> ReplacedApps = new HashSet<string>
        {
            "BasicFlightInstruments", "SpeedGauge", "Altitude", "Climbrate", "AoADisplay", "AoABracket", "AoAIndexer",
            "MachIndicator", "GIndicators", "FuelGauge", "ThrottleGauge", "Bearing", "ArtificialHorizon",
            "StatusGauges", "CountermeasureIndicator", "WeaponIndicator", "PylonIndicator",
            "NozzleGauge", "RPMGauge", "PropGauge", "CustomAxis1Gauge", "WingAngleGauge",
            "GearIndicator", // replaced by GearCard; its voice warnings keep playing
        };

        private static readonly FieldInfo AppTypeField = AccessTools.Field(typeof(HUDApp), "type");

        private static readonly List<CanvasGroup> weaponGroups = new List<CanvasGroup>();
        private static readonly List<CanvasGroup> flightGroups = new List<CanvasGroup>();
        private static readonly List<Graphic> backdrops = new List<Graphic>();
        private static readonly List<CanvasGroup> threatGroups = new List<CanvasGroup>();
        private static CombatHUD forHud;
        private static UnityEngine.Object forApps;
        private static Aircraft forAircraft;
        private static bool hidden;

        /// <summary>Set when the game (or a mod) rebuilds the local player's HUD: collect everything again.</summary>
        internal static bool Dirty;

        private const float ScanEvery = 2f;
        private static float nextScan;
        private static int lastAppCount = -1;

        public static void Hide()
        {
            // The game builds HUD parts per aircraft, and mods swap them (RAH-72 Pushout replaces HUD apps on
            // spawn), so looking only when the HUD singletons change let a respawned or swapped HUD show through
            // NOWT's. Collect again when the aircraft changes, the HUD is rebuilt, or the set of HUD apps changes.
            GameManager.GetLocalAircraft(out Aircraft ac);
            bool again = Dirty || ac != forAircraft || Stale(weaponGroups) || Stale(flightGroups);
            if (!again && Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + ScanEvery;
                again = AppCountChanged();
            }
            if (again)
            {
                Dirty = false;
                forAircraft = ac;
                forHud = null;
                forApps = null;
            }

            var hud = SceneSingleton<CombatHUD>.i;
            if (hud != null && hud != forHud)
            {
                forHud = hud;
                CollectWeapons(hud);
                CollectBackdrops(hud);
                CollectThreats(hud);
            }
            UnityEngine.Object apps = (UnityEngine.Object)SceneSingleton<HUDAppManager>.i ?? SceneSingleton<FlightHud>.i;
            if (apps != null && apps != forApps)
            {
                forApps = apps;
                CollectFlight();
                lastAppCount = CountApps();
            }

            SetAlpha(weaponGroups, Plugin.Cfg.HudHideGameWeapons.Value ? 0f : 1f);
            SetAlpha(flightGroups, Plugin.Cfg.HudHideGameFlight.Value ? 0f : 1f);
            SetEnabled(backdrops, !Plugin.Cfg.HudHideBackdrops.Value);
            SetAlpha(threatGroups, Plugin.Cfg.HudHideGameThreats.Value && (Plugin.Cfg.HudMissileRadar.Value || Plugin.Cfg.HudMissileAlert.Value) ? 0f : 1f);
            hidden = true;
        }

        /// <summary>True if something collected has since been destroyed (its HUD was rebuilt).</summary>
        private static bool Stale(List<CanvasGroup> groups)
        {
            foreach (CanvasGroup g in groups) if (g == null) return true;
            return false;
        }

        private static int CountApps()
        {
            try { return UnityEngine.Object.FindObjectsOfType<HUDApp>(true).Length; }
            catch { return -1; }
        }

        private static bool AppCountChanged()
        {
            int n = CountApps();
            if (n == lastAppCount) return false;
            if (lastAppCount >= 0) Plugin.Log.LogInfo($"HUD: the game's HUD apps changed ({lastAppCount} → {n}); hiding the replaced ones again.");
            lastAppCount = n;
            return true;
        }

        public static void Restore()
        {
            if (!hidden) return;
            hidden = false;
            SetAlpha(weaponGroups, 1f);
            SetAlpha(flightGroups, 1f);
            SetEnabled(backdrops, true);
            SetAlpha(threatGroups, 1f);
        }

        private static void SetEnabled(List<Graphic> images, bool on)
        {
            foreach (Graphic i in images)
                if (i != null && i.enabled != on) i.enabled = on;
        }

        private static readonly AccessTools.FieldRef<CombatHUD, GameObject> TopRightRef =
            AccessTools.FieldRefAccess<CombatHUD, GameObject>("topRightPanel");

        /// <summary>
        /// The dark translucent corner shapes are the backgrounds of the game's HUD panels
        /// (found with the F9 dump): HMDCenter/TopRightPanel (sprite "weaponsPanel", behind the old
        /// weapon readout) and HMDCenter/LowerLeftPanel (sprite "mapPanel", where the minimap used to be).
        /// Only their own Image is turned off; their children (map, markers) keep drawing.
        /// </summary>
        private static void CollectBackdrops(CombatHUD hud)
        {
            SetEnabled(backdrops, true);
            backdrops.Clear();
            AddImage(TopRightRef(hud));
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (map != null && map.hudMapAnchor != null) AddImage(map.hudMapAnchor.parent?.gameObject);
            FlightHud fh = SceneSingleton<FlightHud>.i;
            Transform hmd = fh != null ? fh.HMDCenter : null;
            if (hmd != null)
            {
                AddImage(hmd.Find("TopRightPanel")?.gameObject);
                AddImage(hmd.Find("LowerLeftPanel")?.gameObject);
            }
            Plugin.Log.LogInfo($"HUD: hiding {backdrops.Count} panel background(s): " + string.Join(", ", backdrops.ConvertAll(g => Path(g.transform))));
        }

        private static void AddImage(GameObject go)
        {
            if (go == null) return;
            Image img = go.GetComponent<Image>();
            if (img != null && !backdrops.Contains(img)) backdrops.Add(img);
        }

        private static string Path(Transform t)
        {
            string p = t.name;
            for (int i = 0; i < 4 && t.parent != null; i++) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        private static void SetAlpha(List<CanvasGroup> groups, float a)
        {
            foreach (CanvasGroup g in groups)
                if (g != null && g.alpha != a) g.alpha = a;
        }

        private static void CollectWeapons(CombatHUD hud)
        {
            SetAlpha(weaponGroups, 1f);
            weaponGroups.Clear();
            WeaponStatus ws = WeaponStatusRef(hud);
            if (ws != null)
            {
                Add(weaponGroups, ws.gameObject);
                Add(weaponGroups, WeaponPanelRef(ws)); // may live outside the WeaponStatus object
            }
            Add(weaponGroups, CmBackgroundRef(hud));
            // The top-right capacitor bar, replaced by the capacitor cell in WeaponsPanel.
            var charge = UnityEngine.Object.FindObjectOfType<ChargeIndicator>(true);
            if (charge != null) Add(weaponGroups, charge.gameObject);
            foreach (string f in CmParts)
                Add(weaponGroups, (AccessTools.Field(typeof(CombatHUD), f)?.GetValue(hud) as Component)?.gameObject);
            Log("weapon", weaponGroups);
        }

        /// <summary>
        /// The game's incoming-missile list (ThreatList: "Missile [IR] 3.8km" lines), replaced by the
        /// missile radar. Only faded out: its items also draw the missiles' track lines on the big map,
        /// which keep working.
        /// </summary>
        private static readonly AccessTools.FieldRef<CombatHUD, ThreatList> ThreatListRef =
            AccessTools.FieldRefAccess<CombatHUD, ThreatList>("threatList");

        private static void CollectThreats(CombatHUD hud)
        {
            SetAlpha(threatGroups, 1f);
            threatGroups.Clear();
            ThreatList list = null;
            try { list = ThreatListRef(hud); } catch { /* renamed in an update */ }
            if (list == null) list = UnityEngine.Object.FindObjectOfType<ThreatList>(true);
            if (list != null) Add(threatGroups, list.gameObject);
            Log("missile warning list", threatGroups);
        }

        private static void CollectFlight()
        {
            SetAlpha(flightGroups, 1f);
            flightGroups.Clear();
            try
            {
                foreach (HUDApp app in UnityEngine.Object.FindObjectsOfType<HUDApp>(true))
                {
                    if (app == null || !ReplacedApps.Contains(app.GetType().Name)) continue;
                    if (AppTypeField != null && Convert.ToInt32(AppTypeField.GetValue(app)) == 2) continue; // MFD: cockpit screen, keep
                    Add(flightGroups, app.gameObject);
                }
                FlightHud fh = SceneSingleton<FlightHud>.i;
                if (fh != null && Plugin.Cfg.HudHideGameCursors.Value)
                {
                    Add(flightGroups, fh.velocityVector != null ? fh.velocityVector.gameObject : null);
                    Add(flightGroups, fh.waterline != null ? fh.waterline.gameObject : null);
                }
                CombatHUD ch = SceneSingleton<CombatHUD>.i;
                if (ch != null && ch.targetDesignator != null && Plugin.Cfg.HudHideGameCursors.Value)
                    Add(flightGroups, ch.targetDesignator.gameObject);
                if (fh != null)
                {
                    foreach (string f in FlightHudParts)
                    {
                        object o = AccessTools.Field(typeof(FlightHud), f)?.GetValue(fh);
                        Add(flightGroups, o as GameObject ?? (o as Component)?.gameObject);
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"HUD: couldn't collect the game's flight HUD parts: {e.Message}");
            }
            Log("flight", flightGroups);
        }

        private static void Add(List<CanvasGroup> list, GameObject go)
        {
            if (go == null) return;
            var g = go.GetComponent<CanvasGroup>();
            if (g == null) g = go.AddComponent<CanvasGroup>();
            if (!list.Contains(g)) list.Add(g);
        }

        private static void Log(string what, List<CanvasGroup> list) =>
            Plugin.Log.LogInfo($"HUD: hiding {list.Count} game {what} element(s): " + string.Join(", ", list.ConvertAll(g => g.name)));
    }
}

namespace NOWT.UI
{
    /// <summary>
    /// The game (and mods such as RAH-72 Pushout, which swaps HUD apps here) set up the local player's HUD in
    /// Aircraft.SetupLocalPlayerAndUI. Runs last, so NOWT hides whatever HUD the others left behind.
    /// </summary>
    [HarmonyLib.HarmonyPatch(typeof(Aircraft), "SetupLocalPlayerAndUI")]
    internal static class HudRebuiltPatch
    {
        [HarmonyLib.HarmonyPriority(HarmonyLib.Priority.Last)]
        private static void Postfix() => GameHudHider.Dirty = true;
    }

    /// <summary>
    /// Gun sight: the game re-enables its grey boresight cross (where the gun points) every frame,
    /// right where the new HUD's nose cross sits. Switch that cross off afterwards, and the green line
    /// from the lead pip and the SHOOT / OUT OF RANGE text too (jets and helis); the lead pip and
    /// target box stay. The game turns the line back on by itself; the text is given back when the HUD is off.
    /// </summary>
    [HarmonyLib.HarmonyPatch(typeof(HUDBoresightState), nameof(HUDBoresightState.UpdateWeaponDisplay))]
    internal static class BoresightCrossPatch
    {
        private static readonly HarmonyLib.AccessTools.FieldRef<HUDBoresightState, UnityEngine.UI.Image> BoresightRef =
            HarmonyLib.AccessTools.FieldRefAccess<HUDBoresightState, UnityEngine.UI.Image>("boresight");
        private static readonly HarmonyLib.AccessTools.FieldRef<HUDBoresightState, UnityEngine.UI.Image> LineRef =
            HarmonyLib.AccessTools.FieldRefAccess<HUDBoresightState, UnityEngine.UI.Image>("line");
        private static readonly HarmonyLib.AccessTools.FieldRef<HUDBoresightState, TMPro.TextMeshProUGUI> HintRef =
            HarmonyLib.AccessTools.FieldRefAccess<HUDBoresightState, TMPro.TextMeshProUGUI>("hint");

        private static void Postfix(HUDBoresightState __instance, bool __runOriginal)
        {
            if (!__runOriginal) return; // deferred: the real call comes after the camera
            bool hide = HudRoot.Visible && Plugin.Cfg.HudHideGameCursors.Value && HudShare.Runs(Plugin.Cfg.KeepWeapons);
            var hint = HintRef(__instance);
            if (hint != null && hint.enabled == hide) hint.enabled = !hide;
            if (!hide) return;
            var img = BoresightRef(__instance);
            if (img != null && img.enabled) img.enabled = false;
            var line = LineRef(__instance);
            if (line != null && line.enabled) line.enabled = false;
        }
    }
}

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
            "GearIndicator", // replaced by SystemsLine; its voice warnings keep playing
        };

        private static readonly FieldInfo AppTypeField = AccessTools.Field(typeof(HUDApp), "type");

        private static readonly List<CanvasGroup> weaponGroups = new List<CanvasGroup>();
        private static readonly List<CanvasGroup> flightGroups = new List<CanvasGroup>();
        private static readonly List<CanvasGroup> cursorGroups = new List<CanvasGroup>();

        /// <summary>The game's cursors (velocity vector, waterline, designator, boresight) go only while NOWT-MouseFlight's crosshair replaces them.</summary>
        public static bool HideCursors => Plugin.Cfg.HudHideGameCursors.Value && NowtCore.MouseFlightActive;
        private static readonly List<Graphic> backdrops = new List<Graphic>();
        private static readonly List<CanvasGroup> threatGroups = new List<CanvasGroup>();
        private static readonly List<Renderer> physicalRenderers = new List<Renderer>();
        private static UnityEngine.Object forPhysical;
        private static float nextPhysicalScan;
        private static bool physicalHidden;
        private static CombatHUD forHud;
        private static UnityEngine.Object forApps;
        private static bool hidden;

        public static void Hide()
        {
            var hud = SceneSingleton<CombatHUD>.i;
            if (hud != null && hud != forHud)
            {
                forHud = hud;
                CollectWeapons(hud);
                CollectBackdrops(hud);
                CollectThreats(hud);
                if (hud.iconLayer != null)
                    Plugin.Log.LogInfo($"HUD: marker layer '{Path(hud.iconLayer)}', active {hud.iconLayer.gameObject.activeInHierarchy}, {hud.iconLayer.childCount} icon(s).");
            }
            UnityEngine.Object apps = (UnityEngine.Object)SceneSingleton<HUDAppManager>.i ?? SceneSingleton<FlightHud>.i;
            if (apps != null && apps != forApps)
            {
                forApps = apps;
                CollectFlight();
            }

            SetAlpha(weaponGroups, Plugin.Cfg.HudHideGameWeapons.Value ? 0f : 1f);
            SetAlpha(flightGroups, Plugin.Cfg.HudHideGameFlight.Value ? 0f : 1f);
            SetAlpha(cursorGroups, HideCursors ? 0f : 1f);
            HidePhysical(Plugin.Cfg.HudHideGameFlight.Value);
            SetEnabled(backdrops, !Plugin.Cfg.HudHideBackdrops.Value);
            SetAlpha(threatGroups, Plugin.Cfg.HudHideGameThreats.Value && Plugin.Cfg.HudMissileRadar.Value ? 0f : 1f);
            hidden = true;
        }

        public static void Restore()
        {
            if (!hidden) return;
            hidden = false;
            SetAlpha(weaponGroups, 1f);
            SetAlpha(flightGroups, 1f);
            SetAlpha(cursorGroups, 1f);
            HidePhysical(false);
            SetEnabled(backdrops, true);
            SetAlpha(threatGroups, 1f);
        }

        /// <summary>
        /// 0.35's 3D HUD (the cockpit glass) has its own copy of each gauge (PhysicalSpeedGauge for SpeedGauge, ...):
        /// world-space text and meshes, so no CanvasGroup. The ones whose flat gauge the new HUD replaces stop drawing
        /// (forceRenderingOff, which the game never touches); their scripts keep running. Rescanned every second for parts made later.
        /// </summary>
        private static void HidePhysical(bool hide)
        {
            if (hide)
            {
                var root = SceneSingleton<NuclearOption.PhysicalHUD.PhysicalHUDRoot>.i;
                if (root != forPhysical || Time.unscaledTime >= nextPhysicalScan)
                {
                    forPhysical = root;
                    nextPhysicalScan = Time.unscaledTime + 1f;
                    int before = physicalRenderers.Count;
                    CollectPhysical(root);
                    if (physicalRenderers.Count != before)
                        Plugin.Log.LogInfo($"HUD: hiding {physicalRenderers.Count} renderer(s) of the game's 3D HUD gauges.");
                }
            }
            if (!hide && !physicalHidden) return;
            physicalHidden = hide;
            for (int i = physicalRenderers.Count - 1; i >= 0; i--)
            {
                Renderer r = physicalRenderers[i];
                if (r == null) { physicalRenderers.RemoveAt(i); continue; }
                if (r.forceRenderingOff != hide) r.forceRenderingOff = hide;
            }
        }

        private static Aircraft droneCheckedFor;
        private static bool isDrone;

        /// <summary>A drone (Q-4D Hammerhead) has no cockpit: its 3D HUD floats over the nose camera instead of sitting on a glass.</summary>
        private static bool IsDrone(Aircraft a)
        {
            if (a == null) return false;
            if (a != droneCheckedFor)
            {
                droneCheckedFor = a;
                isDrone = a.GetComponentInChildren<Cockpit>(true) == null;
            }
            return isDrone;
        }

        /// <summary>
        /// The game puts the aircraft's 3D HUD gauges (its PhysicalHUDExtras) under the reticle mount, which is also
        /// where the weapon reticles go: a renderer belongs to a gauge when that gauge is its nearest app, and never
        /// when it sits in a weapon reticle (PhysicalHUDWeaponState). On a drone, everything on the HUD goes except the
        /// target camera screen and the weapon reticles; the markers (HMD) stay.
        /// </summary>
        private static void CollectPhysical(NuclearOption.PhysicalHUD.PhysicalHUDRoot root)
        {
            foreach (Renderer r in physicalRenderers) if (r != null) r.forceRenderingOff = false;
            physicalRenderers.Clear();
            physicalHidden = false;
            if (root == null) return;
            try
            {
                bool drone = IsDrone(SceneSingleton<CombatHUD>.i?.aircraft);
                Transform hmd = root.HMDCenter;
                Transform center = root.HUDCenterController != null ? root.HUDCenterController.transform : null;
                if (drone && center != null)
                {
                    foreach (Renderer r in center.GetComponentsInChildren<Renderer>(true))
                    {
                        if (hmd != null && r.transform.IsChildOf(hmd)) continue;
                        if (r.GetComponentInParent<NuclearOption.PhysicalHUD.PhysicalHUDWeaponState>(true) != null) continue;
                        if (r.GetComponentInParent<NuclearOption.PhysicalHUD.PhysicalTargetScreen>(true) != null) continue;
                        physicalRenderers.Add(r);
                    }
                    return;
                }
                foreach (var app in root.GetComponentsInChildren<NuclearOption.PhysicalHUD.PhysicalHUDApp>(true))
                {
                    if (app == null) continue;
                    Type legacy = app.LegacyAppType;
                    if (legacy == null || !ReplacedApps.Contains(legacy.Name)) continue;
                    foreach (Renderer r in app.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r.GetComponentInParent<NuclearOption.PhysicalHUD.PhysicalHUDApp>(true) != app) continue;
                        if (r.GetComponentInParent<NuclearOption.PhysicalHUD.PhysicalHUDWeaponState>(true) != null) continue;
                        physicalRenderers.Add(r);
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"HUD: couldn't collect the game's 3D HUD gauges: {e.Message}");
            }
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
            // The top-right capacitor bar, replaced by CapacitorCard.
            var charge = GameHudParts.First<ChargeIndicator>() ?? UnityEngine.Object.FindObjectOfType<ChargeIndicator>(true);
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
            if (list == null) list = GameHudParts.First<ThreatList>() ?? UnityEngine.Object.FindObjectOfType<ThreatList>(true);
            if (list != null) Add(threatGroups, list.gameObject);
            Log("missile warning list", threatGroups);
        }

        private static void CollectFlight()
        {
            SetAlpha(flightGroups, 1f);
            flightGroups.Clear();
            SetAlpha(cursorGroups, 1f);
            cursorGroups.Clear();
            try
            {
                foreach (HUDApp app in GameHudParts.All<HUDApp>())
                {
                    if (app == null || !ReplacedApps.Contains(app.GetType().Name)) continue;
                    if (AppTypeField != null && Convert.ToInt32(AppTypeField.GetValue(app)) == 2) continue; // MFD: cockpit screen, keep
                    Add(flightGroups, app.gameObject);
                }
                FlightHud fh = SceneSingleton<FlightHud>.i;
                if (fh != null)
                {
                    Add(cursorGroups, fh.velocityVector != null ? fh.velocityVector.gameObject : null);
                    Add(cursorGroups, fh.waterline != null ? fh.waterline.gameObject : null);
                }
                CombatHUD ch = SceneSingleton<CombatHUD>.i;
                if (ch != null && ch.targetDesignator != null)
                    Add(cursorGroups, ch.targetDesignator.gameObject);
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
            Log("cursor", cursorGroups);
        }

        private static void Add(List<CanvasGroup> list, GameObject go)
        {
            if (go == null) return;
            // 0.35 can reparent the world markers' layer (enemy and missile icons): never fade a parent of it.
            Transform icons = SceneSingleton<CombatHUD>.i?.iconLayer;
            if (icons != null && icons.IsChildOf(go.transform))
            {
                Plugin.Log.LogWarning($"HUD: not hiding '{Path(go.transform)}': it holds the marker layer '{Path(icons)}'.");
                return;
            }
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
            bool hide = HudRoot.Visible && GameHudHider.HideCursors;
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

namespace NOWT.UI
{
    /// <summary>
    /// 0.35's 3D HUD (HUDModeManager, Physical3D by default) turns the game's flat unit markers (enemies,
    /// missiles) off and draws them on the cockpit's HUD glass, which only shows in first person. Outside the
    /// cockpit, turn the flat markers back on so third person keeps them.
    /// </summary>
    [HarmonyLib.HarmonyPatch(typeof(CombatHUD), "UpdateMarkers")]
    internal static class ChaseMarkersPatch
    {
        /// <summary>True while the 3D HUD is on but the camera is outside the cockpit (its glass can't be seen).</summary>
        public static bool FlatOverride
        {
            get
            {
                var mode = SceneSingleton<NuclearOption.PhysicalHUD.HUDModeManager>.i;
                var csm = SceneSingleton<CameraStateManager>.i;
                return mode != null && mode.IsPhysical3D && !(csm != null && csm.currentState == csm.cockpitState);
            }
        }

        private static void Prefix(CombatHUD __instance)
        {
            var mode = SceneSingleton<NuclearOption.PhysicalHUD.HUDModeManager>.i;
            bool want = mode == null || !mode.IsPhysical3D || FlatOverride;
            if (__instance.drawUnitMarkers != want) __instance.drawUnitMarkers = want;
        }
    }

    /// <summary>
    /// Same for the selected target's name and distance text (targetInfo): with the 3D HUD on, the game
    /// fills it in but keeps it hidden. Outside the cockpit, show it when the game has something to show.
    /// </summary>
    [HarmonyLib.HarmonyPatch(typeof(CombatHUD), "ShowTargetInfo")]
    internal static class ChaseTargetInfoPatch
    {
        internal static bool lastShown;
        private static void Postfix(bool __result) => lastShown = __result;
    }

    [HarmonyLib.HarmonyPatch(typeof(CombatHUD), "LateUpdate")]
    internal static class ChaseTargetInfoShowPatch
    {
        private static readonly HarmonyLib.AccessTools.FieldRef<CombatHUD, TMPro.TextMeshProUGUI> InfoRef =
            HarmonyLib.AccessTools.FieldRefAccess<CombatHUD, TMPro.TextMeshProUGUI>("targetInfo");

        private static void Prefix() => ChaseTargetInfoPatch.lastShown = false;

        private static void Postfix(CombatHUD __instance)
        {
            if (!ChaseTargetInfoPatch.lastShown || !ChaseMarkersPatch.FlatOverride) return;
            var info = InfoRef(__instance);
            if (info != null && !info.enabled) info.enabled = true;
        }
    }
}

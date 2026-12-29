using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The name of the enemy unit a click on the lock button would take, under that unit's marker, so you know what you
    /// lock when several stand close together. The idea is UI Plus's (deworadityapanji-ai, MIT).
    ///
    /// It looks where the game's click looks (CombatHUD.TargetSelect): at the markers within 100 pixels of the lock
    /// circle, or with the 3D HUD at those on the glass. The game's own AssessUnitPriority ranks them, so weapon, distance
    /// and NOWT-Tweaks' lock rules count as they do for the click. When neither has a marker near the circle the game
    /// goes through everything your side tracks; no name shows for that. A friendly pick shows none either: the game
    /// already names the friendly aircraft you look at.
    /// </summary>
    internal class NextTargetName
    {
        private const float Reach = 100f;       // screen pixels around the lock circle, as the game
        private const float LookEvery = 0.1f;   // seconds between picks; the name follows its unit every frame
        private const float Below = 18f;        // from the marker's middle to the name

        private static readonly AccessTools.FieldRef<CombatHUD, List<HUDUnitMarker>> Markers =
            AccessTools.FieldRefAccess<CombatHUD, List<HUDUnitMarker>>("markers");
        private static readonly AccessTools.FieldRef<CombatHUD, List<Unit>> Targets =
            AccessTools.FieldRefAccess<CombatHUD, List<Unit>>("targetList");
        private static readonly Func<CombatHUD, Unit, Vector3, Vector2, float> Priority =
            AccessTools.MethodDelegate<Func<CombatHUD, Unit, Vector3, Vector2, float>>(AccessTools.Method(typeof(CombatHUD), "AssessUnitPriority"));

        private readonly TextMeshProUGUI label;
        private Unit pick;
        private float nextLook;
        private bool broken;

        public NextTargetName(Transform parent)
        {
            label = HudB.Label(parent, "NextTarget", 14f, TextAlignmentOptions.Top);
            Vector2 mid = new Vector2(0.5f, 0.5f);
            Ui.Place(label.rectTransform, mid, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(320f, 20f));
            HudB.Shadowed(label);
            label.gameObject.SetActive(false);
        }

        public void Hide()
        {
            pick = null;
            nextLook = 0f;
            if (label.gameObject.activeSelf) label.gameObject.SetActive(false);
        }

        /// <summary>An error here costs only the name, not the HUD.</summary>
        public void Update(Aircraft ac)
        {
            if (broken) return;
            try
            {
                if (!Draw(ac)) Hide();
            }
            catch (Exception e)
            {
                broken = true;
                Hide();
                Plugin.Log.LogWarning($"HUD: can't tell what the lock button would take, so no name shows for it: {e}");
            }
        }

        private bool Draw(Aircraft ac)
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            if (!Plugin.Cfg.HudNextTarget.Value || Cursor.visible || hud == null || hud.aircraft != ac || hud.targetDesignator == null || ac.NetworkHQ == null)
                return false;
            if (Time.unscaledTime >= nextLook)
            {
                Unit found = Pick(hud);
                nextLook = Time.unscaledTime + LookEvery;
                if (found != null && found != pick)
                    Ui.SetText(label, MissionsScreen.Esc(AceUnits.Called(found)));
                pick = found;
            }
            Camera cam = SceneSingleton<CameraStateManager>.i?.mainCamera;
            if (pick == null || pick.disabled || pick.NetworkHQ == ac.NetworkHQ || cam == null) { label.gameObject.SetActive(false); return true; }
            bool seen = ac.NetworkHQ.TryGetKnownPosition(pick, out GlobalPosition at) & HudCanvas.WorldToCanvas(cam, at.ToLocalPosition(), out Vector2 p);
            if (label.gameObject.activeSelf != seen) label.gameObject.SetActive(seen);
            if (seen) label.rectTransform.anchoredPosition = p + new Vector2(0f, -Below);
            return true;
        }

        private static Unit Pick(CombatHUD hud)
        {
            Vector3 circle = hud.targetDesignator.transform.position;
            TargetListSelector filters = SceneSingleton<TargetListSelector>.i;
            List<Unit> locked = Targets(hud);
            Unit best = null;
            float most = float.NegativeInfinity;

            void Weigh(Unit unit, Vector2 at)
            {
                if (unit == null || unit.disabled || unit == hud.aircraft) return;
                if (((Vector2)circle - at).sqrMagnitude > Reach * Reach) return;
                if (locked != null && locked.Contains(unit)) return;
                if (filters != null && filters.CheckExclusions(unit)) return;
                float priority = Priority(hud, unit, circle, at);
                if (priority <= most) return;
                most = priority;
                best = unit;
            }

            if (hud.drawUnitMarkers)
            {
                foreach (HUDUnitMarker m in Markers(hud))
                    if (m?.image != null && m.image.enabled) Weigh(m.unit, m.image.transform.position);
                return best;
            }
            PhysicalHUDMarkerManager glass = PhysicalHUDMarkerManager.i;
            if (glass == null || glass.ActiveMarkerCount == 0) return null;
            var shown = glass.ActiveMarkers;
            for (int i = 0; i < shown.Length; i++)
                if (UnitRegistry.TryGetUnit(new PersistentID { Id = shown[i].persistentId }, out Unit unit)) Weigh(unit, shown[i].screenPos);
            return best;
        }
    }
}

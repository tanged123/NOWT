using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.Networking;
using Rewired;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;
using SS = NOWT.UI.SettingsScreen;

namespace NOWT.UI
{
    /// <summary>
    /// The unit the camera follows when it isn't your own aircraft: who it is, speed, height, G, target, what it is
    /// doing, missiles on their way to it, its weapons (your side only, like the game) and the keys that matter there.
    /// Takes the place of the game's row of boxes along the bottom (UnitDebug), which keeps running unseen: the G
    /// figure is read from it. Two keys step through the aircraft of the watched side, which the game has code for but
    /// no key. After an error the game's boxes return.
    /// </summary>
    internal static class SpectatorPanel
    {
        private const float W = 1080, H = 150, Pad = 20, In = W - 2 * Pad, Bottom = 14, CellY = 54, HintY = 106;
        private const float WarnW = 560, WarnH = 38;
        private const float GunW = 270, GunRow = 26, GunPad = 10;
        private const float Every = 0.1f, ScanEvery = 0.25f; // seconds between two reads; between two looks for missiles

        private static readonly AccessTools.FieldRef<UnitDebug, GameObject> GameMain = AccessTools.FieldRefAccess<UnitDebug, GameObject>("mainPanel");
        private static readonly AccessTools.FieldRef<UnitDebug, GameObject> GameWeapons = AccessTools.FieldRefAccess<UnitDebug, GameObject>("weaponStationsPanel");
        private static readonly AccessTools.FieldRef<UnitDebug, GameObject> GameLookAt = AccessTools.FieldRefAccess<UnitDebug, GameObject>("lookAtPanel");
        private static readonly AccessTools.FieldRef<UnitDebug, TMP_Text> GameG = AccessTools.FieldRefAccess<UnitDebug, TMP_Text>("gForce");

        private static UnitDebug game;
        private static readonly List<CanvasGroup> veils = new List<CanvasGroup>();
        private static bool failed, veiled;
        private static float nextFind, nextRead, nextScan;

        private static RectTransform layer, panel, hints, warn, guns;
        private static Image sideBar;
        private static TextMeshProUGUI name, tags, warnText;
        private static Neon warnNeon;
        private static readonly Cell[] cells = new Cell[6];
        private static readonly List<(TextMeshProUGUI name, TextMeshProUGUI count)> gunRows = new List<(TextMeshProUGUI, TextMeshProUGUI)>();

        private static Unit unit;
        private static Turret turret;
        private static ShipAI shipAI;
        private static bool hintsOwnAircraft;
        private static int missiles;
        private static float nearest;

        private sealed class Cell { public RectTransform root; public TextMeshProUGUI caption, value; public float weight; }

        public static void LateUpdate()
        {
            if (failed) return;
            try
            {
                bool on = Plugin.Cfg.HudSpectator.Value && Plugin.Cfg.NewHud.Value && !ModCompat.UiPlus.OwnsHud && Plugin.AllowedHere();
                Find();
                if (veiled != on) Veil(on);
                Unit watched = on && game != null ? Watched() : null;
                if (watched == null) { Hide(); return; }
                if (layer == null) Build();
                bool ownAircraft = OwnAircraft();
                if (watched != unit || !layer.gameObject.activeSelf || ownAircraft != hintsOwnAircraft) Start(watched, ownAircraft);
                if (!ownAircraft) Keys();
                Place();
                if (Time.unscaledTime < nextRead) return;
                nextRead = Time.unscaledTime + Every;
                Read();
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Spectator panel error, using the game's own from now on: {e}");
                try { Hide(); Veil(false); } catch { /* the scene is going away */ }
            }
        }

        /// <summary>The game's boxes belong to the mission's scene, so every mission has new ones.</summary>
        private static void Find()
        {
            if (game != null || Time.unscaledTime < nextFind) return;
            nextFind = Time.unscaledTime + 1f;
            veils.Clear();
            veiled = false;
            GameplayUI ui = SceneSingleton<GameplayUI>.i;
            if (ui != null) game = ui.GetComponentInChildren<UnitDebug>(true);
            if (game == null) game = UnityEngine.Object.FindFirstObjectByType<UnitDebug>(FindObjectsInactive.Include);
        }

        /// <summary>Makes the game's boxes invisible. Switching them off wouldn't last: the game turns them on again.</summary>
        private static void Veil(bool on)
        {
            if (game == null) return;
            if (veils.Count == 0)
                foreach (GameObject g in new[] { GameMain(game), GameWeapons(game), GameLookAt(game) })
                {
                    if (g == null) continue;
                    CanvasGroup c = g.GetComponent<CanvasGroup>();
                    veils.Add(c != null ? c : g.AddComponent<CanvasGroup>());
                }
            foreach (CanvasGroup c in veils)
                if (c != null) { c.alpha = on ? 0f : 1f; c.blocksRaycasts = !on; }
            veiled = on;
        }

        private static bool OwnAircraft() => GameManager.GetLocalAircraft(out Aircraft own) && !own.disabled;

        /// <summary>The unit to show, or null: your own aircraft has the flight HUD, and menus and the map come first.</summary>
        private static Unit Watched()
        {
            if (PlayerSettings.cinematicMode || GameplayUI.GameIsPaused || DynamicMap.mapMaximized || SpawnScreen.Visible || HangarScreen.Visible
                || ModCompat.GroundControl.CommanderActive || ModCompat.AcesHigh.IntroCinematic) return null;
            CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
            if (cam == null || cam.followingUnit == null || cam.currentState == null
                || cam.currentState == cam.selectionState || cam.currentState == cam.encyclopediaState) return null;
            if (GameManager.GetLocalAircraft(out Aircraft own) && own == cam.followingUnit && !own.disabled) return null;
            return cam.followingUnit;
        }

        private static void Hide()
        {
            unit = null;
            if (layer != null && layer.gameObject.activeSelf) layer.gameObject.SetActive(false);
        }

        /// <summary>Above what NO Aces High draws along the bottom, like the flight HUD's panels.</summary>
        private static void Place()
        {
            float up = 0f, canvasH = HudCanvas.Rect.rect.height;
            if (!AcesHud.Restyling)
                up = Mathf.Max(ForeignHudMath.BottomInset(ModCompat.AcesHigh.HealthTop, ModCompat.AcesHigh.BottomBand, canvasH),
                    ForeignHudMath.BottomInset(ModCompat.AcesHigh.ThreatTop, ModCompat.AcesHigh.BottomBand, canvasH));
            if (layer.offsetMin.y != up) layer.offsetMin = new Vector2(0f, up);
        }

        // ---------- building ----------

        private static void Build()
        {
            layer = HudCanvas.Layer("NOWT.Spectator", 0);
            panel = SS.NBox(layer, "Panel", 0, 0, W, H, out _, 20f).rectTransform;
            Dock(panel, 0.5f, 0f, Bottom);

            sideBar = MenuKit.Box(panel, "Side", Pad, 16, 5, 28, Color.white);
            name = SS.W(panel, "Name", 16, S.White, Pad + 18, 12, 560, 36, spacing: 0.06f);
            name.overflowMode = TextOverflowModes.Ellipsis;
            tags = SS.W(panel, "Tags", 11, S.Dim, W - Pad - 440, 12, 440, 36, TextAlignmentOptions.MidlineRight, 0.08f);
            tags.overflowMode = TextOverflowModes.Ellipsis;

            string[] captions = { "SPEED", "ALTITUDE", "LOAD", "CONDITION", "TARGET", "DOING" };
            for (int i = 0; i < cells.Length; i++)
            {
                RectTransform c = MenuKit.TL(panel, captions[i], 0, CellY, 100, 48);
                TextMeshProUGUI caption = SS.W(c, "Caption", 8, S.Dim, 0, 0, 200, 16);
                caption.text = captions[i];
                cells[i] = new Cell { root = c, caption = caption, value = HangarScreen.Cut(c, "Value", Fc.TextMedium, 22, S.White, 0, 16, 100, 30) };
            }
            MenuKit.Box(panel, "Rule", Pad, HintY - 1, In, 1, SS.RowLine);

            warn = SS.NBox(layer, "Missiles", 0, 0, WarnW, WarnH, out warnNeon).rectTransform;
            Dock(warn, 0.5f, 0f, Bottom + H + 12);
            warnText = SS.W(warn, "Text", 14, S.White, 0, 0, WarnW, WarnH, TextAlignmentOptions.Center, 0.1f);

            guns = SS.NBox(layer, "Weapons", 0, 0, GunW, 100, out _).rectTransform;
            Dock(guns, 1f, -10f, Bottom);
        }

        /// <summary>Stands a box on the bottom edge: ax 0.5 in the middle, 1 at the right.</summary>
        private static void Dock(RectTransform rt, float ax, float x, float y)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(ax, 0f);
            rt.anchoredPosition = new Vector2(x, y);
        }

        // ---------- a unit comes into view ----------

        private static void Start(Unit watched, bool ownAircraft)
        {
            unit = watched;
            nextRead = nextScan = 0f;
            missiles = 0;
            turret = unit is Aircraft ? null : unit.GetComponentInChildren<Turret>();
            shipAI = unit is Ship ? unit.GetComponent<ShipAI>() : null;
            layer.gameObject.SetActive(true);

            bool building = unit is Building, flies = unit is Aircraft || unit is Missile;
            bool aims = unit is Aircraft || unit is Missile || turret != null, talks = unit is Aircraft || shipAI != null;
            float[] weights = { building ? 0 : 1.4f, building || unit is Ship || unit is GroundVehicle ? 0 : 1.4f, flies ? 1f : 0, flies || unit is PilotDismounted ? 0 : 1.4f, aims ? 3.1f : 0, talks ? 3.1f : 0 };
            float[] left = SpectatorText.Columns(In, weights);
            float sum = 0f;
            foreach (float w in weights) sum += w;
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i].weight = weights[i];
                cells[i].root.gameObject.SetActive(weights[i] > 0f);
                if (!(weights[i] > 0f)) continue;
                float w = In * weights[i] / sum - 14;
                MenuKit.Move(cells[i].root, Pad + left[i], CellY, w, 48);
                cells[i].value.rectTransform.sizeDelta = new Vector2(w, 30);
            }

            FactionHQ hq = unit.NetworkHQ;
            bool known = GameManager.GetLocalHQ(out FactionHQ mine) && mine != null && hq != null;
            sideBar.color = hq == null ? S.Faint : !known ? S.White : hq == mine ? Ui.HudInk : Ui.HudHostile;
            string pilot = unit is Aircraft ac && ac.Player != null ? ac.Player.GetDisplayName(PlayerNameContext.Other) : "";
            string called = unit.unitName ?? "";
            Ui.SetText(name, string.IsNullOrEmpty(pilot) || called.Contains(pilot) ? called : $"{called}  {pilot}");
            Ui.SetText(tags, Tags(hq, known, mine));
            BuildHints(ownAircraft);
        }

        /// <summary>"ACE, BLACK MERIDIAN, TIER 3   ELITE   ENEMY": what sets this one apart, its side last.</summary>
        private static string Tags(FactionHQ hq, bool known, FactionHQ mine)
        {
            var parts = new List<string>();
            if (unit is Aircraft ac)
            {
                if (AceUnits.IsAce(ac))
                {
                    AceUnits.Squadron(ac, out string squadron, out int tier);
                    string s = string.IsNullOrEmpty(squadron) ? "ACE" : $"ACE, {squadron.ToUpperInvariant()}";
                    parts.Add(Coloured(tier > 0 ? $"{s}, TIER {tier}" : s, S.Gold));
                }
                else
                {
                    AircraftTags t = ModCompat.ModpackBalance.TagsOf(ac.definition != null ? ac.definition.jsonKey : null);
                    if (t.Tier >= 0) parts.Add(AircraftTags.TierLabels[t.Tier]);
                }
            }
            if (hq == null || hq.faction == null) parts.Add("NEUTRAL");
            else if (known) parts.Add(Coloured(hq == mine ? "FRIENDLY" : "ENEMY", hq == mine ? Ui.HudInk : Ui.HudHostile));
            else parts.Add((hq.faction.factionExtendedName ?? hq.faction.factionName ?? "").ToUpperInvariant());
            return string.Join("    ", parts);
        }

        private static string Coloured(string s, Color c) => $"<color={Ui.Hex(c)}>{s}</color>";

        private static void BuildHints(bool ownAircraft)
        {
            hintsOwnAircraft = ownAircraft;
            if (hints != null) UnityEngine.Object.Destroy(hints.gameObject);
            hints = MenuKit.TL(panel, "Hints", 0, HintY, In, 56);
            string next = KeyCapture.Name(Plugin.Cfg.SpectateNextKey.Value), previous = KeyCapture.Name(Plugin.Cfg.SpectatePreviousKey.Value);
            float x = 0f;
            if (!ownAircraft)
            {
                Hint(previous, "PREVIOUS", ref x);
                Hint(next, "NEXT AIRCRAFT", ref x);
                Hint(GameKey("Change Spectate Faction"), "NEAREST ENEMY", ref x);
            }
            Hint(GameKey("Cycle Look At"), "HOLD: SEE ITS TARGET", ref x);
            Hint(GameKey("Map"), ownAircraft ? "MAP" : "MAP AND HANGAR", ref x);
            if (x <= 0f) return;
            x -= 26f;
            float scale = Mathf.Min(0.78f, In / x);
            hints.localScale = new Vector3(scale, scale, 1f);
            hints.anchoredPosition = new Vector2((W - x * scale) / 2f, -(HintY + (H - HintY - 56f * scale) / 2f));
        }

        private static void Hint(string key, string what, ref float x)
        {
            if (!string.IsNullOrEmpty(key)) x = MissionsScreen.KeyHint(hints, x, key, what) + 26f;
        }

        /// <summary>The key or mouse button one of the game's actions is on; empty when it has none.</summary>
        private static string GameKey(string action)
        {
            Rewired.Player p = GameManager.playerInput;
            if (p == null) return "";
            ActionElementMap key = p.controllers.maps.GetFirstElementMapWithAction(ControllerType.Keyboard, action, true);
            if (key != null) return KeyCapture.Name(key.keyCode, KeyCapture.Flags(key));
            ActionElementMap button = p.controllers.maps.GetFirstElementMapWithAction(ControllerType.Mouse, action, true);
            return button != null ? KeyCapture.Name(KeyCapture.MouseKey(button.elementIdentifierName)) : "";
        }

        // ---------- keys ----------

        private static void Keys()
        {
            if (Cursor.visible) return; // a menu or the chat box has the keys
            int dir = Pressed(Plugin.Cfg.SpectateNextKey.Value) ? 1 : Pressed(Plugin.Cfg.SpectatePreviousKey.Value) ? -1 : 0;
            if (dir != 0) Step(dir);
        }

        private static bool Pressed(KeyCode k) => k != KeyCode.None && Input.GetKeyDown(k);

        /// <summary>
        /// The next or previous aircraft of the watched unit's side. Like the game's own switch, it only offers what
        /// your side is tracking, so it gives away nothing the map doesn't show.
        /// </summary>
        private static void Step(int dir)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            FactionHQ mine = map != null ? map.HQ : null;
            var list = new List<Aircraft>();
            foreach (Unit u in UnitRegistry.allUnits)
                if (u is Aircraft a && a != null && !a.disabled && a.NetworkHQ == unit.NetworkHQ && (mine == null || mine.IsTargetBeingTracked(a))) list.Add(a);
            int i = SpectatorText.Step(list.Count, unit is Aircraft now ? list.IndexOf(now) : -1, dir);
            if (i < 0 || list[i] == unit) return;
            SceneSingleton<CameraStateManager>.i.SetFollowingUnit(list[i]);
            if (map == null) return;
            map.DeselectAllIcons();
            map.SelectIcon(list[i]);
        }

        // ---------- contents ----------

        private static void Read()
        {
            bool gone = unit.disabled;
            float height = unit.GlobalPosition().y, sound = LevelInfo.GetSpeedOfSound(height);
            Set(0, unit is GroundVehicle ? UnitConverter.SpeedReadingGround(unit.speed)
                : unit.speed > sound ? $"M {unit.speed / sound:F2}" : UnitConverter.SpeedReading(unit.speed));
            Set(1, UnitConverter.AltitudeReading(unit.radarAlt));
            TMP_Text g = GameG(game);
            Set(2, g != null ? g.text : "");
            float condition = Condition();
            Set(3, SpectatorText.Condition(condition, gone), gone || condition < 0.35f ? S.Red : S.White);
            // While a key turns the camera to another unit, that one is named in the target's place.
            bool looking = SceneSingleton<CameraStateManager>.i.orbitState.TryGetLookAtUnit(out Unit target);
            if (!looking) target = gone ? null : Target();
            Ui.SetText(cells[4].caption, looking ? "LOOKING AT" : "TARGET");
            string aim = target == null ? "None" : !looking && unit is Missile
                ? $"{target.unitName}, {UnitConverter.DistanceReading(Vector3.Distance(target.transform.position, unit.transform.position))}" : target.unitName;
            Set(4, aim, target != null ? S.White : S.Dim);
            string doing = gone ? "Destroyed" : SpectatorText.Doing(State());
            Set(5, doing.Length > 0 ? doing : "Unknown", gone ? S.Red : doing.Length > 0 ? S.White : S.Dim);

            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + ScanEvery;
                Scan(gone);
                ReadWeapons(gone);
            }
            bool warned = missiles > 0;
            if (warn.gameObject.activeSelf != warned) warn.gameObject.SetActive(warned);
            if (!warned) return;
            Ui.SetText(warnText, SpectatorText.Incoming(missiles, UnitConverter.DistanceReading(nearest)));
            warnText.color = Ui.HudAlert;
            warnNeon.SetTube(Ui.HudAlert, Ui.HudAlert);
        }

        private static void Set(int cell, string text, Color? color = null)
        {
            if (!(cells[cell].weight > 0f)) return;
            Ui.SetText(cells[cell].value, text);
            if (color.HasValue && cells[cell].value.color != color.Value) cells[cell].value.color = color.Value;
        }

        /// <summary>What is left of the unit's parts, 0 to 1.</summary>
        private static float Condition()
        {
            if (unit.partLookup == null || unit.partLookup.Count == 0) return 1f;
            float left = 0f;
            foreach (UnitPart part in unit.partLookup)
                if (part != null) left += Mathf.Clamp01(part.hitPoints / 100f);
            return left / unit.partLookup.Count;
        }

        private static Unit Target()
        {
            if (unit is Missile m) return UnitRegistry.TryGetUnit(m.targetID, out Unit t) ? t : null;
            if (unit is Aircraft a)
            {
                List<Unit> list = a.weaponManager != null ? a.weaponManager.GetTargetList() : null;
                return list != null && list.Count > 0 ? list[0] : null;
            }
            return turret != null ? turret.GetTarget() : null;
        }

        private static string State()
        {
            if (shipAI != null) return shipAI.state.ToString();
            return unit is Aircraft a && a.pilots != null && a.pilots.Length > 0 && a.pilots[0] != null ? a.pilots[0].GetCurrentState() : "";
        }

        /// <summary>Counts the live missiles guiding on the watched unit and finds the nearest.</summary>
        private static void Scan(bool gone)
        {
            missiles = 0;
            nearest = float.MaxValue;
            if (gone) return;
            foreach (Unit u in UnitRegistry.allUnits)
            {
                if (!(u is Missile m) || m == null || m.disabled || m == unit || m.targetID != unit.persistentID) continue;
                missiles++;
                nearest = Mathf.Min(nearest, Vector3.Distance(m.transform.position, unit.transform.position));
            }
        }

        private static readonly List<WeaponInfo> infos = new List<WeaponInfo>();

        /// <summary>The weapons left, one row a kind. Your own side's only, or everyone's when you are on no side.</summary>
        private static void ReadWeapons(bool gone)
        {
            infos.Clear();
            GameManager.GetLocalFaction(out Faction mine);
            if (!gone && (mine == null || (unit.NetworkHQ != null && unit.NetworkHQ.faction == mine)))
                foreach (WeaponStation w in unit.weaponStations)
                    if (w != null && w.WeaponInfo != null && !infos.Contains(w.WeaponInfo)) infos.Add(w.WeaponInfo);
            guns.gameObject.SetActive(infos.Count > 0);
            if (infos.Count == 0) return;
            infos.Sort((a, b) => a.costPerRound.CompareTo(b.costPerRound));
            guns.sizeDelta = new Vector2(GunW, infos.Count * GunRow + 2 * GunPad);
            for (int i = 0; i < Mathf.Max(infos.Count, gunRows.Count); i++)
            {
                if (i >= gunRows.Count)
                {
                    float y = GunPad + i * GunRow;
                    TextMeshProUGUI n = HangarScreen.Cut(guns, "Weapon", Fc.TextMedium, 17, S.Body, 14, y, 160, GunRow);
                    gunRows.Add((n, S.Label(guns, "Count", Fc.TextMedium, 17, S.White, 174, y, GunW - 188, GunRow, 0f, TextAlignmentOptions.MidlineRight)));
                }
                bool used = i < infos.Count;
                gunRows[i].name.gameObject.SetActive(used);
                gunRows[i].count.gameObject.SetActive(used);
                if (!used) continue;
                int left = 0, full = 0, spare = 0;
                foreach (WeaponStation w in unit.weaponStations)
                {
                    if (w == null || w.WeaponInfo != infos[i]) continue;
                    left += w.Ammo;
                    full += w.FullAmmo;
                    spare += w.GetAmmoTotal() - w.Ammo;
                }
                Ui.SetText(gunRows[i].name, infos[i].weaponName);
                Ui.SetText(gunRows[i].count, spare > 0 ? $"{left}/{full} +{spare}" : $"{left}/{full}");
                gunRows[i].count.color = left > 0 ? S.White : S.Faint;
            }
        }
    }
}

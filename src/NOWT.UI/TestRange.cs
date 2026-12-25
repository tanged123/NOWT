using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NOWT.UI
{
    /// <summary>
    /// Runs the Modpack Test Range mission (single player only; nothing here happens in any other mission). The mission
    /// file places each area the first time you come near it, which it can do only once. This does the rest: destroyed
    /// targets come back, areas you have left are cleared away until you return, targets have no ammunition unless you
    /// ask for it, and opponents and aces fly in when called from <see cref="TestRangeScreen"/>. The rules are in
    /// <see cref="RangePlan"/>.
    /// </summary>
    internal static class TestRange
    {
        private const string EnemyFaction = "Primeva";
        private const float TickEvery = 0.25f, AmmoEvery = 5f;

        /// <summary>
        /// Who can be fought: jets with an AI pilot and an air-to-air loadout (checked in each mod's files). Ones that
        /// aren't installed are left out of the list.
        /// </summary>
        private static readonly string[] Fighters =
        {
            "ASFX_ShindenII", "CFA44_Nosferatu", "X02S_StrikeWyvern", "XFA27_Scarface", "XFA33B_Fenrir", "ADF01_FALKEN", "ADFX02_Morgan",
            "Aryx_F16M_KingViper", "Aryx_F22E_StrikeRaptor", "Aryx_LightFighter1", "Aryx_Interceptor1", "PALA_KR44_Revenant",
            "J20_NativeMinimum", "F35A_Vector2080", "F15EX_MTD", "F16XL", "MiG31B", "RafaleM_AC8", "Su33_FlankerD", "Su57_Felon",
            "Fighter1", "SmallFighter1", "Multirole1",
        };

        private class Target
        {
            public SavedUnit saved;
            public readonly RangeRespawn respawn = new RangeRespawn();
            public bool Alive => saved.Unit != null && !saved.Unit.disabled;
        }

        private class Area
        {
            public string id;
            public Vector2 middle;
            public readonly RangeArea plan = new RangeArea();
            public readonly List<Target> targets = new List<Target>();
        }

        private static readonly List<Area> areas = new List<Area>();
        private static readonly List<Aircraft> bandits = new List<Aircraft>();
        private static Mission mission;
        private static MissionManager manager;
        private static float nextTick, nextAmmo;
        private static int banditCount;
        private static bool failed;

        /// <summary>The range is being played and its menu can be opened.</summary>
        public static bool Active => !failed && GameManager.gameState == GameState.SinglePlayer && !NowtCore.MenuWorld
            && MissionManager.CurrentMission != null && MissionManager.CurrentMission.Name == RangePlan.MissionName
            && NetworkSceneSingleton<Spawner>.i != null;

        /// <summary>Destroyed targets come back.</summary>
        public static bool Respawning = true;

        /// <summary>Every enemy target has ammunition and shoots, not only the live-fire site.</summary>
        public static bool LiveDefences { get; private set; }

        public static bool Flying => GameManager.GetLocalAircraft(out Aircraft ac) && !ac.disabled;
        public static bool Fighting => bandits.Any(Up) || AcesBridge.AcesFlying;

        private static bool Up(Aircraft a) => a != null && !a.disabled;

        public static void Tick()
        {
            if (!Active)
            {
                if (mission != null) Forget();
                return;
            }
            try
            {
                if (mission != MissionManager.CurrentMission || manager != NetworkSceneSingleton<MissionManager>.i) Begin();
                float now = Time.timeSinceLevelLoad;
                if (now < nextTick) return;
                nextTick = now + TickEvery;
                Run(now);
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogError($"Test range error, targets no longer come back this session: {e}");
            }
        }

        private static void Forget()
        {
            mission = null;
            manager = null;
            areas.Clear();
            bandits.Clear();
        }

        private static void Begin()
        {
            Forget();
            mission = MissionManager.CurrentMission;
            manager = NetworkSceneSingleton<MissionManager>.i;
            nextTick = nextAmmo = 0f;
            Respawning = true;
            LiveDefences = false;
            IEnumerable<SavedUnit> units = mission.ships.Cast<SavedUnit>().Concat(mission.vehicles).Concat(mission.buildings);
            foreach (var group in units.GroupBy(u => RangePlan.AreaOf(u.UniqueName)).Where(g => g.Key != null))
            {
                var a = new Area { id = group.Key };
                a.targets.AddRange(group.Select(u => new Target { saved = u }));
                a.middle = new Vector2(group.Average(u => u.globalPosition.x), group.Average(u => u.globalPosition.z));
                areas.Add(a);
            }
            if (AcesBridge.Ready) AcesBridge.SkipNextMission = true; // aces only when called
            Plugin.Log.LogInfo($"Test range: {areas.Count} areas, {areas.Sum(a => a.targets.Count)} targets.");
        }

        private static void Run(float now)
        {
            Vector2? me = null;
            if (GameManager.GetLocalAircraft(out Aircraft ac) && !ac.disabled)
            {
                GlobalPosition p = ac.GlobalPosition();
                me = new Vector2(p.x, p.z);
            }
            bool spawned = false; // one a tick: a whole fleet in one frame would stutter
            foreach (Area a in areas)
            {
                if (a.id != RangePlan.HomeArea && a.targets.All(t => t.saved.HasSpawned))
                {
                    RangeArea.Change c = a.plan.Step(me is Vector2 m ? Vector2.Distance(m, a.middle) : (float?)null, now);
                    if (c == RangeArea.Change.Clear) foreach (Target t in a.targets) Remove(t.saved.Unit);
                    if (c == RangeArea.Change.Return) foreach (Target t in a.targets) t.respawn.AtOnce();
                }
                if (a.plan.Cleared) continue;
                foreach (Target t in a.targets)
                {
                    if (!t.saved.HasSpawned || !t.respawn.Due(t.Alive, Respawning, now) || spawned) continue;
                    if (t.saved.Unit != null) { Object.Destroy(t.saved.Unit.gameObject); continue; } // the wreck first, the new one next tick
                    Respawn(t.saved);
                    spawned = true;
                }
            }
            if (now >= nextAmmo)
            {
                nextAmmo = now + AmmoEvery;
                foreach (Area a in areas)
                {
                    if (a.id == RangePlan.LiveArea || a.plan.Cleared) continue;
                    foreach (Target t in a.targets) if (t.Alive && t.saved.faction == EnemyFaction) SetArmed(t.saved.Unit, LiveDefences);
                }
            }
            bandits.RemoveAll(b => b == null);
        }

        // ---------- targets ----------

        private static readonly AccessTools.FieldRef<Dictionary<string, Unit>> Names =
            AccessTools.StaticFieldRefAccess<Dictionary<string, Unit>>(AccessTools.Field(typeof(UnitRegistry), "uniqueNameLookup"));

        private static void Respawn(SavedUnit u)
        {
            // the game never takes a destroyed unit's name off its list, and refuses the new unit's while it is there
            if (Names().TryGetValue(u.UniqueName, out Unit old) && old == null) Names().Remove(u.UniqueName);
            NetworkSceneSingleton<Spawner>.i.SpawnSavedUnit(u);
        }

        private static void Remove(Unit u)
        {
            if (u == null) return;
            u.DisableUnit();
            Object.Destroy(u.gameObject, 2f); // as the game removes units
        }

        private static void SetArmed(Unit u, bool armed)
        {
            for (int i = 0; i < u.weaponStations.Count; i++)
            {
                WeaponStation ws = u.weaponStations[i];
                if (ws == null || ws.Ammo > 0 == armed) continue; // armed: refilled once empty
                float level = armed ? 1f : 0f;
                ws.SetAmmoLevel(level);
                u.RpcSetStationAmmoLevel((byte)i, level);
            }
        }

        public static void SetLiveDefences(bool on)
        {
            LiveDefences = on;
            nextAmmo = 0f;
        }

        /// <summary>Every target in the areas that are up is replaced with a fresh one.</summary>
        public static void ResetTargets()
        {
            foreach (Area a in areas)
            {
                if (a.id == RangePlan.HomeArea || a.plan.Cleared) continue; // not the deck you may be standing on
                foreach (Target t in a.targets)
                {
                    if (!t.saved.HasSpawned || t.saved.faction != EnemyFaction) continue;
                    if (t.Alive) t.saved.Unit.DisableUnit();
                    t.respawn.AtOnce();
                }
            }
        }

        // ---------- fights ----------

        /// <summary>The installed aircraft to fight, by name.</summary>
        public static List<AircraftDefinition> Opponents()
        {
            var list = new List<AircraftDefinition>();
            foreach (string key in Fighters)
                if (Encyclopedia.Lookup.TryGetValue(key, out UnitDefinition d) && d is AircraftDefinition a && AirLoadout(a, null) != null) list.Add(a);
            return list.OrderBy(a => a.unitName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>The aircraft's standard loadout that is best against aircraft, null when it has none that is any good.</summary>
        private static StandardLoadout AirLoadout(AircraftDefinition d, FactionHQ hq)
        {
            StandardLoadout best = null;
            float bestScore = 0f;
            WeaponManager wm = d.unitPrefab.GetComponent<Aircraft>().weaponManager;
            foreach (StandardLoadout l in d.aircraftParameters.StandardLoadouts ?? new StandardLoadout[0])
            {
                if (l == null || l.disabled || l.loadout == null || hq != null && !l.AllowedByHQ(wm, hq)) continue;
                float score = l.loadout.mounts.Where(m => m.WeaponMount != null && m.WeaponMount.info != null)
                    .Sum(m => m.WeaponMount.info.effectiveness.antiAir);
                if (score > bestScore) { bestScore = score; best = l; }
            }
            return best;
        }

        /// <summary>Opponents fly in head-on from ahead of you. Returns why not, or null once they are up.</summary>
        public static string Dogfight(AircraftDefinition d, int count, float skill)
        {
            const float Ahead = 12000f, Spacing = 600f, Speed = 250f, Lowest = 2500f;
            if (!GameManager.GetLocalAircraft(out Aircraft me) || me.disabled) return "Take off first.";
            FactionHQ hq = FactionRegistry.HqFromName(EnemyFaction);
            if (hq == null) return "The enemy side is missing from this mission.";
            StandardLoadout load = AirLoadout(d, hq) ?? AirLoadout(d, null);
            if (load == null) return $"{d.unitName} has no air-to-air loadout.";

            Vector3 ahead = Vector3.ProjectOnPlane(me.transform.forward, Vector3.up).normalized;
            if (ahead == Vector3.zero) ahead = Vector3.forward; // nose straight up or down
            Vector3 side = Vector3.Cross(Vector3.up, ahead);
            GlobalPosition at = me.GlobalPosition();
            Quaternion facing = Quaternion.LookRotation(-ahead);
            var livery = new LiveryKey(d.aircraftParameters.GetRandomLiveryForFaction(hq.faction));
            for (int i = 0; i < count; i++)
            {
                Vector3 off = ahead * Ahead + side * RangePlan.SideOffset(i, count, Spacing);
                var pos = new GlobalPosition(at.x + off.x, Mathf.Max(at.y, Lowest), at.z + off.z);
                Aircraft b = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null, d.unitPrefab, load.loadout, Mathf.Max(load.FuelRatio, 0.5f), livery, pos,
                    facing, -ahead * Speed, null, hq, $"Range opponent {++banditCount}", skill, 1f);
                if (b != null) bandits.Add(b);
            }
            hq.RpcUpdateTrackingInfo(me.persistentID); // they know where you are
            Plugin.Log.LogInfo($"Test range: dogfight, {count} x {d.unitName} ({load.Name}), skill {skill}.");
            return null;
        }

        /// <summary>Calls a squadron in, a random one for null. Returns why not, or null once it is up.</summary>
        public static string CallAces(object squadron)
        {
            if (!AcesBridge.CanCall) return "NO Aces High can't be asked for a squadron.";
            if (!Flying) return "Take off first.";
            string said = AcesBridge.Call(squadron);
            Plugin.Log.LogInfo($"Test range: aces: {said}");
            return AcesBridge.AcesFlying ? null : said;
        }

        /// <summary>Takes every opponent and ace out of the sky.</summary>
        public static void EndFights()
        {
            foreach (Aircraft b in bandits) if (Up(b)) Remove(b);
            bandits.Clear();
            AcesBridge.EndCalls();
        }
    }

    /// <summary>
    /// The range has a marker for every area. In flight, on the HUD and the minimap, only the nearest few show; the
    /// full-screen map asks for them another way and keeps them all.
    /// </summary>
    [HarmonyPatch(typeof(MissionPosition), nameof(MissionPosition.GetAllPositionsResults), typeof(Unit), typeof(bool), typeof(List<MissionPosition.PositionResult>))]
    internal static class RangeMarkers
    {
        private const int Shown = 3;

        private static void Postfix(bool includeHidden, List<MissionPosition.PositionResult> results)
        {
            if (includeHidden || results.Count <= Shown || !TestRange.Active) return;
            results.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            results.RemoveRange(Shown, results.Count - Shown);
        }
    }
}

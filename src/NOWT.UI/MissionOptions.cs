using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Effects.VolumetricClouds;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using M = NOWT.MissionOptionMath;

namespace NOWT.UI
{
    /// <summary>
    /// One setting of a mission, as the game's Customize Mission screen has it. A side's setting is read and written per
    /// faction, the others once (side 0). Ranges and steps are the game's sliders'. On and off are 1 and 0.
    /// </summary>
    internal sealed class MissionOption
    {
        public string Label;
        public bool Toggle, PerSide, Square; // Square: a money slider, finer for small sums
        public float Min, Max = 1f, Step = 1f;
        public bool BothWays; // counts up and down from 0: the slider is lit from there, not from its left end
        public Func<float, string> Text;
        public Func<float, string> Note; // a line under the slider saying what the value means, or null
        public Func<int, float> Get;
        public Action<int, float> Set;
        public float[] Original; // per side, when the mission was opened
        public bool OwnSetting; // one of NOWT's settings: kept for every mission, never written into one

        public bool Changed
        {
            get
            {
                for (int i = 0; i < Original.Length; i++) if (Get(i) != Original[i]) return true;
                return false;
            }
        }

        public void Reset() { for (int i = 0; i < Original.Length; i++) Set(i, Original[i]); }
    }

    /// <summary>
    /// A mission being customized: its settings, read from and written to the mission's own fields, except the AI
    /// aircraft limits. Those are shown as the number in the air (what Battle Size makes of the mission's own), and
    /// <see cref="WriteAiLimits"/> puts them in the mission at the end. Pilot skill is a NOWT setting shown along with them.
    /// </summary>
    internal sealed class MissionOptions
    {
        public readonly Mission Mission;
        public readonly List<MissionFaction> Sides;
        public readonly List<MissionOption> Rank = new List<MissionOption>(), Nuclear = new List<MissionOption>(), Wrecks = new List<MissionOption>(),
            Time = new List<MissionOption>(), Clouds = new List<MissionOption>(), Wind = new List<MissionOption>(), Moon = new List<MissionOption>(),
            Access = new List<MissionOption>(), Funds = new List<MissionOption>(), Warheads = new List<MissionOption>(),
            Reserves = new List<MissionOption>(), Skill = new List<MissionOption>(), Ai = new List<MissionOption>();
        private readonly List<MissionOption> all = new List<MissionOption>();
        private readonly int[] ownLimits, inTheAir;

        public MissionOptions(Mission mission)
        {
            Mission = mission;
            Sides = mission.factions ?? new List<MissionFaction>();
            ownLimits = Sides.Select(f => f.AIAircraftLimit).ToArray();
            inTheAir = Sides.Select(f => Bridge.AiAircraftLimit(mission, f.AIAircraftLimit)).ToArray();
            ReadMission(mission.missionSettings);
            ReadEnvironment(mission.environment);
            ReadSides();
            foreach (MissionOption o in all.Where(o => !o.OwnSetting))
                o.Original = Enumerable.Range(0, o.PerSide ? Sides.Count : 1).Select(o.Get).ToArray();
        }

        public int ChangedCount => all.Count(o => o.Changed);
        /// <summary>The mission itself was changed, so it has to be flown from a copy.</summary>
        public bool Changed => all.Any(o => o.Changed && !o.OwnSetting);
        public void Reset() { foreach (MissionOption o in all) o.Reset(); }

        /// <summary>The limit the mission came with, before Battle Size.</summary>
        public int OwnLimit(int side) => ownLimits[side];
        public int AiLimit(int side) => inTheAir[side];

        /// <summary>Puts the numbers shown into the mission; <see cref="Bridge.AiLimitsPicked"/> tells Battle Size to take them as they are.</summary>
        public void WriteAiLimits() { for (int i = 0; i < Sides.Count; i++) Sides[i].AIAircraftLimit = inTheAir[i]; }

        // ---------- the settings, in the game's order ----------

        private void ReadMission(MissionSettings s)
        {
            float top = topRank;
            Slide(Rank, "Starting rank", 0, top, 1, Whole, () => s.playerStartingRank, v => s.playerStartingRank = (int)v);
            Slide(Rank, "Score rank multiplier", 0, 2, 0.05f, Percent, () => s.rankMultiplier, v => s.rankMultiplier = v);
            Slide(Rank, "Successful sortie bonus", 0, 2, 0.05f, Percent, () => s.successfulSortieBonus, v => s.successfulSortieBonus = v);
            Switch(Rank, "Player respawn", () => s.allowRespawn, v => s.allowRespawn = v);
            Switch(Rank, "Event content", () => s.allowEventContent, v => s.allowEventContent = v);
            if (Bridge.PilotSkillPick != null && Bridge.PickPilotSkill != null)
                Add(Rank, new MissionOption
                {
                    Label = "Your pilot", Max = (float)PilotSkill.ByRank, Text = v => PilotSkills.Name((PilotSkill)(int)v),
                    Note = v => PilotSkills.Note((PilotSkill)(int)v),
                    Get = _ => (float)Bridge.PilotSkillPick(), Set = (_, v) => Bridge.PickPilotSkill((PilotSkill)(int)v),
                    OwnSetting = true, Original = new[] { (float)PilotSkills.Default },
                });

            // strategic never comes before tactical, as in the game
            Slide(Nuclear, "Tactical threshold", 0, 6000, 25, Whole, () => s.nuclearEscalationThreshold, v =>
            {
                s.nuclearEscalationThreshold = v;
                s.strategicEscalationThreshold = Mathf.Max(s.strategicEscalationThreshold, v);
            });
            Slide(Nuclear, "Tactical minimum rank", 0, top, 1, Whole, () => s.minRankTacticalWarhead, v =>
            {
                s.minRankTacticalWarhead = (int)v;
                s.minRankStrategicWarhead = Mathf.Max(s.minRankStrategicWarhead, (int)v);
            });
            Slide(Nuclear, "Strategic threshold", 0, 6000, 25, Whole, () => s.strategicEscalationThreshold,
                v => s.strategicEscalationThreshold = Mathf.Max(v, s.nuclearEscalationThreshold));
            Slide(Nuclear, "Strategic minimum rank", 0, top, 1, Whole, () => s.minRankStrategicWarhead,
                v => s.minRankStrategicWarhead = Mathf.Max((int)v, s.minRankTacticalWarhead));

            Slide(Wrecks, "Most wrecks", 0, 300, 10, v => v > 0f ? Whole(v) : "No limit", () => s.wrecksMaxNumber, v => s.wrecksMaxNumber = (int)v);
            Slide(Wrecks, "Wrecks disappear after", 0, 30, 1, v => v > 0f ? $"{v:0} min" : "Never", () => s.wrecksDecayTime, v => s.wrecksDecayTime = v);
        }

        private void ReadEnvironment(MissionEnvironment e)
        {
            Slide(Time, "Time of day", 0, 23.75f, 0.25f, v => UnitConverter.TimeOfDay(v, includeSeconds: false), () => e.timeOfDay, v => e.timeOfDay = v);
            Slide(Time, "Time speed", -2, 3, 1, M.TimeFactor, () => e.timeFactor, v => e.timeFactor = v);
            Time.Last().BothWays = true;

            Slide(Clouds, "Conditions", 0, 1, 0.01f, Weather, () => e.weatherIntensity, v => e.weatherIntensity = v);
            Slide(Clouds, "Cloud height", 500, 4000, 50, UnitConverter.AltitudeReading, () => e.cloudAltitude, v => e.cloudAltitude = v);
            Slide(Clouds, "Random conditions", 0, 1, 0.05f, Percent, () => e.cloudRandom, v => e.cloudRandom = v);

            Slide(Wind, "Wind speed", 0, 20, 0.5f, UnitConverter.SpeedReading, () => e.windSpeed, v => e.windSpeed = v);
            Slide(Wind, "Turbulence", 0, 1, 0.01f, Percent, () => e.windTurbulence, v => e.windTurbulence = v);
            Slide(Wind, "Wind direction", 0, 355, 5, M.Heading, () => e.windHeading, v => e.windHeading = v);
            Slide(Wind, "Random direction", 0, 1, 0.05f, Percent, () => e.windRandom, v => e.windRandom = v);

            Slide(Moon, "Moon phase", -1, 28, 1, M.MoonName, () => e.moonPhase, v => e.moonPhase = v);
        }

        private void ReadSides()
        {
            Switch(Access, "Closed to players", f => f.preventJoin, (f, v) => f.preventJoin = v);
            Switch(Access, "No vehicle donations", f => f.preventDonation, (f, v) => f.preventDonation = v);
            if (FactionArsenals.Fit(Mission))
                Add(Access, new MissionOption
                {
                    Label = "Faction arsenals", Toggle = true, Text = OnOff,
                    Get = _ => FactionArsenals.On(Mission) ? 1f : 0f, Set = (_, v) => FactionArsenals.Turn(Mission, v > 0.5f),
                });

            Money(Funds, "Starting balance", 10000, f => f.startingBalance, (f, v) => f.startingBalance = v);
            Money(Funds, "Player regular income", 100, f => f.regularIncome, (f, v) => f.regularIncome = v);
            Slide(Funds, "Distribute excess funds", 0, 1, 0.01f, Percent, f => f.excessFundsDistributePercent, (f, v) => f.excessFundsDistributePercent = v);
            Money(Funds, "Player allocation on join", 1225, f => f.playerJoinAllowance, (f, v) => f.playerJoinAllowance = v);
            Slide(Funds, "Kill reward", 0, 10, 0.1f, Percent, f => f.killReward, (f, v) => f.killReward = v);
            Slide(Funds, "Contribution amount", 0, 1, 0.01f, Percent, f => f.playerTaxRate, (f, v) => f.playerTaxRate = v);

            Slide(Warheads, "Starting warheads", 0, 50, 1, Whole, f => f.startingWarheads, (f, v) => f.startingWarheads = (int)v);
            Slide(Warheads, "Warheads kept in reserve", 0, 50, 1, Whole, f => f.reserveWarheads, (f, v) => f.reserveWarheads = (int)v);

            Slide(Reserves, "Airframes in reserve", 0, 6, 1, Whole, f => f.reserveAirframes, (f, v) => f.reserveAirframes = (int)v);
            Slide(Reserves, "Extra airframes per player", 0, 6, 1, Whole, f => f.extraReservesPerPlayer, (f, v) => f.extraReservesPerPlayer = (int)v);
            Slide(Reserves, "Ground vehicles in reserve", 0, 6, 1, Whole, f => f.reserveVehicles, (f, v) => f.reserveVehicles = (int)v);
            Switch(Reserves, "Cargo ignores inventory", f => f.ignoreCargoSupply, (f, v) => f.ignoreCargoSupply = v);

            Slide(Skill, "Aircraft skill", 0, 2, 0.1f, Tenths, f => f.airSkillMultiplier, (f, v) => f.airSkillMultiplier = v);
            Slide(Skill, "Surface unit skill", 0, 2, 0.1f, Tenths, f => f.surfaceSkillMultiplier, (f, v) => f.surfaceSkillMultiplier = v);

            Add(Ai, new MissionOption
            {
                Label = "AI aircraft per side", PerSide = true, Max = M.MostAiAircraft, Text = Whole,
                Get = i => inTheAir[i], Set = (i, v) => inTheAir[i] = (int)v,
            });
            Slide(Ai, "Fewer per friendly player", -2, 3, 0.1f, Tenths, f => f.reduceAIPerFriendlyPlayer, (f, v) => f.reduceAIPerFriendlyPlayer = v);
            Ai.Last().BothWays = true;
            Ai.Last().Note = _ => "Below 0, friendly players bring more instead";
            Slide(Ai, "More per enemy player", 0, 3, 0.1f, Tenths, f => f.addAIPerEnemyPlayer, (f, v) => f.addAIPerEnemyPlayer = v);
        }

        private void Add(List<MissionOption> group, MissionOption o) { group.Add(o); all.Add(o); }

        private void Slide(List<MissionOption> group, string label, float min, float max, float step, Func<float, string> text, Func<float> get, Action<float> set) =>
            Add(group, new MissionOption { Label = label, Min = min, Max = max, Step = step, Text = text, Get = _ => get(), Set = (_, v) => set(v) });

        private void Slide(List<MissionOption> group, string label, float min, float max, float step, Func<float, string> text,
            Func<MissionFaction, float> get, Action<MissionFaction, float> set) =>
            Add(group, new MissionOption { Label = label, PerSide = true, Min = min, Max = max, Step = step, Text = text, Get = i => get(Sides[i]), Set = (i, v) => set(Sides[i], v) });

        private void Money(List<MissionOption> group, string label, float max, Func<MissionFaction, float> get, Action<MissionFaction, float> set) =>
            Add(group, new MissionOption { Label = label, PerSide = true, Square = true, Max = max, Text = UnitConverter.ValueReading, Get = i => get(Sides[i]), Set = (i, v) => set(Sides[i], v) });

        private void Switch(List<MissionOption> group, string label, Func<bool> get, Action<bool> set) =>
            Add(group, new MissionOption { Label = label, Toggle = true, Text = OnOff, Get = _ => get() ? 1f : 0f, Set = (_, v) => set(v > 0.5f) });

        private void Switch(List<MissionOption> group, string label, Func<MissionFaction, bool> get, Action<MissionFaction, bool> set) =>
            Add(group, new MissionOption { Label = label, Toggle = true, PerSide = true, Text = OnOff, Get = i => get(Sides[i]) ? 1f : 0f, Set = (i, v) => set(Sides[i], v > 0.5f) });

        private static string Whole(float v) => v.ToString("0");
        private static string Tenths(float v) => v.ToString("0.0");
        private static string Percent(float v) => $"{v * 100f:0}%";
        private static string OnOff(float v) => v > 0.5f ? "On" : "Off";

        // ---------- what the game knows ----------

        private static WeatherSet[] weather;

        /// <summary>The game's name for a weather intensity (its cloud settings are loaded with any map).</summary>
        private static string Weather(float intensity)
        {
            if (weather == null || weather.Length == 0)
                weather = Resources.FindObjectsOfTypeAll<VolumetricCloudSettings>().Select(c => c.weatherSets).FirstOrDefault(w => w != null && w.Length > 0);
            if (weather == null || weather.Length == 0) return Percent(intensity);
            WeatherSet set = weather[Mathf.Clamp(Mathf.FloorToInt(intensity * weather.Length), 0, weather.Length - 1)];
            return set != null && !string.IsNullOrEmpty(set.displayName) ? set.displayName : Percent(intensity);
        }

        private static readonly AccessTools.FieldRef<Player, float[]> Thresholds = AccessTools.FieldRefAccess<Player, float[]>("rankThresholds");
        private static int topRank = 6; // the game's own

        /// <summary>
        /// The highest rank there is. The game takes it from a list on each player, and a mod that adds a rank does so as
        /// the player object wakes up, so it is read there: the main menu's world has a player before any menu opens.
        /// </summary>
        [HarmonyPatch(typeof(Player), "Awake")]
        private static class TopRankPatch
        {
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(Player __instance)
            {
                if (Thresholds(__instance) is float[] scores && scores.Length - 1 > topRank) topRank = scores.Length - 1;
            }
        }
    }
}

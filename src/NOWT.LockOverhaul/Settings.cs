using BepInEx.Configuration;

namespace NOWT.LockOverhaul
{
    /// <summary>NOWT-LockOverhaul settings (BepInEx/config/nowt.lockoverhaul.cfg).</summary>
    internal class Settings
    {
        public ConfigEntry<bool> Enabled, MultiTarget, Salvo, SurfaceLocks, RadarLocks, RadarLockWarning, SelectOnFire;
        public ConfigEntry<UnityEngine.KeyCode> NarrowKey, ToggleKey;
        public ConfigEntry<string> ExcludedWeapons;
        public ConfigEntry<float> SeekerAngle, RadarAngle, NarrowAngle, LockTime, GroundCoverStrength, GroundCoverHeight, FlareDistraction, AiFlareChance, ToneVolume;

        /// <summary>True if the weapon name is listed in "Game Firing For".</summary>
        public bool IsExcluded(string weaponName)
        {
            string list = ExcludedWeapons.Value;
            if (string.IsNullOrWhiteSpace(list) || string.IsNullOrEmpty(weaponName)) return false;
            if (list != excludedRaw)
            {
                excludedRaw = list;
                excluded.Clear();
                foreach (string part in list.Split(','))
                    if (part.Trim().Length > 0) excluded.Add(part.Trim());
            }
            return excluded.Contains(weaponName.Trim());
        }

        private string excludedRaw;
        private readonly System.Collections.Generic.HashSet<string> excluded =
            new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

        public Settings(ConfigFile cfg)
        {
            const string g = "1. Lock";
            Enabled = cfg.Bind(g, "Enabled", true,
                "Missiles need a lock before they fire: press Fire to start locking inside the seeker circle, and Fire again once locked to launch. Off = the game's own select-and-fire for every missile (radar too), with no lock sequence.");
            ToggleKey = cfg.Bind(g, "Lock Toggle Key", UnityEngine.KeyCode.None,
                "Press in flight to turn the lock sequence on or off (switches \"Enabled\" above and saves it), so you can go back to the game's own select-and-fire without opening the settings. A message shows which is on. None = no key.");
            MultiTarget = cfg.Bind(g, "Multi-Target Locks", true,
                "With several targets selected, Fire locks every selected target inside the circle at once (see Salvo Fire for how they are fired at). Fire also starts locking selected targets that have come into the circle since. Off = one lock at a time, on the newest selection.");
            Salvo = cfg.Bind(g, "Salvo Fire", true,
                "With several targets locked, one press of Fire launches a missile at every locked target, like the game's own multi-target firing. Off = one missile per press, at the next locked target in turn (every target gets one before any gets a second).");
            SeekerAngle = cfg.Bind(g, "Seeker Circle Angle", 8f,
                new ConfigDescription("How wide the seeker circle is, in degrees from the nose to its edge. A target must stay inside it to lock.", new AcceptableValueRange<float>(2f, 25f)));
            NarrowKey = cfg.Bind(g, "Narrow Circle Key", UnityEngine.KeyCode.Alpha1,
                "Hold to shrink the seeker circle to the narrow size, to pick one plane out of a crowd. Release for the full size. None = off.");
            NarrowAngle = cfg.Bind(g, "Narrow Circle Angle", 2.5f,
                new ConfigDescription("The seeker circle's size while the narrow key is held, in degrees from the nose to its edge.", new AcceptableValueRange<float>(0.5f, 10f)));
            LockTime = cfg.Bind(g, "Lock Time", 0.5f,
                new ConfigDescription("Seconds a target has to stay in the seeker circle before it is locked. 0 = no acquisition: Fire locks whatever is in the circle and launches in the same press, like the game's own lock-and-fire (ground cover and flares still apply).", new AcceptableValueRange<float>(0f, 3f)));
            GroundCoverStrength = cfg.Bind(g, "Ground Cover Strength", 1f,
                new ConfigDescription("How much flying low hides a target's heat. Low targets with the ground behind them lock slower; from behind (engine heat) only a little slower, head-on much slower, and very low head-on not at all. 0 = off.", new AcceptableValueRange<float>(0f, 2f)));
            GroundCoverHeight = cfg.Bind(g, "Ground Cover Height", 150f,
                new ConfigDescription("Height above the ground (m) below which ground cover starts. Full effect at a fifth of it.", new AcceptableValueRange<float>(20f, 600f)));
            FlareDistraction = cfg.Bind(g, "Flare Distraction Time", 1f,
                new ConfigDescription("Seconds the seeker chases flares after the target fires them (each new flare keeps it going). Firing during that time wastes the missile.", new AcceptableValueRange<float>(0.2f, 3f)));
            AiFlareChance = cfg.Bind(g, "AI Flare Chance", 0.5f,
                new ConfigDescription("When you start locking an AI plane, the chance it notices and answers with a flare burst (decided once, the moment the lock begins). Single player and hosting only. 0 = never, 1 = always.", new AcceptableValueRange<float>(0f, 1f)));
            SelectOnFire = cfg.Bind(g, "Select Target On Fire", false,
                "Firing at a heat lock you hadn't selected also selects its target (its marker stays selected). Off = your selection stays as it was.");
            ToneVolume = cfg.Bind(g, "Tone Volume", 0.6f,
                new ConfigDescription("Volume of the lock buzz and beeps.", new AcceptableValueRange<float>(0f, 1f)));

            SurfaceLocks = cfg.Bind(g, "Surface Missile Locks", false,
                "Also take over heat-seeking and radar missiles made for ground and sea targets. Off = only air-to-air missiles need a lock; everything else (surface-attack missiles, datalink and other special seekers, seekers added by mods) fires the game's way.");
            ExcludedWeapons = cfg.Bind(g, "Game Firing For", "",
                "Weapons that always fire the game's way, by name, comma-separated (case doesn't matter). The names are in BepInEx/LogOutput.log, on lines starting \"Weapon '\".");

            const string r = "2. Radar";
            RadarLocks = cfg.Bind(r, "Radar Missile Locks", true,
                "Radar missiles need a lock too: select a target, press Fire while it is inside the radar circle to lock it, and Fire again once locked. Off = the game's normal firing for radar missiles. Off while CNO-EVIL is active (it handles radar).");
            RadarAngle = cfg.Bind(r, "Radar Circle Angle", 12f,
                new ConfigDescription("How wide the radar missile's circle is, in degrees from the nose to its edge.", new AcceptableValueRange<float>(2f, 30f)));
            RadarLockWarning = cfg.Bind(r, "Radar Lock Warning", true,
                "Show enemy radar missile locks on you on the missile radar (NOWT-UI): a pulsing orange strobe toward each plane that has you locked. Off while CNO-EVIL is active (it handles radar).");
        }
    }
}

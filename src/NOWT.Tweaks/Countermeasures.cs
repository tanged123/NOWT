using HarmonyLib;
using UnityEngine;
using Kind = NOWT.CountermeasureAdvice.Kind;

namespace NOWT.Tweaks
{
    /// <summary>
    /// Flares and ECM:
    /// • a different sound for each when the game's Next Countermeasure key switches to it (CountermeasureTones);
    /// • a key that releases flares and jams at the same time while held;
    /// • a key that makes the game's own Countermeasures key do both, until pressed again.
    /// The game fires only the selected countermeasure, so the others are fired here beside it, at the game's own
    /// rate and with its own costs (flares run out, ECM drains the capacitor). An aircraft with only one of the
    /// two just uses that one. Missiles are flown by the server and only hear of the selected countermeasure from
    /// a client, so firing both works in single player and when hosting.
    /// </summary>
    internal static class Countermeasures
    {
        private static bool held, bothOn;
        private static Aircraft bothFor; // the toggle is per flight: a new aircraft starts with it off

        private static AudioSource source;
        private static AudioClip flares, ecm, both;

        /// <summary>True while firing would release flares and ECM together (the HUD then marks both).</summary>
        public static bool BothActive(Aircraft ac) => ac != null && (held || bothOn && bothFor == ac) && ac.IsServer;

        /// <summary>Update hook: the two keys.</summary>
        public static void Tick()
        {
            held = false;
            KeyCode hold = Plugin.Cfg.BothCountermeasuresKey.Value, toggle = Plugin.Cfg.BothCountermeasuresToggleKey.Value;
            if (hold == KeyCode.None && toggle == KeyCode.None) return;
            if (Cursor.visible || NuclearOption.MissionEditorScripts.InputFieldChecker.InsideInputField || !Plugin.AllowedHere() || !GameManager.flightControlsEnabled) return;
            if (!GameManager.GetLocalAircraft(out Aircraft ac) || ac == null || ac.disabled || ac.countermeasureManager == null) return;

            bool toggled = toggle != KeyCode.None && Input.GetKeyDown(toggle);
            if (!ac.IsServer)
            {
                if (toggled || hold != KeyCode.None && Input.GetKeyDown(hold))
                    Message("Flares and ECM together: only in single player or when you host");
                return;
            }
            held = hold != KeyCode.None && Input.GetKey(hold);
            if (!toggled) return;
            Kind aboard = Aboard(ac.countermeasureManager);
            if (aboard != (Kind.Flares | Kind.Ecm))
            {
                Message(aboard == Kind.Flares ? "This aircraft has flares only" : aboard == Kind.Ecm ? "This aircraft has ECM only" : "No countermeasures");
                return;
            }
            bothOn = !(bothOn && bothFor == ac);
            bothFor = ac;
            Message(bothOn ? "Countermeasures: flares and ECM together" : "Countermeasures: selected one only");
            PlayFor(ac);
        }

        /// <summary>
        /// Each physics step of the player's aircraft, as the game fires its own: every flare, chaff and ECM
        /// station except the selected one while the game is firing that itself.
        /// </summary>
        public static void FixedTick(Aircraft ac)
        {
            if (ac == null || ac.disabled || ac.radarAlt <= 0.2f || !BothActive(ac)) return; // 0.2 m: the game's own rule
            if (!held && !ac.countermeasureTrigger) return;

            byte? firing = ac.countermeasureTrigger ? ac.countermeasureManager.activeIndex : null;
            ForEachStation(ac.countermeasureManager, (cm, i, kind) =>
            {
                if (i != firing && kind != Kind.None) cm.DeployCountermeasure(ac);
            });
        }

        /// <summary>What this aircraft carries, empty or not.</summary>
        private static Kind Aboard(CountermeasureManager cm)
        {
            Kind all = Kind.None;
            ForEachStation(cm, (_, i, kind) => all |= kind);
            return all;
        }

        /// <summary>
        /// Calls visit with each station selected in turn, then puts the player's selection back. The game's methods
        /// only reach the selected station; this changes the selection on this machine alone and sends nothing.
        /// </summary>
        private static void ForEachStation(CountermeasureManager cm, System.Action<CountermeasureManager, byte, Kind> visit)
        {
            byte? selected = cm.activeIndex;
            try
            {
                for (int i = 0; i < cm.StationCount && i <= byte.MaxValue; i++)
                {
                    cm.activeIndex = (byte)i;
                    visit(cm, (byte)i, KindOf(cm));
                }
            }
            finally { cm.activeIndex = selected; }
        }

        /// <summary>The sound of what the countermeasures key fires now.</summary>
        public static void PlayFor(Aircraft ac)
        {
            float volume = Plugin.Cfg.CountermeasureSoundVolume.Value;
            if (volume <= 0f) return;
            Kind kind = BothActive(ac) ? Aboard(ac.countermeasureManager) : KindOf(ac.countermeasureManager);
            if (kind == Kind.None) return;
            if (source == null) Build();
            if (source.outputAudioMixerGroup == null && SoundManager.i != null) source.outputAudioMixerGroup = SoundManager.i.InterfaceMixer;
            source.Stop(); // switching quickly: only the last one counts
            source.clip = kind == Kind.Flares ? flares : kind == Kind.Ecm ? ecm : both;
            source.volume = volume;
            source.Play();
        }

        private static Kind KindOf(CountermeasureManager cm) =>
            cm.TryGetActiveCountermeasure(out Countermeasure c) ? CountermeasureAdvice.Of(c.GetThreatTypes()) : Kind.None;

        private static void Message(string text) => SceneSingleton<GameplayUI>.i?.GameMessage(text);

        private static void Build()
        {
            var host = new GameObject("NOWT.CountermeasureTones");
            Object.DontDestroyOnLoad(host);
            source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            flares = Clip("cm_flares", CountermeasureTones.Flares());
            ecm = Clip("cm_ecm", CountermeasureTones.Ecm());
            both = Clip("cm_both", CountermeasureTones.Both());
        }

        private static AudioClip Clip(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, CountermeasureTones.SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }

    /// <summary>The player switched countermeasure: play its sound.</summary>
    [HarmonyPatch(typeof(CountermeasureManager), nameof(CountermeasureManager.NextCountermeasure))]
    internal static class CountermeasureSwitchPatch
    {
        private static void Postfix(Aircraft ___aircraft)
        {
            if (Plugin.AllowedHere() && GameManager.IsLocalAircraft(___aircraft)) Countermeasures.PlayFor(___aircraft);
        }
    }

    /// <summary>The player's aircraft, once per physics step.</summary>
    [HarmonyPatch(typeof(PilotPlayerState), nameof(PilotPlayerState.FixedUpdateState))]
    internal static class CountermeasureFirePatch
    {
        private static void Postfix(Pilot pilot, float ___pilotStrength)
        {
            if (___pilotStrength < 0.2f) return; // blacked out: the game takes no keys either
            if (Plugin.AllowedHere() && pilot != null && GameManager.IsLocalAircraft(pilot.aircraft)) Countermeasures.FixedTick(pilot.aircraft);
        }
    }
}

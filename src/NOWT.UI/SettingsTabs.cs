using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Chat;
using NuclearOption.DedicatedServer;
using NuclearOption.Effects;
using NuclearOption.Networking;
using NuclearOption.Networking.Authentication;
using NuclearOption.Social;
using NuclearOption.UIStyleSystem;
using Steamworks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// The settings tabs other than Controls: Gameplay, Audio, Graphics, HUD, Social and Accessibility. Each
    /// shows exactly what the game's own tab shows (screens/base-game-settings.md), written the way that tab
    /// writes it; slider ranges and dropdown labels are read from the tab's prefab where the game keeps them.
    /// </summary>
    internal static partial class SettingsScreen
    {
        // ---------- helpers ----------

        private static T Comp<T>(GameObject prefab) where T : Component => prefab != null ? prefab.GetComponentInChildren<T>(true) : null;

        private static T Field<T>(object owner, string name) where T : class
        {
            if (owner == null) return null;
            try { return Traverse.Create(owner).Field(name).GetValue() as T; } catch { return null; }
        }

        /// <summary>A slider's range from the game's prefab, or the fallback.</summary>
        private static void Range(Component menu, string slider, ref float min, ref float max)
        {
            Slider s = Field<Slider>(menu, slider);
            if (s != null && s.maxValue > s.minValue) { min = s.minValue; max = s.maxValue; }
        }

        private static string[] DropLabels(Component menu, string field, params string[] fallback)
        {
            object d = Field<object>(menu, field);
            List<string> l = null;
            if (d is TMP_Dropdown td && td.options.Count > 0) l = td.options.Select(o => o.text).ToList();
            else if (d is Dropdown ud && ud.options.Count > 0) l = ud.options.Select(o => o.text).ToList();
            return l != null && l.Count >= fallback.Length ? l.ToArray() : fallback;
        }

        // A NOWT config entry (bool or float) as a toggle or slider; null when the entry isn't there.
        private static Opt NowtToggle(string guid, string sec, string key, string label, string desc)
        {
            ConfigEntryBase e = NowtCfg.Find(guid, sec, key);
            return e != null && e.SettingType == typeof(bool) ? new CfgOpt { Entry = e, Label = label, Desc = desc, Nowt = true, Kind = Kind.Toggle } : null;
        }

        private static Opt NowtSlider(string guid, string sec, string key, float min, float max, float step, int dec, string unit, string label, string desc)
        {
            ConfigEntryBase e = NowtCfg.Find(guid, sec, key);
            return e != null && e.SettingType == typeof(float)
                ? new CfgOpt { Entry = e, Label = label, Desc = desc, Nowt = true, Kind = Kind.Slider, Min = min, Max = max, Step = step, Dec = dec, Unit = unit } : null;
        }

        private static Group AddGroup(List<Group> list, string label, string note, params Opt[] opts)
        {
            var g = new Group { Label = label, Note = note };
            g.Opts.AddRange(opts.Where(o => o != null));
            if (g.Opts.Count > 0) list.Add(g);
            return g;
        }

        private static PrefOpt PB(string key, bool def, string label, string desc, Action after = null)
            => new PrefOpt { Key = key, Def = def, Label = label, Desc = desc, Kind = Kind.Toggle, After = after };

        private static PrefOpt PS(string key, int def, string[] options, string label, string desc, Action after = null)
            => new PrefOpt { Key = key, Def = def, Options = options, Label = label, Desc = desc, Kind = Kind.Select, After = after };

        private static PrefOpt PF(string key, float def, float min, float max, float step, Func<float, string> fmt, string label, string desc, Action after = null, bool isInt = false)
            => new PrefOpt { Key = key, Def = def, Min = min, Max = max, Step = step, Fmt = fmt, Label = label, Desc = desc, Kind = Kind.Slider, After = after, Int = isInt };

        private static FuncOpt FB(Func<bool> get, Action<bool> set, object def, string label, string desc)
            => new FuncOpt { Get = () => get(), Set = v => set((bool)v), Def = def, Label = label, Desc = desc, Kind = Kind.Toggle };

        private static FuncOpt FS(Func<int> get, Action<int> set, object def, string[] options, string label, string desc)
            => new FuncOpt { Get = () => get(), Set = v => set((int)v), Def = def, Options = options, Label = label, Desc = desc, Kind = Kind.Select };

        private static FuncOpt FF(Func<float> get, Action<float> set, object def, float min, float max, float step, Func<float, string> fmt, string label, string desc)
            => new FuncOpt { Get = () => get(), Set = v => set((float)v), Def = def, Min = min, Max = max, Step = step, Fmt = fmt, Label = label, Desc = desc, Kind = Kind.Slider };

        private static ActOpt Btn(string label, string desc, string text, Action click, bool twice = false, Func<bool> enabled = null)
            => new ActOpt { Label = label, Desc = desc, BtnText = text, Click = click, Twice = twice, Enabled = enabled, Kind = Kind.Button };

        private static ActOpt Note(string text) => new ActOpt { Desc = text, Kind = Kind.Note };

        // ---------- Gameplay ----------

        private static void BuildGameplay(List<Group> list, GameObject prefab)
        {
            GameplayMenu m = Comp<GameplayMenu>(prefab);
            float a0 = 0, a1 = 1, f0 = 30, f1 = 90, e0 = 30, e1 = 90, l0 = 1, l1 = 4, v0 = 0, v1 = 10;
            Range(m, "cockpitCameraInertiaSlider", ref a0, ref a1);
            Range(m, "FoVSlider", ref f0, ref f1);
            Range(m, "externalFoVSlider", ref e0, ref e1);
            Range(m, "killFeedNbLinesSlider", ref l0, ref l1);
            Range(m, "killFeedMinValueSlider", ref v0, ref v1);
            Slider mv = Field<Slider>(m, "killFeedMinValueSlider");
            float vStep = mv != null && mv.wholeNumbers ? 1f : (v1 - v0) / 100f;
            string[] units = DropLabels(m, "unitSystemDropdown", "Metric", "Imperial");
            string[] feed = { "None", "Player", "Friendly", "Enemy", "All" };
            Action after = GameplayAfter;

            AddGroup(list, "Units & Camera", "Units, views and in-flight aids",
                PS("UnitSystem", 0, units, "Unit system", "Speeds, heights and distances in metric or imperial units.", after),
                PF("CockpitCamInertia", 0.5f, a0, a1, 0.01f, v => $"{v * 100f:F0}%", "Cockpit camera inertia", "How much your head sways with g-forces in the cockpit.", after),
                PF("DefaultFoV", 50f, f0, f1, 1f, v => $"{v:F0}°", "Cockpit field of view", "How wide the cockpit view is.", after),
                PF("DefaultExternalFoV", 50f, e0, e1, 1f, v => $"{v:F0}°", "External field of view", "How wide the outside views are.", after),
                PB("ZoomOnBoresight", false, "Zoom in on boresight targets", "The view zooms in on a target when it's boresighted.", after),
                PB("PadLockTarget", true, "Target padlock", "The view can lock onto and follow your target.", after),
                PB("TacScreenIR", false, "TacScreen always IR", "The tactical screen's camera stays in infrared.", after),
                PB("ShowHitMarkers", true, "Show hit markers", "Mark hits on the HUD.", after),
                PS("LandingCam", 1, new[] { "None", "VTOL", "All" }, "Landing camera", "Which aircraft switch to the landing camera on approach.", after),
                PB("CameraAutoNVG", true, "Automatic camera NVG", "Cameras switch to night vision when it's dark.", after),
                PS("RadialControl", 0, new[] { "Axis", "Mouse", "Buttons" }, "Radial menu", "What picks an item in the radial menu.", after));
            AddGroup(list, "Kill Feed", "What the kill feed lists",
                PF("KillFeedNbLines", 2f, l0, l1, 1f, v => $"{v * 5f:F0}", "Number of lines", "How many kills the feed shows.", after, isInt: true),
                PF("KillFeedMinValue", 0f, v0, v1, vStep, v => UnitConverter.ValueReading(v), "Minimum value", "Kills worth less than this aren't listed.", after),
                PS("KillFeedMunition", 4, feed, "Munitions", "Whose missiles and bombs shot down are listed.", after),
                PS("KillFeedAircraft", 4, feed, "Aircraft", "Whose aircraft kills are listed.", after),
                PS("KillFeedVehicle", 4, feed, "Vehicles", "Whose vehicle kills are listed.", after),
                PS("KillFeedBuilding", 4, feed, "Buildings", "Whose building kills are listed.", after),
                PS("KillFeedShip", 4, feed, "Ships", "Whose ship kills are listed.", after),
                PB("ShowAircraftDeployedMessage", true, "Show aircraft deployed messages", "A line in the feed when an aircraft takes off.", after));
        }

        private static void GameplayAfter()
        {
            CameraStateManager cam = SceneSingleton<CameraStateManager>.i;
            if (cam != null) cam.SetDesiredFoV(cam.currentState == cam.cockpitState ? PlayerSettings.defaultFoV : PlayerSettings.defaultExternalFoV, 0f);
        }

        // ---------- Audio ----------

        private static void BuildAudio(List<Group> list, GameObject prefab)
        {
            Opt V(string channel, string label, string desc, bool sub = false) => new FuncOpt
            {
                Get = () => AudioMixerVolume.GetPref(channel),
                Set = v => AudioMixerVolume.SetValue(channel, (float)v),
                Live = v => AudioMixerVolume.SetValue(channel, (float)v), // hear it while dragging
                Def = 0.75f, Min = 0, Max = 1, Step = 0.01f, Fmt = v => $"{v * 100f:F0}%",
                Label = label, Desc = desc, Kind = Kind.Slider, Indent = sub,
            };
            AddGroup(list, "Volume", "Changes play as you move them",
                V("MasterVolume", "Master volume", "Everything."),
                V("MusicVolume", "Music volume", "The soundtrack."),
                V("EffectsVolume", "Effects volume", "Engines, weapons, explosions and the world."),
                V("InterfaceVolume", "Interface volume", "Menus, cockpit tones and warnings."),
                V("RadarWarningVolume", "Radar warning", "The radar warning receiver's tones.", true),
                V("MissileAlertVolume", "Missile alert", "The missile launch warning.", true),
                V("JammedNoiseVolume", "Jammed noise", "The static when your radar is jammed.", true));
        }

        // ---------- Graphics ----------

        private static void BuildGraphics(List<Group> list, GameObject prefab)
        {
            GraphicsHelper gfx = PlayerSettings.graphics;
            GraphicsHelperSO d = gfx?.Settings;
            ScreenResolutionHelper res = PlayerSettings.screenResolutionHelper;
            GraphicsMenu m = Comp<GraphicsMenu>(prefab);
            float fpsMin = 1, fpsMaxBase = 0;
            Range(m, "fpsLimitSlider", ref fpsMin, ref fpsMaxBase);
            float fpsMax = Mathf.RoundToInt((float)res.Current.refreshRateRatio.value / 5f) + 1;
            if (fpsMax <= fpsMin) fpsMax = fpsMin + 1;
            string[] resolutions = res.OptionStrings.ToArray();

            FuncOpt fps = null, vsync = null;
            fps = FF(() => gfx.FpsLimit > -1 ? gfx.FpsLimit / 5f : fpsMax, v =>
            {
                int num = (int)v * 5, top = (int)fpsMax * 5;
                gfx.FpsLimit = num >= top ? -1 : num;
                GraphicsHelper.SetFPSLimit(num);
            }, d != null ? (object)(d._fpsLimit > -1 ? Mathf.Clamp(d._fpsLimit / 5f, fpsMin, fpsMax) : fpsMax) : null,
                fpsMin, fpsMax, 1f, v => v >= fpsMax ? "Unlimited" : $"{v * 5f:F0} FPS", "Maximum FPS", "Caps the frame rate. All the way right is unlimited.");
            vsync = FB(() => gfx.Vsync, v => gfx.Vsync = v, d != null ? (object)d._vsync : null, "VSync", "Waits for the screen's refresh: no tearing, but the frame rate follows the screen.");
            fps.OnStage = v => { if ((float)v < fpsMax && (bool)Value(vsync)) staged[vsync] = false; };
            vsync.OnStage = v => { if ((bool)v) staged[fps] = fpsMax; };

            AddGroup(list, "Display", "Screen, frame rate and camera",
                FS(() => Mathf.Max(0, res.OptionStrings.IndexOf(res.CurrentString)), i => { if (i >= 0 && i < resolutions.Length) res.SetValues(resolutions[i], res.FullScreen); },
                    null, resolutions, "Screen resolution", "The resolution the game renders and shows at."),
                fps,
                FB(() => !res.FullScreen, v => res.SetValues(res.CurrentString, !v), null, "Windowed display", "Play in a window instead of full screen."),
                vsync,
                FB(() => PlayerSettings.cinematicMode, v => { PlayerSettings.cinematicMode = v; PlayerPrefs.SetInt("CinematicMode", v ? 1 : 0); }, false,
                    "Cinematic mode", "Smoother, filmic camera movement for recording."));
            AddGroup(list, "Quality", "Detail and sharpness",
                FS(() => gfx.AntiAliasing, v => gfx.AntiAliasing = v, d?._antiAliasing, GraphicsHelper.AAOptions.ToArray(), "Anti-aliasing (MSAA)", "Smooths jagged edges. Higher costs more."),
                FS(() => gfx.MipmapLevel, v => gfx.MipmapLevel = v, d?._mipmapLevel, GraphicsHelper.MipmapLimitOptions.ToArray(), "Texture quality", "Lower saves video memory."),
                FS(() => gfx.AnisotropicFiltering, v => gfx.AnisotropicFiltering = v, d?._anisotropicFiltering, GraphicsHelper.AnisotropicOptions.ToArray(), "Anisotropic filtering", "Keeps textures sharp at shallow angles, like the ground ahead."),
                FS(() => gfx.MaxLights, v => gfx.MaxLights = v, d?._maxLights, GraphicsHelper.MaxLightsOptions.ToArray(), "Additional lights", "How many extra lights light each object."),
                FF(() => gfx.LodBias, v => gfx.LodBias = v, d?._lodBias, 1f, 4f, 0.1f, v => $"{v:0.0}", "LOD distance", "How far away objects keep their full detail."),
                FB(() => PlayerSettings.debugVis, v => { PlayerSettings.debugVis = v; PlayerPrefs.SetInt("DebugVis", v ? 1 : 0); }, false,
                    "Debug visualizations", "Draws the game's debug overlays."));
            DetailSettings det = PlayerSettings.DetailSettings;
            AddGroup(list, "Environment & Lighting", "Shadows, clouds and ground cover",
                FS(() => gfx.ShadowQuality, v => gfx.ShadowQuality = v, d?._shadowQuality, GraphicsHelper.ShadowQualityOptions.ToArray(), "Shadow quality", "How detailed shadows are."),
                FF(() => gfx.ShadowDistance, v => gfx.ShadowDistance = Mathf.Clamp((int)(Mathf.Round(v / 500f) * 500f), 500, 10000), d != null ? (object)(float)d._shadowDistance : null,
                    500f, 10000f, 500f, v => $"{v:0} m", "Shadow distance", "How far away shadows are drawn."),
                FB(() => gfx.SoftShadows, v => gfx.SoftShadows = v, d?._softshadows, "Soft shadows", "Softer shadow edges."),
                FF(() => gfx.CloudDetail, v => gfx.CloudDetail = v, d?._cloudDetail, 0f, 1f, 0.01f, v => $"{v * 100f:F0}%", "Clouds detail", "How detailed the clouds are."),
                det != null ? FB(() => det.GrassEnabled, v => det.GrassEnabled = v, true, "Grass", "Grass on the ground.") : null,
                det != null ? FF(() => det.TreeRangeMultiplier, v => det.TreeRangeMultiplier = v, 1f, DetailSettings.TreeRangeMultiplierMin, DetailSettings.TreeRangeMultiplierMax, 0.1f,
                    v => $"{v:0.0}", "Tree distance", "How far away trees are drawn.") : null);
        }

        // ---------- HUD ----------

        private static void BuildHud(List<Group> list, GameObject prefab)
        {
            HUDSettings m = Comp<HUDSettings>(prefab);
            float R(string slider, float min, float max, out float hi) { Range(m, slider, ref min, ref max); hi = max; return min; }
            Action after = HudAfter;
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;

            AddGroup(list, "NOWT HUD Layout", "Size and width of the NOWT HUD on any screen shape",
                NowtSlider(NowtCfg.Core, "2. HUD Layout", "HUD Scale", HudLayoutMath.MinHudScale, HudLayoutMath.MaxHudScale, 0.05f, 2, "x", "HUD scale", "Size of the NOWT HUD. 1 = as designed."),
                NowtToggle(NowtCfg.Core, "2. HUD Layout", "Limit HUD Width", "Limit HUD width", "Ultrawide: keep the HUD in a centred area instead of spreading to the screen edges."),
                NowtSlider(NowtCfg.Core, "2. HUD Layout", "Max HUD Aspect", HudLayoutMath.RefAspect, 4f, 0.05f, 2, ":1", "Max HUD width", "Widest HUD shape when the width is limited: 1.78 = 16:9, 2.39 = 21:9, 3.56 = 32:9."));
            string ui = Plugin.Guid, w = "4. With UI Plus";
            AddGroup(list, "NOWT HUD Style", "NOWT's HUD, the game's own (vanilla), or shared with UI Plus",
                NowtToggle(ui, "1. HUD", "New HUD", "NOWT HUD", "Off: the game's own HUD (vanilla look). Mouse aim's crosshair stays either way."),
                NowtToggle(NowtCfg.Core, "3. Mod Compatibility", "Share HUD With UI Plus", "Share HUD with UI Plus", "With UI Plus installed: UI Plus styles the HUD and NOWT keeps the parts ticked below."),
                NowtToggle(ui, w, "Keep Spawn Screen", "Keep NOWT spawn screen", "While sharing with UI Plus."),
                NowtToggle(ui, w, "Keep Hangar Screen", "Keep NOWT hangar screen", "While sharing with UI Plus."),
                NowtToggle(ui, w, "Keep Flight Data", "Keep NOWT flight data", "Speed / altitude cards, throttle, gear, nozzle, brake, capacitor."),
                NowtToggle(ui, w, "Keep Weapons Panel", "Keep NOWT weapons panel", "Weapons, countermeasures, range bar, laser and bomb sights."),
                NowtToggle(ui, w, "Keep Minimap", "Keep NOWT minimap", "While sharing with UI Plus."),
                NowtToggle(ui, w, "Keep Target Camera", "Keep NOWT target camera", "While sharing with UI Plus."),
                NowtToggle(ui, w, "Keep Missile Camera", "Keep NOWT missile camera", "While sharing with UI Plus."),
                NowtToggle(ui, w, "Keep Kill Feed And Messages", "Keep NOWT kill feed", "Kill feed, action log, funds, messages."),
                NowtToggle(ui, w, "Keep Missile Radar", "Keep NOWT missile radar", "While sharing with UI Plus."),
                NowtToggle(ui, w, "Keep Objective Markers", "Keep NOWT objective markers", "While sharing with UI Plus."));

            float hudT = R("HUDTextSizeSlider", 20, 60, out float hudT1);
            float hmdT = R("HMDTextSizeSlider", 20, 60, out float hmdT1);
            float ovT = R("OverlayTextSizeSlider", 20, 60, out float ovT1);
            float icon = R("HMDIconSizeSlider", 10, 60, out float icon1);
            AddGroup(list, "Common", "Text and icon sizes",
                PF("HUDTextSize", 40f, hudT, hudT1, 2f, v => $"{v:F0}", "HUD text size", "Text on the head-up display.", after),
                PF("HMDTextSize", 40f, hmdT, hmdT1, 2f, v => $"{v:F0}", "HMD text size", "Text on the helmet display.", after),
                PF("OverlayTextSize", 32f, ovT, ovT1, 2f, v => $"{v:F0}", "Overlay text size", "Text on map and unit overlays.", after),
                PF("HMDIconSize", 30f, icon, icon1, 5f, v => $"{v:F0}", "Unit icon size", "Unit markers on the helmet display.", after));
            AddGroup(list, "HUD", "The head-up display",
                PS("HUDTime", 0, new[] { "None", "Mission", "Local" }, "Time on HUD", "Which clock the HUD shows.", after),
                PS("LagPip", 0, new[] { "Lead", "Lag" }, "Gun aiming pip", "Lead: where to aim. Lag: where your bullets are now.", after),
                PB("Gauges", true, "Fuel and throttle gauges", "Show the fuel and throttle gauges.", after));
            float w0 = R("HMDWidthSlider", 800, 1920, out _);
            float h0 = R("HMDHeightSlider", 400, 1080, out _);
            float sd = R("HMDSideDistSlider", 100, 960, out float sd1);
            float sa = R("HMDSideAngleSlider", 0, 90, out float sa1);
            float th = R("HMDTopHeightSlider", -540, 540, out float th1);
            float hd = R("HMDHideDistSlider", 0.2f, 1f, out float hd1);
            AddGroup(list, "HMD", "The helmet display's layout",
                PF("HMDWidth", 1920f, w0, Mathf.Max(w0 + 10, aspect * 1080f), 10f, v => $"{v:F0}px", "Width", "How wide the helmet display is.", after),
                PF("HMDHeight", 1080f, h0, 1080f, 10f, v => $"{v:F0}px", "Height", "How tall the helmet display is.", after),
                PF("HMDSideDist", 350f, sd, sd1, 5f, v => $"{v:F0}px", "Side panels position", "How far out the side panels sit. At most half the width.", after),
                new PrefOpt { Key = "HMDSideAngle", Def = 45f, Min = sa, Max = sa1, Step = 1f, Fmt = v => $"{v:F0}°", Label = "Side panels angle", Desc = "How far the side panels turn in.", Kind = Kind.Slider, After = after, Indent = true },
                PF("HMDTopHeight", 300f, th, th1, 5f, v => $"{v:F0}px", "Top panel position", "How high the top panel sits.", after),
                PF("HMDHideDist", 0.33f, Mathf.Max(0.2f, hd), hd1, 0.01f, v => $"{v * 100f:F0}%", "Distance to hide HMD", "Looking this close to the HUD hides the helmet display.", after));
        }

        private static void HudAfter()
        {
            // the game's own limits (HUDSettings.ApplySettings)
            float w = PlayerPrefs.GetFloat("HMDWidth", 1920f), h = PlayerPrefs.GetFloat("HMDHeight", 1080f);
            float side = Mathf.Clamp(PlayerPrefs.GetFloat("HMDSideDist", 350f), 100f, 5f * Mathf.RoundToInt(w / 10f));
            PlayerPrefs.SetFloat("HMDSideDist", 5f * Mathf.RoundToInt(side / 5f));
            float half = 5f * Mathf.RoundToInt(h / 10f);
            float top = Mathf.Clamp(PlayerPrefs.GetFloat("HMDTopHeight", 300f), -half, half);
            PlayerPrefs.SetFloat("HMDTopHeight", 5f * Mathf.RoundToInt(top / 5f));
            PlayerSettings.LoadPrefs();
            PlayerSettings.ApplyPrefs();
            if (SceneSingleton<HUDOptions>.i != null) SceneSingleton<HUDOptions>.i.ApplyHUDSettings();
        }

        // ---------- Social ----------

        private static void BuildSocial(List<Group> list, GameObject prefab)
        {
            ChatSettings m = Comp<ChatSettings>(prefab);
            Action names = SocialAfter;
            PrefOpt speed = PF("ChatTtsSpeed", 0f, -10f, 10f, 1f, v => $"{v:F0}", "Text to speech speed", "How fast messages are read.", null, isInt: true);
            PrefOpt vol = PF("ChatTtsVolume", 60f, 0f, 100f, 1f, v => $"{v:F0}%", "Text to speech volume", "How loud messages are read.", null, isInt: true);
            PrefOpt filter = PB("ChatFilter", true, "Profanity filter", "Hide swearing in chat and player names.", names);
            speed.Indent = vol.Indent = true;
            AddGroup(list, "Chat", "Chat and text to speech",
                PB("ChatEnabled", true, "Chat enabled", "Show the chat."),
                filter,
                PB("ChatTts", false, "Text to speech", "Read chat messages out loud."),
                speed, vol,
                Btn("Test text to speech", "Hear a message at the speed and volume above.", "TEST", () =>
                    WindowsTTS.SpeakAsync(Mathf.RoundToInt((float)Value(speed)), Mathf.RoundToInt((float)Value(vol)), "Player said: Welcome to Nuclear Option!", (bool)Value(filter)).Forget()));
            AddGroup(list, "Activity", "What friends see you doing",
                PB("SteamRichPresenceEnabled", true, "Steam rich presence", "Show your mission and server on Steam.", names),
                PB("DiscordRichPresenceEnabled", true, "Discord rich presence", "Show your mission and server on Discord.", names));
            string[] scope = DropLabels(m, "playerIndexDisplayDropdown", "Off", "In Chat & Leaderboard", "Everywhere");
            string[] scope2 = DropLabels(m, "serverTagDisplayDropdown", "Off", "In Chat & Leaderboard", "Everywhere");
            AddGroup(list, "Player Names", "How other players' names show",
                PS("PlayerIndexDisplay", 0, scope, "Show player index", "The number before each name.", names),
                PS("ServerTagDisplay", 0, scope2, "Show server tag", "The server's tag on each name.", names));

            AllowBanListTabs tabs = Comp<AllowBanListTabs>(prefab);
            BlockGroup(list, "Muted", Field<string>(tabs, "muteDescription"), () => (GameManager.MutedList, null));
            BlockGroup(list, "Blocked", Field<string>(tabs, "blockedDescription"), () => (GameManager.BlockList, GameManager.BlockFilePath));
            BlockGroup(list, "Kicked", Field<string>(tabs, "kickedDescription"), () => (NetworkManagerNuclearOption.i.Authenticator.KickList, null));
            BlockGroup(list, "Banned", Field<string>(tabs, "bannedDescription"), () => (NetworkManagerNuclearOption.i.Authenticator.BanList, NetworkAuthenticatorNuclearOption.UserBanListPath));
        }

        private static void SocialAfter()
        {
            PlayerName.RebuildAllPlayerNameCaches();
            RichPresenceManager.TriggerUpdate();
        }

        /// <summary>A block list: its description, then each player with Profile and Remove. Removing is immediate, as in the game.</summary>
        private static void BlockGroup(List<Group> list, string name, string desc, Func<(AllowBanList list, string file)> source)
        {
            var g = new Group { Label = name, Note = "Removing takes effect at once" };
            g.Opts.Add(Note(string.IsNullOrWhiteSpace(desc) ? name + " players." : desc.Trim()));
            (AllowBanList list, string file) src;
            try { src = source(); }
            catch { src = (null, null); }
            if (src.list == null)
            {
                g.Opts.Add(Note("Not available here."));
                list.Add(g);
                return;
            }
            var items = src.list.GetItems().OrderBy(x => x.id).ToList();
            foreach (var (id, reason) in items)
            {
                CSteamID sid = id;
                g.Opts.Add(new ActOpt
                {
                    Label = string.IsNullOrWhiteSpace(reason) ? "Unknown player" : reason,
                    Desc = "Steam ID " + sid,
                    Kind = Kind.Entry,
                    Remove = () =>
                    {
                        src.list.Remove(sid);
                        if (!string.IsNullOrEmpty(src.file)) AllowBanList.RemoveId(src.file, sid);
                        Say("REMOVED FROM " + name.ToUpperInvariant());
                        RebuildTab(STab.Social);
                    },
                    Profile = () => SteamFriends.ActivateGameOverlayToUser("steamid", sid),
                });
            }
            if (items.Count == 0) g.Opts.Add(Note("Nobody on this list."));
            list.Add(g);
        }

        // ---------- Accessibility ----------

        private static void BuildAccessibility(List<Group> list, GameObject prefab)
        {
            ThemeGroup active = ThemeManager.Active;
            if (active == null) throw new InvalidOperationException("No theme is loaded.");
            bool editable = active.Origin != ThemeGroup.ThemeOrigin.Scriptable_Object;
            bool advanced = PlayerSettings.themeGroupEditorAdvancedMode;
            Func<bool> canEdit = () => ThemeManager.Active != null && ThemeManager.Active.Origin != ThemeGroup.ThemeOrigin.Scriptable_Object;
            string[] names = ThemeManager.GetThemeGroupNames().ToArray();

            AddGroup(list, "Theme", editable ? "Colour edits save with Apply" : "Built-in theme: press New to make one you can change",
                new FuncOpt
                {
                    Get = () => ThemeManager.GetCurrentThemeGroupIndex(),
                    Set = v => ThemeManager.SwitchToThemeGroup(ThemeManager.GetThemeGroupByIndex((int)v).Id),
                    Options = names, Now = true, Kind = Kind.Select,
                    Label = "Theme", Desc = "The colours of the HUD, map and menus. Switches at once.",
                },
                new ActOpt
                {
                    Kind = Kind.Text, Text = () => ThemeManager.Active?.name ?? "", Enabled = canEdit,
                    Commit = s => { ThemeManager.RenameActiveThemeGroup(s); RebuildTab(STab.Accessibility); Say("THEME RENAMED"); },
                    Label = "Name", Desc = editable ? "Type a new name and press Enter." : "Built-in themes can't be renamed.",
                },
                new FuncOpt
                {
                    Get = () => PlayerSettings.themeGroupEditorAdvancedMode ? 1 : 0,
                    Set = v => { PlayerSettings.themeGroupEditorAdvancedMode = (int)v == 1; PlayerPrefs.SetInt("ThemeGroupEditorAdvancedMode", (int)v); },
                    Options = new[] { "Simple", "Advanced" }, Now = true, Kind = Kind.Select,
                    Label = "Editor", Desc = "Simple: five base colours, the rest worked out from them. Advanced: every colour.",
                },
                Btn("New theme", "A copy of this theme you can change.", "NEW", () =>
                {
                    ThemeManager.SwitchToThemeGroup(ThemeManager.CopyActiveThemeGroupWithNewId());
                    ThemeManager.SaveActiveThemeGroup();
                    RebuildTab(STab.Accessibility);
                    Say("NEW THEME · RENAME IT ABOVE");
                }),
                Btn("Delete theme", "Removes this theme for good.", "DELETE", () =>
                {
                    string id = ThemeManager.GetThemeGroupByIndex(Mathf.Max(0, ThemeManager.GetCurrentThemeGroupIndex() - 1)).Id;
                    ThemeManager.DeleteActiveThemeGroup();
                    ThemeManager.SwitchToThemeGroup(id);
                    RebuildTab(STab.Accessibility);
                    Say("THEME DELETED");
                }, twice: true, enabled: canEdit),
                Btn("Themes folder", "Where theme files are kept, to share or back up.", "OPEN FOLDER", () =>
                {
                    string dir = Application.persistentDataPath + "/themes/";
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    Application.OpenURL(dir);
                }));

            ThemeGroup vanilla = null;
            try { vanilla = ThemeManager.Vanilla; } catch { /* none */ }
            Opt C(Color c, Color? def, string label, string desc) => new FuncOpt
            {
                Get = () => c, Set = _ => { }, Def = def.HasValue ? (object)def.Value : null, After = SaveTheme,
                Kind = Kind.Color, Enabled = canEdit, Label = label, Desc = Plain(desc),
            };
            Opt locked = editable ? null : Note($"{active.name} is a built-in theme, so its colours can't be changed. Go to Theme and press NEW to make a copy you can edit.");
            if (!advanced)
            {
                ColorTheme ct = active.ColorTheme, vt = vanilla?.ColorTheme;
                AddGroup(list, "Colours", "The rest are worked out from these",
                    locked,
                    C(ct.AllClear, vt?.AllClear, "Primary", "Static HUD and TacScreen elements, and readings in the all clear state (fuel, AoA)."),
                    C(ct.HudUnitFriendly, vt?.HudUnitFriendly, "Secondary", "Friendly units."),
                    C(ct.Warning, vt?.Warning, "Warning", "Warning states, flashing HUD units, selected hostile map icons."),
                    C(ct.Alert, vt?.Alert, "Danger", "Critical states, hostile HUD units, target pings."),
                    C(ct.HudUnitNeutral, vt?.HudUnitNeutral, "Neutral", "Neutral units and map icons."));
            }
            else
            {
                void Section(string label, string note, List<Tuple<string, Color, string>> cols, List<Tuple<string, Color, string>> defs)
                {
                    if (cols == null) return;
                    var opts = new Opt[cols.Count + 1];
                    opts[0] = locked;
                    for (int i = 0; i < cols.Count; i++)
                    {
                        Color? d = defs != null && i < defs.Count ? defs[i].Item2 : (Color?)null;
                        opts[i + 1] = C(cols[i].Item2, d, cols[i].Item1.Trim(), cols[i].Item3);
                    }
                    AddGroup(list, label, note, opts);
                }
                Section("Colours", "Shared by the HUD, map and menus", active.ColorTheme.GetColors(), vanilla?.ColorTheme.GetColors());
                Section("HUD", "The head-up display", active.HudTheme.GetColors(), vanilla?.HudTheme.GetColors());
                Section("Tac Screen", "The tactical screen", active.TacScreenTheme.GetColors(), vanilla?.TacScreenTheme.GetColors());
                Section("Menu", "Menus", active.MenuTheme.GetColors(), vanilla?.MenuTheme.GetColors());
            }
        }

        private static string Plain(string s) => string.IsNullOrEmpty(s) ? "" :
            System.Text.RegularExpressions.Regex.Replace(s, "<[^>]+>", "").Replace("\n\n", " ").Replace("\n", " ").Trim();

        private static MethodInfo derive;

        /// <summary>Save the theme's colours, the way the game's Save button does.</summary>
        private static void SaveTheme()
        {
            ThemeGroup active = ThemeManager.Active;
            if (active == null || active.Origin == ThemeGroup.ThemeOrigin.Scriptable_Object || !tabGroups.TryGetValue(STab.Accessibility, out List<Group> list)) return;
            List<Color> Colors(string group) => list.FirstOrDefault(g => g.Label == group)?.Opts.Where(o => o.Kind == Kind.Color).Select(o => (Color)Value(o)).ToList();
            List<Color> ct, hud, tac, menu;
            if (PlayerSettings.themeGroupEditorAdvancedMode)
            {
                ct = Colors("Colours"); hud = Colors("HUD"); tac = Colors("Tac Screen"); menu = Colors("Menu");
            }
            else
            {
                if (derive == null) derive = AccessTools.Method(typeof(AccessibilityMenu), "ApplyBasicModeColorDerivation");
                if (derive == null) throw new MissingMethodException("AccessibilityMenu.ApplyBasicModeColorDerivation");
                var args = new object[] { Colors("Colours"), null, null, null, null };
                derive.Invoke(null, args);
                ct = (List<Color>)args[1]; hud = (List<Color>)args[2]; tac = (List<Color>)args[3]; menu = (List<Color>)args[4];
            }
            if (ct != null) active.ColorTheme.SetColors(ct);
            if (hud != null) active.HudTheme.SetColors(hud);
            if (tac != null) active.TacScreenTheme.SetColors(tac);
            if (menu != null) active.MenuTheme.SetColors(menu);
            ThemeManager.SaveActiveThemeGroup();
            ThemeManager.NotifyThemeGroupChanged();
        }
    }
}

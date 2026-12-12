using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// NO Aces High (plugin NOAcesHigh) draws two HUD pieces of its own when UI Plus isn't there to host them:
    /// squadron health bars along the bottom of the screen and an ace threat gauge near the top centre, at
    /// spots set in its config (fractions of the screen). By default the bars run under NOWT's weapons panel,
    /// action log and minimap, and the gauge sits on NOWT's target camera. The gauge can be moved anywhere; placed
    /// along the bottom (over the minimap, say) it counts as a bottom piece like the bars. While a piece is showing, NOWT
    /// moves its own panels clear of it (see HudRoot's docks); NO Aces High's settings are never changed.
    ///
    /// It also plays an intro for each ace squadron. In single player (or with its multiplayer cinematic option)
    /// that intro cuts the camera away to the aces behind a title card; <see cref="IntroCinematic"/> is true for
    /// that stretch, and NOWT's HUD, crosshair, throttle readout and G effects stand down for it.
    ///
    /// Read by reflection only (HudLayoutBridge.Health / Threat places, SquadronHealth.Current, ThreatBar.Read,
    /// IntroDirector.Playing / CameraCut / Clock / Plan, IntroPlan.CameraEnd); a renamed member turns that part
    /// of the integration off with one warning.
    /// </summary>
    internal static class AcesHighCompat
    {
        public const string Guid = "NOAcesHigh";

        /// <summary>Only pieces in these bands (fraction of the screen height) can touch NOWT's panels.</summary>
        public const float BottomBand = 0.25f, TopBand = 0.3f;

        private static bool looked, installed, broken;
        private static PropertyInfo healthPlace, threatPlace;
        private static MethodInfo healthCurrent, threatRead;
        private static FieldInfo placeX, placeY, placeScale, readingShow;
        private static PropertyInfo introPlaying, introCut, introClock, introPlan;
        private static FieldInfo planCameraEnd;
        private static bool introBroken;
        private static int introFrame = -1;
        private static bool introCinematic;

        private static int frame = -1;
        private static float healthTop, threatTop, threatBottom = 1f;

        public static bool Enabled
        {
            get
            {
                if (!NowtCore.Cfg.AcesHighIntegration.Value) return false;
                if (!looked) Look();
                return installed && !broken;
            }
        }

        /// <summary>Top of the health bars while they show (fraction of screen height from the bottom), else 0.</summary>
        public static float HealthTop { get { Refresh(); return healthTop; } }

        /// <summary>Top of the threat gauge while it shows in the bottom band, anywhere across (fraction of screen
        /// height from the bottom), else 0. NOWT's bottom panels rise above it as they do for the health bars.</summary>
        public static float ThreatTop { get { Refresh(); return threatTop; } }

        /// <summary>Highest top of NO Aces High's pieces along the bottom (health bars, threat gauge), else 0.</summary>
        public static float BottomTop { get { Refresh(); return Math.Max(healthTop, threatTop); } }

        /// <summary>Bottom of the threat gauge while it shows near the top centre (fraction from the bottom), else 1.</summary>
        public static float ThreatBottom { get { Refresh(); return threatBottom; } }

        /// <summary>True while a NO Aces High intro has the camera cut away to the aces (see
        /// <see cref="ForeignHudMath.AcesIntroCovers"/>). False without the mod or with the integration off.</summary>
        public static bool IntroCinematic
        {
            get
            {
                int f = Time.frameCount;
                if (f == introFrame) return introCinematic;
                introFrame = f;
                introCinematic = false;
                if (!NowtCore.Cfg.AcesHighIntegration.Value) return false;
                if (!looked) Look();
                if (!installed || introBroken) return false; // independent of the HUD-placement part
                try
                {
                    if (!(bool)introPlaying.GetValue(null) || !(bool)introCut.GetValue(null)) return false;
                    object plan = introPlan.GetValue(null);
                    if (plan == null) return false;
                    introCinematic = ForeignHudMath.AcesIntroCovers(true, true,
                        (float)introClock.GetValue(null), (float)planCameraEnd.GetValue(plan));
                }
                catch (Exception e)
                {
                    introBroken = true;
                    NowtCore.Log.LogWarning($"NO Aces High intro can't be read ({e.Message}): NOWT's HUD stays up during its intros.");
                }
                return introCinematic;
            }
        }

        private static void Refresh()
        {
            int f = Time.frameCount;
            if (f == frame) return;
            frame = f;
            healthTop = 0f;
            threatTop = 0f;
            threatBottom = 1f;
            if (!Enabled) return;
            try
            {
                if (healthCurrent.Invoke(null, null) != null)
                {
                    object p = healthPlace.GetValue(null);
                    healthTop = ForeignHudMath.AcesHealthTop((float)placeY.GetValue(p), (float)placeScale.GetValue(p), rows: 1);
                }
                object reading = threatRead.Invoke(null, null);
                if (reading != null && (bool)readingShow.GetValue(reading))
                {
                    object p = threatPlace.GetValue(null);
                    float x = (float)placeX.GetValue(p), y = (float)placeY.GetValue(p), scale = (float)placeScale.GetValue(p);
                    if (y < BottomBand) // along the bottom, anywhere across: the bottom panels span the width
                        threatTop = ForeignHudMath.AcesThreatTop(y, scale);
                    else if (Mathf.Abs(x - 0.5f) < 0.2f) // only the centre of the top edge holds NOWT panels (target camera)
                        threatBottom = ForeignHudMath.AcesThreatBottom(y, scale);
                }
            }
            catch (Exception e) { Fail(e); }
        }

        private static void Look()
        {
            looked = true;
            var info = Mods.Find(Guid, "NO Aces High");
            installed = info != null;
            if (!installed) return;

            Type bridge = AccessTools.TypeByName("NOAcesHigh.HudLayoutBridge");
            Type place = AccessTools.TypeByName("NOAcesHigh.HudPlace");
            Type health = AccessTools.TypeByName("NOAcesHigh.SquadronHealth");
            Type threat = AccessTools.TypeByName("NOAcesHigh.ThreatBar");
            Type reading = threat != null ? AccessTools.Inner(threat, "Reading") : null;
            healthPlace = bridge != null ? AccessTools.Property(bridge, "Health") : null;
            threatPlace = bridge != null ? AccessTools.Property(bridge, "Threat") : null;
            healthCurrent = health != null ? AccessTools.Method(health, "Current") : null;
            threatRead = threat != null ? AccessTools.Method(threat, "Read") : null;
            placeX = place != null ? AccessTools.Field(place, "X") : null;
            placeY = place != null ? AccessTools.Field(place, "Y") : null;
            placeScale = place != null ? AccessTools.Field(place, "Scale") : null;
            readingShow = reading != null ? AccessTools.Field(reading, "Show") : null;

            Type director = AccessTools.TypeByName("NOAcesHigh.IntroDirector");
            Type plan = AccessTools.TypeByName("NOAcesHigh.IntroPlan");
            introPlaying = director != null ? AccessTools.Property(director, "Playing") : null;
            introCut = director != null ? AccessTools.Property(director, "CameraCut") : null;
            introClock = director != null ? AccessTools.Property(director, "Clock") : null;
            introPlan = director != null ? AccessTools.Property(director, "Plan") : null;
            planCameraEnd = plan != null ? AccessTools.Field(plan, "CameraEnd") : null;
            if (introPlaying == null || introCut == null || introClock == null || introPlan == null || planCameraEnd == null)
            {
                introBroken = true;
                NowtCore.Log.LogWarning($"NO Aces High {info.Metadata?.Version} found, but its intro can't be read (renamed in an update?): " +
                    "NOWT's HUD stays up during its intros.");
            }

            if (healthPlace == null || threatPlace == null || healthCurrent == null || threatRead == null ||
                placeX == null || placeY == null || placeScale == null || readingShow == null)
            {
                broken = true;
                NowtCore.Log.LogWarning($"NO Aces High {info.Metadata?.Version} found, but its HUD placement can't be read (renamed in an update?): " +
                    "NOWT's panels won't move clear of its health bars and threat gauge.");
                return;
            }
            NowtCore.Log.LogInfo($"NO Aces High {info.Metadata?.Version} found: NOWT's panels move clear of its health bars and threat gauge while they show.");
        }

        private static void Fail(Exception e)
        {
            if (broken) return;
            broken = true;
            NowtCore.Log.LogWarning($"NO Aces High integration off for this session: {e.Message}");
        }
    }
}

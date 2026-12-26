using System;
using System.Collections.Generic;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// What one module needs to know about another. Each module fills in the parts it owns when it loads;
    /// the defaults are what holds while that module isn't installed. Nothing here needs the other module's
    /// DLL, so any combination of NOWT-UI, NOWT-MouseFlight, NOWT-Tweaks and NOWT-LockOverhaul works.
    /// </summary>
    internal static class Bridge
    {
        // --- From NOWT-MouseFlight ---

        /// <summary>True while mouse aim is flying the plane (chase or cockpit).</summary>
        public static Func<bool> MouseAimLive = () => false;

        /// <summary>The aircraft mouse aim is flying, or null.</summary>
        public static Func<Aircraft> MouseAimAircraft = () => null;

        /// <summary>True while the mouse-aim ring is on screen (so HUD parts can keep clear of it).</summary>
        public static Func<bool> AimRingShown = () => false;

        /// <summary>True while the crosshair's nose marker is on screen (the gun pip then needs no cross of its own).</summary>
        public static Func<bool> NoseMarkerShown = () => false;

        // --- From NOWT-LockOverhaul ---

        /// <summary>Enemy units that have a radar missile locked on this aircraft right now (none without the lock overhaul).</summary>
        public static Func<Aircraft, IList<Unit>> RadarLocksOnMe = _ => Array.Empty<Unit>();

        /// <summary>
        /// True while the lock overhaul changes the target list for one launch (only the target the missile goes to,
        /// or none for a wasted shot), puts the selection back right after, or makes a salvo's locked targets the selection. NOWT-Tweaks' lock rules must leave
        /// those changes alone: they are not new locks and must not trim a multi-lock selection.
        /// </summary>
        public static bool TemporaryTargetChange;

        /// <summary>
        /// Call after picking a new selection for the player (e.g. NOWT-Tweaks' defensive target): drops the lock
        /// overhaul's pending put-back of the selection from just before a launch, so the new pick stays.
        /// </summary>
        public static Action KeepPlayerSelection = () => { };

        // --- From NOWT-Tweaks ---

        /// <summary>True while this aircraft's flares and ECM fire together (the HUD then marks both as selected).</summary>
        public static Func<Aircraft, bool> BothCountermeasures = _ => false;

        // --- From NOWT-UI ---

        /// <summary>True while NOWT-UI's HUD is on screen.</summary>
        public static Func<bool> HudVisible = () => false;

        /// <summary>True while the helicopter HUD's W marks the nose (the crosshair then hides its nose marker).</summary>
        public static Func<bool> HeliNoseShown = () => false;

        /// <summary>How far the helicopter nose symbol reaches from the nose point along a unit direction (reference px).</summary>
        public static Func<Vector2, float> HeliNoseReach = _ => 0f;

        /// <summary>
        /// While the chase-view gun pip shows: the gun's axis at the target's range (world). The nose marker goes
        /// there instead of 2 km out, so it lines up with the pip exactly from the chase camera. Else null.
        /// </summary>
        public static Func<Vector3?> GunBoresight = () => null;

        /// <summary>True while the selected missile has a target but can't be fired yet (the crosshair shows an X).</summary>
        public static Func<bool> CantFire = () => false;

        /// <summary>True while the spawn screen's airbase list has the mouse (the big map mustn't drag then).</summary>
        public static Func<bool> SpawnScreenBlocksMapDrag = () => false;

        // --- Mission customization (NOWT-UI's page, NOWT-Tweaks' Battle Size) ---

        /// <summary>
        /// From NOWT-UI: the customized copy of a mission was written by NOWT's Customize Mission page, which shows
        /// the number of AI aircraft in the air. Battle Size then takes that copy's limits as they are.
        /// </summary>
        public static bool AiLimitsPicked;

        /// <summary>From NOWT-Tweaks: how many AI aircraft a side gets in this mission when its own limit is this number.</summary>
        public static Func<Mission, int, int> AiAircraftLimit = (_, limit) => limit;

        /// <summary>From NOWT-Tweaks: how many of a picked number still launch while the frame rate is too low.</summary>
        public static Func<int, int> AiAircraftWhileSlow = picked => picked;

        // --- Pilot skill (NOWT-Tweaks) ---

        /// <summary>The picked pilot skill, which is a setting and not part of any mission. Null without NOWT-Tweaks.</summary>
        public static Func<PilotSkill> PilotSkillPick;

        /// <summary>Changes the picked pilot skill. Null without NOWT-Tweaks.</summary>
        public static Action<PilotSkill> PickPilotSkill;

        /// <summary>The level this player, the local one, flies at right now. Null without NOWT-Tweaks.</summary>
        public static Func<Player, PilotSkill> PilotLevel;
    }
}

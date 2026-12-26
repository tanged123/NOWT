using System.Collections.Generic;

namespace NOWT
{
    /// <summary>How much Overwatch says without being asked.</summary>
    internal enum RadioCallLevel { Low, Normal, Off }

    /// <summary>
    /// Thins out what Overwatch says by itself (no Unity types, so it is unit tested). Only routine calls count, sorted by
    /// Overwatch's own event names; everything else (missile warnings, attacks on bases, pilots hit, fuel, the tower, answers
    /// to you) always goes out. On Low:
    /// • after any routine call the radio is left alone for <see cref="Quiet"/> seconds;
    /// • each kind also has a gap of its own (<see cref="Gap"/>), so one kind can't take every turn;
    /// • a contact is reported once: again only after <see cref="Remember"/> seconds. Its marker shows where it is.
    /// </summary>
    internal sealed class RadioCalls
    {
        public enum Kind { Always, Contact, Chatter, Help }

        public const float Quiet = 60f, Remember = 600f;

        /// <summary>How near a new hostile aircraft has to be for a picture call on Low, in metres.</summary>
        public const float PictureRange = 40000f;

        private static readonly Dictionary<string, Kind> kinds = new Dictionary<string, Kind>
        {
            ["PictureUpdate"] = Kind.Contact, ["VectorToTarget"] = Kind.Contact, ["NewContact"] = Kind.Contact, ["RtbVector"] = Kind.Contact,

            ["BattlefieldChatter"] = Kind.Chatter, ["GroundRoutineChatter"] = Kind.Chatter, ["FriendlyWeaponCall"] = Kind.Chatter,
            ["FriendlyDefensiveCall"] = Kind.Chatter, ["FriendlyPilotRtb"] = Kind.Chatter, ["NavalContact"] = Kind.Chatter, ["NavalIntercom"] = Kind.Chatter,

            ["GroundSupportHail"] = Kind.Help, ["GroundSupportLead"] = Kind.Help, ["SupportCoordination"] = Kind.Help, ["LostContactCheck"] = Kind.Help,
            ["CounterBatteryOffer"] = Kind.Help, ["StrikeOpportunity"] = Kind.Help, ["NavalRequest"] = Kind.Help, ["NavalCoordination"] = Kind.Help,
        };

        /// <summary>From this priority up, Overwatch is answering you when it talks about a contact.</summary>
        private const int Answer = 60;

        private readonly float[] last = { float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity };
        private readonly Dictionary<uint, float> reported = new Dictionary<uint, float>();
        private float lastAny = float.NegativeInfinity;

        public static Kind Of(string type, int priority)
        {
            if (type == null || !kinds.TryGetValue(type, out Kind kind)) return Kind.Always;
            return kind == Kind.Contact && priority >= Answer ? Kind.Always : kind;
        }

        /// <summary>Seconds between two calls of one kind.</summary>
        public static float Gap(Kind kind) => kind == Kind.Help ? 240f : kind == Kind.Always ? 0f : 120f;

        /// <summary>Whether a call of this kind has its turn now, whatever it is about.</summary>
        public bool Ready(RadioCallLevel level, Kind kind, float now)
        {
            if (kind == Kind.Always || level == RadioCallLevel.Normal) return true;
            if (level == RadioCallLevel.Off) return false;
            if (now < lastAny) Reset(); // the mission clock started over
            return now - lastAny >= Quiet && now - last[(int)kind] >= Gap(kind);
        }

        /// <summary>Whether this contact was reported lately. 0: not about one contact.</summary>
        public bool Known(uint contact, float now) =>
            contact != 0 && reported.TryGetValue(contact, out float at) && now >= at && now - at < Remember;

        public bool Allow(RadioCallLevel level, Kind kind, uint contact, float now) =>
            Ready(level, kind, now) && !(level == RadioCallLevel.Low && kind == Kind.Contact && Known(contact, now));

        /// <summary>Call when it really went out.</summary>
        public void Said(Kind kind, uint contact, float now)
        {
            if (kind == Kind.Always) return;
            lastAny = last[(int)kind] = now;
            if (kind == Kind.Contact && contact != 0) reported[contact] = now;
        }

        private void Reset()
        {
            lastAny = float.NegativeInfinity;
            for (int i = 0; i < last.Length; i++) last[i] = float.NegativeInfinity;
            reported.Clear();
        }
    }
}

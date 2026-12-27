using System;

namespace NOWT
{
    /// <summary>
    /// The wording and shares behind Overwatch's radio in NOWT's HUD (no Unity types, so it is unit tested):
    /// how a caption names its speaker, how many show and for how long, and how loud each voice is.
    /// </summary>
    internal static class RadioText
    {
        /// <summary>Who announces NO Aces High's squadrons when Overwatch is the AWACS already.</summary>
        public const string CentralCommand = "CENTRAL COMMAND";

        /// <summary>Captions on screen at once; more would reach down to the speed and throttle readouts.</summary>
        public const int CaptionRows = 3;

        /// <summary>With what was said last kept below them, in the command view, which has no speed or throttle.</summary>
        public const int HistoryRows = 4;

        /// <summary>Height to count on for a caption with two lines of words on its panel, and the gap under it.</summary>
        public const float CaptionRoom = 82f;

        /// <summary>Share of its volume Overwatch keeps while the WSO talks.</summary>
        public const float UnderWso = 0.3f;

        /// <summary>
        /// Share of its volume Overwatch's or the WSO's line keeps when an ace starts talking over it (or a squadron's
        /// intro starts). Aces come first: nothing new starts while one talks.
        /// </summary>
        public const float UnderAces = 0.12f;

        /// <summary>
        /// The speaker in front of a caption: capitals, "You / Falcon 1-1" cut to "YOU", and the channel's short name
        /// when the call came in on a channel you only monitor ("ARROW 2-1 [TAC]").
        /// </summary>
        public static string Speaker(string speaker, string net, bool monitored)
        {
            string who = (speaker ?? "").Trim();
            if (who.StartsWith("You /", StringComparison.OrdinalIgnoreCase)) who = "You";
            if (who.Length == 0) who = "Radio";
            who = who.ToUpperInvariant();
            return monitored && !string.IsNullOrEmpty(net) ? $"{who} [{net}]" : who;
        }

        /// <summary>True when a caption is the last one again, cut off where its speaker was ("Viper three-one—").</summary>
        public static bool CutShort(string whole, string now) =>
            whole != null && now != null && now.EndsWith("—", StringComparison.Ordinal)
            && whole.StartsWith(now.Substring(0, now.Length - 1), StringComparison.Ordinal);

        /// <summary>A channel's short name from Overwatch's number for it (1 Command, 2 Tactical, 3 Air, 4 Tower); "" for none.</summary>
        public static string Net(int net)
        {
            switch (net)
            {
                case 1: return "CMD";
                case 2: return "TAC";
                case 3: return "AIR";
                case 4: return "TWR";
                default: return "";
            }
        }

        /// <summary>
        /// The speaker of a NO Aces High line when Overwatch is there too: Overwatch is the AWACS, so the
        /// mod's own "AWACS" is somebody else, Central Command. Anyone else keeps their name.
        /// </summary>
        public static string Controller(string speaker) =>
            string.Equals((speaker ?? "").Trim(), "AWACS", StringComparison.OrdinalIgnoreCase) ? CentralCommand : speaker;

        /// <summary>
        /// What keeps the radio from working, in a few words for the HUD, or null while it works: missing recordings
        /// first (nobody can be heard), then, for a pilot who talks to it, the speech recognition and the microphone.
        /// Still loading isn't a problem.
        /// </summary>
        public static string Problem(bool recordingsMissing, bool voice, bool speechDown, bool microphone, string inputError)
        {
            if (recordingsMissing) return "NO VOICE RECORDINGS FOUND";
            if (!voice) return null;
            if (speechDown) return "SPEECH RECOGNITION OFFLINE";
            if (!microphone) return "NO MICROPHONE FOUND";
            return string.IsNullOrEmpty(inputError) ? null : "SPEECH RECOGNITION FAILED";
        }

        /// <summary>
        /// Share of Overwatch's volume a call gets: background chatter its own setting (0 to 1), and everything
        /// less of its share while another mod's voice talks.
        /// </summary>
        public static float Share(bool chatter, float chatterVolume, bool aceTalks, bool wsoTalks) =>
            (chatter ? Math.Max(0f, Math.Min(1f, chatterVolume)) : 1f) * (aceTalks ? UnderAces : wsoTalks ? UnderWso : 1f);

        /// <summary>A channel as Overwatch lists it ("CMD SEL", "TWR OFF") without the state, which the panel shows by its look.</summary>
        public static string Channel(string chip)
        {
            string text = (chip ?? "").Trim();
            int space = text.IndexOf(' ');
            return space < 0 ? text : text.Substring(0, space);
        }

        /// <summary>Seconds a caption without a time of its own stays up: enough to notice it and read it.</summary>
        public static float ReadingTime(string text) => 3f + (text ?? "").Length * 0.06f;
    }
}

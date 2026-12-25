using System;

namespace NOWT
{
    /// <summary>
    /// The wording and shares behind Overwatch's radio in NOWT's HUD (no Unity types, so it is unit tested):
    /// how a caption names its speaker, how many lines the radio may take, and how loud it is under another mod's voice.
    /// </summary>
    internal static class RadioText
    {
        /// <summary>Overwatch's name on the radio, as its captions write it.</summary>
        public const string Overwatch = "OVERWATCH";

        /// <summary>Lines the message stack may hold in all while the radio is talking, so it stays above the sight.</summary>
        public const int StackLines = 4;

        /// <summary>Share of its volume Overwatch keeps while an ace's or the WSO's recorded line plays, or a squadron's intro runs.</summary>
        public const float UnderVoices = 0.3f;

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
        /// The speaker of a NO Aces High line when Overwatch is there too: its "AWACS" is the same controller, so the
        /// line goes out under Overwatch's name. Anyone else keeps theirs.
        /// </summary>
        public static string Controller(string speaker) =>
            string.Equals((speaker ?? "").Trim(), "AWACS", StringComparison.OrdinalIgnoreCase) ? Overwatch : speaker;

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

        /// <summary>Game messages that still fit under this many radio lines (at most max; always room for one).</summary>
        public static int MessagesUnder(int radioLines, int max) =>
            Math.Max(1, Math.Min(max, StackLines - Math.Max(0, radioLines)));
    }
}

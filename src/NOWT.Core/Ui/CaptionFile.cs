using System;
using System.Collections.Generic;

namespace NOWT
{
    /// <summary>
    /// What the lines of a voice pack say, from the captions file in its folder (no Unity types, so it is unit tested).
    /// One recording per line, its file name, a tab and the words: "fox2_1.wav[tab]Fox two!". Empty lines and lines
    /// starting with # are skipped; the last entry for a file counts.
    /// </summary>
    internal sealed class CaptionFile
    {
        public const string FileName = "captions.txt";

        private readonly Dictionary<string, string> words = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public int Count => words.Count;

        public static CaptionFile Parse(IEnumerable<string> lines)
        {
            var file = new CaptionFile();
            foreach (string line in lines)
            {
                if (line.StartsWith("#", StringComparison.Ordinal)) continue;
                int tab = line.IndexOf('\t');
                if (tab < 0) continue;
                string name = line.Substring(0, tab).Trim(), text = line.Substring(tab + 1).Trim();
                if (name.Length > 0 && text.Length > 0) file.words[name] = text;
            }
            return file;
        }

        /// <summary>
        /// The words of a recording by its file name or path; null if the file doesn't list it. WSO Yappinator cuts letters off
        /// the front of the path it names a clip by, now and then some of the file name too: then the one listed file
        /// that ends the same counts.
        /// </summary>
        public string Words(string recording)
        {
            if (string.IsNullOrEmpty(recording)) return null;
            string name = recording.Substring(recording.LastIndexOfAny(new[] { '/', '\\' }) + 1);
            if (name.Length == 0) return null;
            if (words.TryGetValue(name, out string text)) return text;
            string found = null;
            foreach (KeyValuePair<string, string> w in words)
            {
                if (!w.Key.EndsWith(name, StringComparison.OrdinalIgnoreCase)) continue;
                if (found != null) return null; // more than one: don't guess
                found = w.Value;
            }
            return found;
        }
    }
}

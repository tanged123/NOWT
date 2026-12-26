using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace NOWT.Tests
{
    /// <summary>
    /// The colours, tabs and key caps of NOWT's screens are made in one place each (SortieKit). A screen that makes its
    /// own is how they drifted apart before.
    /// </summary>
    public class LookRuleTests
    {
        // SortieNeon: the lines' own colours. HangarModelPreview: light on a weapon's model, not part of a screen.
        private static readonly string[] Palette = { "SortieKit.cs", "SortieNeon.cs", "HangarModelPreview.cs" };

        private static string Ui([CallerFilePath] string here = "") =>
            Path.Combine(Path.GetDirectoryName(here), "..", "..", "src", "NOWT.UI");

        private static IEnumerable<string> Offenders(string pattern, params string[] allowed) =>
            from file in Directory.GetFiles(Ui(), "*.cs")
            where !allowed.Contains(Path.GetFileName(file))
            from line in File.ReadAllLines(file).Select((text, i) => (text, number: i + 1))
            where Regex.IsMatch(line.text, pattern) && !line.text.TrimStart().StartsWith("//")
            select $"{Path.GetFileName(file)}:{line.number}: {line.text.Trim()}";

        [Fact]
        public void Screens_take_their_colours_from_the_palette() =>
            Assert.Empty(Offenders(@"new Color32\(0x", Palette));

        [Fact]
        public void Key_caps_and_tabs_have_one_look() =>
            Assert.Empty(Offenders(@"""EscKey""|\.(under|line)\.color = .*\bon\b.*Gold", "SortieKit.cs"));
    }
}

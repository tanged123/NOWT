using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace NOWT.Tests
{
    /// <summary>
    /// Every screen and the HUD use the same two fonts. SortieKit holds the rule and the fonts; these files build the
    /// labels everything else is made of. Any other file that picks a font itself brings a third one back.
    /// </summary>
    public class FontRuleTests
    {
        private static readonly string[] LabelMakers = { "SortieKit.cs", "MenuKit.cs", "HudB.cs" };

        // texts the game or another mod made, which NOWT only adds to
        private static readonly string[] ForeignTexts = { "OverwatchMarkers.cs", "GamePopups.cs" };

        private static string Ui([CallerFilePath] string here = "") =>
            Path.Combine(Path.GetDirectoryName(here), "..", "..", "src", "NOWT.UI");

        private static IEnumerable<string> Offenders(string pattern, params string[] allowed) =>
            from file in Directory.GetFiles(Ui(), "*.cs")
            where !allowed.Contains(Path.GetFileName(file))
            from line in File.ReadAllLines(file).Select((text, i) => (text, number: i + 1))
            where Regex.IsMatch(line.text, pattern) && !line.text.TrimStart().StartsWith("//")
            select $"{Path.GetFileName(file)}:{line.number}: {line.text.Trim()}";

        [Fact]
        public void Screens_make_their_text_with_the_shared_labels() =>
            Assert.Empty(Offenders(@"\bUi\.Label\(|AddComponent<TextMeshProUGUI>", LabelMakers.Concat(ForeignTexts).ToArray()));

        [Fact]
        public void No_screen_sets_a_font_itself() =>
            Assert.Empty(Offenders(@"\.(font|fontAsset)\s*=(?!=|\s*\w+\.font;)", LabelMakers.Concat(ForeignTexts).ToArray()));

        [Fact]
        public void The_symbol_font_is_never_used_for_text() =>
            Assert.Empty(Offenders(@"Face\.Symbols", "SortieKit.cs"));
    }
}

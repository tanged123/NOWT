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
        // WeaponTurntable: light on a weapon's model, not part of a screen.
        private static readonly string[] Palette = { "SortieKit.cs", "WeaponTurntable.cs" };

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
        public void Picked_things_are_lighter_and_never_gold() =>
            Assert.Empty(Offenders(@"\b(on|sel|picked|changed|listening) \? S\.Gold", "SortieKit.cs"));

        // The unit bar and the HUD's lines are instruments, with captions as the game's own HUD has them. The boot curtain
        // writes the game's name when its logo can't be found.
        private static readonly string[] Instruments = { "SortieKit.cs", "SpectatorPanel.cs", "AcesLine.cs", "BootCurtain.cs" };

        [Fact]
        public void Menus_have_no_wide_lettering() =>
            Assert.Empty(Offenders(@"\b(Fc|F|Face)\.Wide\b", Instruments));

        /// <summary>Capitals are for the one button that leads on; everything else is written as a sentence.</summary>
        [Fact]
        public void Capitals_are_only_on_main_buttons()
        {
            string[] main = { "RESUME", "NEXT", "START MISSION", "START FIGHT", "CALL ACES", "TO HANGAR", "SUBSCRIBE", "APPLY", "JOIN", "DONE", "HOST" };
            var words = from file in Directory.GetFiles(Ui(), "*.cs")
                        where Regex.IsMatch(Path.GetFileName(file), @"^(Hangar|Encyclopedia|Settings|Missions|Workshop|Aces(Screen)|Customize|TestRange|Servers|Pause|Spawn|Faction|HostDialog|MainMenuScreen)")
                        from line in File.ReadAllLines(file)
                        where Regex.IsMatch(line, @"\.text = |SetText\(|MakeBtn\(|GoButton\(|FixedButton\(|Caps\(") && !line.TrimStart().StartsWith("//")
                        from Match m in Regex.Matches(line, "\"([A-Z]{4,}[A-Z ]*)[\"{:]")
                        where !main.Any(w => m.Groups[1].Value.StartsWith(w))
                        select $"{Path.GetFileName(file)}: {m.Groups[1].Value}";
            Assert.Empty(words);
        }
    }
}

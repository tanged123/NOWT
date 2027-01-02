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

        // The boot curtain writes the game's name when its logo can't be found.

        [Fact]
        public void Menus_have_no_wide_lettering() =>
            Assert.Empty(Offenders(@"\b(Fc|F|Face)\.Wide\b", "SortieKit.cs", "BootCurtain.cs"));

        /// <summary>Tiers of aircraft and ace squadrons are for the pack's rules, not for players: no screen names one.
        /// Armour tier is the game's own figure for a vehicle's armour, and AcesBridge writes nothing on a screen.</summary>
        [Fact]
        public void No_screen_names_a_balance_tier() =>
            Assert.Empty(Offenders("(?i)\"[^\"]*\\b(fodder|workhorse|(?<!armour )(?-i:tier))\\b", "AcesBridge.cs"));

        /// <summary>On the flight HUD gauges are green, and what is said or named is white and a sentence (HudB.Words).</summary>
        [Fact]
        public void Words_on_the_flight_hud_are_white_sentences()
        {
            string[] files = { "RadioCaptions.cs", "GameMessages.cs", "ActionLog.cs", "KillFeed.cs", "KillLog.cs", "ObjectiveMarkers.cs" };
            foreach (string file in files)
            {
                string code = File.ReadAllText(Path.Combine(Ui(), file));
                Assert.Contains("HudB.Words(", code);
                Assert.DoesNotMatch(@"ToUpper|HudB\.(Label|LabelAt|Tag)\b", code);
            }
        }

        /// <summary>A line taller than its box is not drawn at all when it may end in "…": the kill feed was empty for two
        /// days. SortieKit.CutLine gives the line its height; only wrapping paragraphs set the mode themselves.</summary>
        [Fact]
        public void Lines_that_can_be_cut_are_made_by_CutLine()
        {
            var own = from file in Directory.GetFiles(Ui(), "*.cs")
                      where Path.GetFileName(file) != "SortieKit.cs"
                      let code = File.ReadAllText(file)
                      from Match m in Regex.Matches(code, @"([\w.]+)\.overflowMode = TextOverflowModes\.Ellipsis")
                      where !code.Contains(m.Groups[1].Value + ".enableWordWrapping = true")
                      select $"{Path.GetFileName(file)}: {m.Value}";
            Assert.Empty(own);
        }

        /// <summary>Capitals are for the one button that leads on; everything else is written as a sentence.</summary>
        [Fact]
        public void Capitals_are_only_on_main_buttons()
        {
            string[] main = { "RESUME", "NEXT", "START MISSION", "START FIGHT", "CALL FRIENDS", "CALL ACES", "TO HANGAR", "SUBSCRIBE", "APPLY", "JOIN", "DONE", "HOST", "CREATE MISSION", "OPEN MISSION" };
            var words = from file in Directory.GetFiles(Ui(), "*.cs")
                        where Regex.IsMatch(Path.GetFileName(file), @"^(Hangar|Encyclopedia|Settings|Missions|Workshop|Aces(Screen)|Customize|Editor|TestRange|Servers|Pause|Spawn|Faction|HostDialog|MainMenuScreen|SpectatorPanel|CommandControls)")
                        from line in File.ReadAllLines(file)
                        where Regex.IsMatch(line, @"\.text = |SetText\(|MakeBtn\(|GoButton\(|FixedButton\(|Caps\(|Hint\(|MakeCell\(|Use\(|Set\(") && !line.TrimStart().StartsWith("//")
                        from Match m in Regex.Matches(line, "\"([A-Z]{4,}[A-Z ]*)[\"{:]")
                        where !main.Any(w => m.Groups[1].Value.StartsWith(w))
                        select $"{Path.GetFileName(file)}: {m.Groups[1].Value}";
            Assert.Empty(words);
        }
    }
}

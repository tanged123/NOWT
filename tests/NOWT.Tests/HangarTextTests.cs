using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class HangarTextTests
    {
        [Theory]
        [InlineData("Left Fuselage Pylon", "Right Fuselage Pylon", "Fuselage Pylon")]
        [InlineData("Left Wing Pylon", "Right Wing Pylon", "Wing Pylon")]
        [InlineData("Inner Pylon L", "Inner Pylon R", "")]
        [InlineData("Left Pylon", "right PYLON", "Pylon")]
        [InlineData("Wingtip", "Wingtip", "Wingtip")]
        [InlineData("  Left   Fuselage Pylon ", "Right Fuselage Pylon", "Fuselage Pylon")]
        public void SharedEnding_IsTheCommonTrailingWords(string a, string b, string expected)
        {
            Assert.Equal(expected, HangarText.SharedEnding(a, b));
        }

        [Theory]
        [InlineData("", "Right Fuselage Pylon")]
        [InlineData("Left Fuselage Pylon", null)]
        [InlineData("   ", "Pylon")]
        public void SharedEnding_IsEmptyWithoutBothNames(string a, string b)
        {
            Assert.Equal("", HangarText.SharedEnding(a, b));
        }

        [Theory]
        [InlineData("Inner Wing Pylons", "Inner wing pylons")]
        [InlineData("INNER WING PYLONS", "Inner wing pylons")]
        [InlineData("Wing Pylons (HSAB)", "Wing pylons (HSAB)")]
        [InlineData("Tail Turret (B-52H)", "Tail turret (B-52H)")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void Sentence_KeepsNamesInCapitals(string name, string expected) => Assert.Equal(expected, HangarText.Sentence(name));

        [Theory]
        [InlineData("IR", "IR")]
        [InlineData("IIR", "IIR")]
        [InlineData("arh", "ARH")]
        [InlineData("OPTICAL", "Optical")]
        [InlineData("DEPTH CHARGE", "Depth charge")]
        [InlineData("ANTI-SATELLITE", "Anti-satellite")]
        [InlineData(null, "Other")]
        public void WeaponType_KeepsTheShortsOfGuidance(string key, string expected) => Assert.Equal(expected, HangarText.WeaponType(key));

        [Theory]
        [InlineData("Heavy Rescue (app data)", "Heavy Rescue")]
        [InlineData("BDF Navy", "BDF Navy")]
        [InlineData("Shark mouth (workshop)", "Shark mouth (workshop)")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void Livery_LeavesOutWhereTheGameFoundIt(string label, string expected) => Assert.Equal(expected, HangarText.Livery(label));
    }
}

using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class UnitGroupsTests
    {
        [Theory]
        [InlineData("Fire control", "SNR-125 (S-125)", "R_SAM", "RADAR AND FIRE CONTROL", "Fire control")] // the guide knows best
        [InlineData("", "SAM IR", "AFV", "AIR DEFENCE MISSILES", "Infrared SAM")]
        [InlineData(null, "AFV8 RGM-98", "ART", "ARTILLERY AND MISSILES", "Artillery")] // a code nobody knows: the game's type
        [InlineData("", "TRK", "TRUCK", "SUPPLY AND ENGINEERS", "Supply")]
        [InlineData("New class", null, null, "LIGHT VEHICLES AND DRONES", "Light vehicle")]
        public void Vehicles(string guide, string code, string type, string heading, string label)
        {
            UnitKind k = UnitGroups.Vehicle(guide, code, type);
            Assert.Equal(heading, UnitGroups.Vehicles[k.group].heading);
            Assert.Equal(label, k.label);
        }

        [Theory]
        [InlineData("Battleship", "USS Missouri (BB-63)", "DDG", "BATTLESHIPS", "Battleship")]
        [InlineData("", "Prometheus Class Battlecruiser", "DDG", "BATTLESHIPS", "Battlecruiser")]
        [InlineData("", "Devotion Class Light Carrier", "CV", "CARRIERS", "Carrier")]
        [InlineData("Airborne carrier", "P-1112 Aigaion", "CV", "AIRBORNE CARRIERS", "Airborne carrier")]
        [InlineData("", "Cursor Class LFD", "LFD", "LANDING AND SUPPLY", "Landing craft")]
        [InlineData("Submarine", "PROJECT 955 / BOREI", null, "SUBMARINES", "Submarine")]
        [InlineData("Patrol boat", "Sub chaser", "PB", "PATROL BOATS", "Patrol boat")]
        [InlineData("", "Something new", null, "LANDING AND SUPPLY", "Ship")]
        public void Ships(string guide, string name, string type, string heading, string label)
        {
            UnitKind k = UnitGroups.Ship(guide, name, type);
            Assert.Equal(heading, UnitGroups.Ships[k.group].heading);
            Assert.Equal(label, k.label);
        }

        [Theory]
        [InlineData("CIV", true, "DEFENCES")]
        [InlineData("CIV", false, "CIVILIAN")]
        [InlineData("AMMO", false, "DEPOTS AND AMMUNITION")]
        [InlineData("RDR", false, "RADAR")]
        public void Buildings(string type, bool armed, string heading) =>
            Assert.Equal(heading, UnitGroups.Buildings[UnitGroups.Building(type, armed).group].heading);

        [Theory]
        [InlineData("PROJECT 955 / BOREI   /   16 VLS  •  8 tubes.   G surface/dive   Q / E depth   A / D steer.", "A submarine with 16 missile silos and 8 torpedo tubes.")]
        [InlineData("PROJECT 09852 / BELGOROD   /   0 VLS  •  6 tubes.   G surface/dive", "A submarine with 6 torpedo tubes.")]
        [InlineData("Something else.", "Something else.")]
        [InlineData(null, "")]
        public void BoatDescription_LeavesTheKeysOut(string text, string expected) => Assert.Equal(expected, UnitGroups.BoatDescription(text));

        [Fact]
        public void Missiles_GoByWhatTheyAreFor()
        {
            string Group(MunitionTraits m) => UnitGroups.Missiles[UnitGroups.Missile(m).group].heading;
            Assert.Equal("NUCLEAR", Group(new MunitionTraits { nuclear = true, bomb = true }));
            Assert.Equal("BOMBS", Group(new MunitionTraits { bomb = true, antiSurface = 1f }));
            Assert.Equal("GUIDED SHELLS", Group(new MunitionTraits { shell = true, antiSurface = 1f }));
            Assert.Equal("AGAINST AIRCRAFT AND MISSILES", Group(new MunitionTraits { antiAir = 0.8f, antiSurface = 0.1f, range = 100000f }));
            Assert.Equal("AGAINST AIRCRAFT AND MISSILES", Group(new MunitionTraits { antiMissile = 0.8f }));
            Assert.Equal("AGAINST RADARS", Group(new MunitionTraits { antiRadar = 1f, antiSurface = 0.5f }));
            Assert.Equal("LONG-RANGE STRIKE", Group(new MunitionTraits { antiSurface = 1f, range = 250000f }));
            Assert.Equal("AGAINST GROUND AND SHIPS", Group(new MunitionTraits { antiSurface = 1f, range = 10000f }));
            Assert.Equal("AGAINST GROUND AND SHIPS", Group(default));
        }

        [Fact]
        public void Targets_BestFirst_WithoutTheOnesItIsPoorAt()
        {
            Assert.Equal("ground and ships, aircraft", UnitGroups.Targets(0.5f, 0.1f, 0.9f, 0f));
            Assert.Equal("aircraft, missiles", UnitGroups.Targets(1f, 1f, 0f, 0f));
            Assert.Equal("", UnitGroups.Targets(0f, 0f, 0f, 0f));
        }

        [Fact]
        public void Guidance_KeepsWordsItDoesNotKnow()
        {
            Assert.Equal("Heat seeking", UnitGroups.Guidance("IR"));
            Assert.Equal("Star tracker", UnitGroups.Guidance("Star tracker"));
            Assert.Equal("", UnitGroups.Guidance(null));
        }

        [Fact]
        public void Facts_ReadBothKinds()
        {
            UnitFacts launcher = UnitFacts.ReadUnit(new[] { "Cold War SAM Pack", "someone", "Radar SAM", "Needs a radar.", "", "7.5" });
            Assert.True(launcher.Modded);
            Assert.Equal("Radar SAM", launcher.Kind);
            Assert.Equal(7.5f, launcher.PriceBefore);
            Assert.True(launcher.Matches("cold war", "S-75", "S-75", "Radar SAM"));
            Assert.True(launcher.Matches("s-75", "S-75", "", ""));
            Assert.False(launcher.Matches("tank", "S-75", "S-75", "Radar SAM"));

            UnitFacts own = UnitFacts.ReadWeapon(new[] { "Vanilla", "Shockfront Studios", "Too cheap.", "" });
            Assert.False(own.Modded);
            Assert.Equal("Too cheap.", own.Why);
            Assert.Null(own.PriceBefore);
            Assert.False(UnitFacts.ReadUnit(null).Known);
            Assert.False(default(UnitFacts).Matches("x", null, null, null));
        }
    }
}

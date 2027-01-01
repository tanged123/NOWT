using System;
using System.Collections.Generic;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class AircraftGroupsTests
    {
        [Fact]
        public void Superplanes_ComeLast_AndEveryGroupIsCounted()
        {
            Assert.Equal(AircraftGroups.Count, Enum.GetValues(typeof(AircraftGroup)).Length);
            Assert.Equal(AircraftGroups.Count - 1, (int)AircraftGroup.Superplanes);
        }

        [Theory]
        [InlineData("FS-12", "FS-12 Revoker", "Fighters")]
        [InlineData("F-16M", "F-16M King Viper", "Fighters")]
        [InlineData(null, "XFA-33B Fenrir", "Superplanes")]
        [InlineData("ADF-11F", null, "Superplanes")]
        [InlineData("PW-Mk.I", "PW-Mk.I", "Superplanes")]
        [InlineData("PW-MK1", "PWMK1", "Superplanes")]
        [InlineData("X-02S", "X-02S Strike Wyvern", "Superplanes")]
        [InlineData("T/A-30", "T/A-30 Compass", "Attack")]
        [InlineData("SB-3", "SB-3 Super Buccaneer", "Attack")]
        [InlineData("SB-150", "SB-150 Praetor", "Superheavies")]
        [InlineData("", "Alkyon AB-4", "Bombers")]
        [InlineData("Q-4D", "Q-4D Hammerhead", "Drones")]
        [InlineData("SAH-24", "SAH-24 Wild Vepr", "Helicopters")]
        [InlineData("C-31F", "C-31F Heavy Transport", "Superheavies")]
        [InlineData("A-10E", "A-10E Thunderbolt II", "Attack")]
        [InlineData("AH-31", "AH-31 Kukri", "Helicopters")]
        [InlineData("BT-01", "BT-01 Thunderbolt", "Helicopters")]
        [InlineData("Ka50III", "Ka50III", "Helicopters")] // no autopilot to tell it by
        [InlineData("Ka-50", "Ka-50 Black Shark", "Helicopters")]
        [InlineData("QS-46", "QS-46 Vandal", "Drones")]
        [InlineData("MiG-29SMT", "MiG-29SMT", "Fighters")]
        [InlineData("Su-25", "Su-25 Frogfoot", "Attack")]
        [InlineData("Su-34", "Su-34 Fullback", "Attack")]
        [InlineData("B-52J", "B-52J Stratofortress", "Bombers")]
        [InlineData("B-75", "B-75 Mercator", "Bombers")]
        [InlineData("BG-280", "BG-280 Bastion", "Bombers")]
        [InlineData("KRB-67A", "KRB-67A Ifrit", "Bombers")]
        [InlineData("FQ-20AN", "FQ-20AN Vortex", "Drones")]
        [InlineData("MS-17", "MS-17 Poacher", "Drones")]
        [InlineData("VL-85", "VL-85 Goliath", "Helicopters")]
        [InlineData("P220", "P220 Primrose", "Support")]
        [InlineData("P-220", "P-220 Primrose", "Support")]
        [InlineData("SKUA", "Skua MR-7", "Support")]
        [InlineData("SH-52", "SH-52 Angler", "Helicopters")]
        [InlineData("OHIO", "SSBN-726  /  OHIO MK II", "Subs")]
        [InlineData("K329", "PROJECT 09852  /  BELGOROD", "Subs")]
        [InlineData("K329", "Belgorod Class Submarine", "Subs")]
        [InlineData("MRB-100", "MRB-100 Centurion", "Superheavies")]
        [InlineData("JFD-28", "JFD-28 Courier", "Superheavies")]
        [InlineData("YAL1", "YAL-1 Airborne Laser", "Support")]
        [InlineData("P5", "P-5 Mako", "Support")]
        [InlineData("E9", "E-9 Blackout", "Support")]
        public void KnownAircraft_GoByDesignation(string code, string name, string expected)
        {
            Assert.Equal(expected, AircraftGroups.Of(code, name, default).ToString());
        }

        [Fact]
        public void ALongerNumber_IsAnotherAircraft()
        {
            // FS-3 is known, FS-30 is not: a transport by its traits
            Assert.Equal(AircraftGroup.Support, AircraftGroups.Of("FS-30", "FS-30 Freighter", new AircraftTraits { cargo = true }));
            // nor is a designation found inside another one: "SAH-16" is not the AH-16
            Assert.Equal(AircraftGroup.Fighters, AircraftGroups.Of("SAH-16", "SAH-16", default));
        }

        [Theory]
        [InlineData(true, true, 1f, 0f, 9000f, 100f, "Helicopters")]
        [InlineData(false, true, 1f, 0f, 90000f, 200f, "Support")]
        [InlineData(false, false, 1f, 0f, 56000f, 400f, "Bombers")]
        [InlineData(false, false, 1f, 0.3f, 12000f, 250f, "Attack")]
        [InlineData(false, false, 0.456f, 1f, 6200f, 600f, "Fighters")]
        [InlineData(false, false, 0.8f, 0.8f, 40000f, 600f, "Fighters")]
        [InlineData(false, false, 0f, 0f, 4000f, 175f, "Attack")]
        [InlineData(false, false, 0f, 0f, 12000f, 600f, "Fighters")]
        [InlineData(false, false, 0f, 0f, 0f, 0f, "Fighters")]
        public void UnknownAircraft_GoByTheirTraits(bool helo, bool cargo, float surface, float air, float mass, float speed, string expected)
        {
            var t = new AircraftTraits { helicopter = helo, cargo = cargo, antiSurface = surface, antiAir = air, mass = mass, maxSpeed = speed };
            Assert.Equal(expected, AircraftGroups.Of("ZZ-9", "ZZ-9 Unheard Of", t).ToString());
        }

        [Fact]
        public void OwnList_WinsOverTheKnownOne_LongestFirst()
        {
            var own = AircraftGroups.Parse("KR = Bombers, kr-44=attack; FQ-102 = Heli");
            Assert.Equal(AircraftGroup.Attack, AircraftGroups.Of("KR-44", "KR-44 Revenant", default, own));
            Assert.Equal(AircraftGroup.Bombers, AircraftGroups.Of("KR-67", "KR-67 Ifrit", default, own));
            Assert.Equal(AircraftGroup.Helicopters, AircraftGroups.Of("FQ-102", null, default, own));
            Assert.Equal(AircraftGroup.Fighters, AircraftGroups.Of("FS-12", null, default, own));
        }

        [Fact]
        public void ThePacksGroup_ComesAfterThePlayersAndBeforeOurs()
        {
            var own = AircraftGroups.Parse("KR-44 = Attack");
            Assert.Equal(AircraftGroup.Attack, AircraftGroups.Of("KR-44", null, default, own, "Bombers"));
            Assert.Equal(AircraftGroup.Bombers, AircraftGroups.Of("KR-67", null, default, own, "Bombers"));
            Assert.Equal(AircraftGroup.Fighters, AircraftGroups.Of("KR-67", null, default, own, "A heading of a later version"));
        }

        [Theory]
        [InlineData("Fighters", "Fighters")]
        [InlineData("Superplanes", "Superplanes")]
        [InlineData("Attack and trainers", "Attack")]
        [InlineData("Bombers", "Bombers")]
        [InlineData("Drones", "Drones")]
        [InlineData("Superheavies", "Superheavies")]
        [InlineData("Helicopters", "Helicopters")]
        [InlineData("Support", "Support")]
        public void ThePacksHeadings_AreUnderstood(string heading, string expected)
        {
            Assert.Equal(expected, AircraftGroups.Of("ZZ-9", "ZZ-9 Unheard Of", default, null, heading).ToString());
        }

        [Fact]
        public void OwnList_ReportsWhatItCannotRead()
        {
            var bad = new List<string>();
            var own = AircraftGroups.Parse("F-99, = Attack, F-22 = Spaceships, , F-16 = Attack", bad);
            Assert.Equal(new[] { "F-99", "= Attack", "F-22 = Spaceships" }, bad);
            Assert.Single(own);
            Assert.Empty(AircraftGroups.Parse(null));
        }

        [Fact]
        public void Count_MatchesTheEnum() => Assert.Equal(AircraftGroups.Count, Enum.GetValues(typeof(AircraftGroup)).Length);
    }
}

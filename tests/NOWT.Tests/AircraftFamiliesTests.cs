using System.Collections.Generic;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class AircraftFamiliesTests
    {
        [Theory]
        [InlineData("F-16M", "F-16M King Viper", "F-16")]
        [InlineData("F-16XL", "F-16XL Strike Viper", "F-16")]
        [InlineData("F-15EX", "F-15EX/MTD", "F-15")]
        [InlineData("F-15C", "F-15C Eagle", "F-15")]
        [InlineData("KR-67-X2", "KR-67-X2 Ifrit", "KR-67")]
        [InlineData("KRB-67B", "KRB-67B Ifrit", "KRB-67")] // a bomber: not with the fighters
        [InlineData("E/F-20G", "E/F-20G", "FS-20")]
        [InlineData("FQ-20AN", "FQ-20AN Vortex", "FQ-20")] // a drone
        [InlineData("KC-75T", "KC-75T Mercator", "C-75")]
        [InlineData("B-75", "B-75 Mercator", "B-75")] // a bomber: not with the transports
        [InlineData("BG-280", "BG-280 Bastion", "BG-280")]
        [InlineData("UH-90", "UH-90 Ibis", "UH-90")]
        [InlineData("AH-90", "AH-90 Super Ibis", "UH-90")]
        [InlineData("T/A-30", "T/A-30 Compass", "T/A-30")]
        [InlineData("YAL1", "YAL-1 Airborne Laser", "YAL-1")]
        [InlineData("", "Alkyon AB-4", "AB-4")]
        [InlineData("RAFALE", "Dassault Rafale M", null)]
        [InlineData("???", "???", null)]
        [InlineData(null, null, null)]
        public void Family_GoesByDesignation(string code, string name, string expected) => Assert.Equal(expected, AircraftFamilies.Of(code, name));

        [Fact]
        public void DifferentAircraft_StayApart()
        {
            // the same number with other letters, or the same letters with a longer number
            Assert.NotEqual(AircraftFamilies.Of("FS-3", null), AircraftFamilies.Of("FS-30", null));
            Assert.NotEqual(AircraftFamilies.Of("AH-16N", null), AircraftFamilies.Of("F-16M", null));
            Assert.NotEqual(AircraftFamilies.Of("ADF-01", null), AircraftFamilies.Of("ADA-01B", null));
        }

        [Fact]
        public void OwnList_WinsOverTheRest()
        {
            var bad = new List<string>();
            var own = AircraftFamilies.Parse("Su-35 = Su-33M; F-16XL = None, KC-75 = KR-67, F-99, F-22 = Raptor", bad);
            Assert.Equal(new[] { "F-99", "F-22 = Raptor" }, bad);
            Assert.Equal("SU-33", AircraftFamilies.Of("Su-35S", "Su-35S Flanker-E", own));
            Assert.Equal(AircraftFamilies.Of("Su-33M", null), AircraftFamilies.Of("Su-35S", null, own));
            Assert.Null(AircraftFamilies.Of("F-16XL", null, own));
            Assert.Equal("F-16", AircraftFamilies.Of("F-16M", null, own));
            Assert.Equal("KR-67", AircraftFamilies.Of("KC-75", null, own));
        }

        [Fact]
        public void Lead_IsTheNamesake_ElseTheFirst()
        {
            Assert.Equal(1, AircraftFamilies.Lead("FS-20", new[] { "FS-20A", "FS-20", "FS-20E" }));
            Assert.Equal(0, AircraftFamilies.Lead("F-16", new[] { "F-16M", "F-16XL" }));
        }

        [Theory]
        [InlineData("KR-67U", "KR-67U Ifrit", "Unmanned")]
        [InlineData("F-16XL", "F-16XL Strike Viper", "Strike Viper")]
        [InlineData("C-75", "C-75 Mercator", "Original")]
        [InlineData("E9", "E-9 Blackout", "E-9 Blackout")]
        [InlineData("AH-90", "AH-90 Super Ibis", "Super Ibis")]
        [InlineData("OHIO", "OHIO", "")]
        [InlineData("MR-7", "Skua MR-7", "Skua")]
        [InlineData("67", "KR-67", "KR-67")]
        [InlineData(null, null, "")]
        public void Note_SaysWhatSetsAVariantApart(string code, string name, string expected) => Assert.Equal(expected, AircraftFamilies.Note(code, name));

        [Fact]
        public void RecordedFamily_ComesBeforeTheDesignation_AndAfterThePlayersList()
        {
            Assert.Equal("Flanker", AircraftFamilies.Of("J-16", "J-16 Strike Flanker", recorded: "Flanker"));
            Assert.Equal("J-16", AircraftFamilies.Of("J-16", "J-16 Strike Flanker", recorded: ""));
            Assert.Null(AircraftFamilies.Of("J-16", "J-16 Strike Flanker", AircraftFamilies.Parse("J-16 = none"), "Flanker"));
        }

        [Fact]
        public void OfAll_JoinsARecordedFamilyByDesignation()
        {
            var planes = new (string, string, string)[] { ("Su-33M", "Su-33M Flanker-D", "Flanker"), ("J-16", "J-16", "Flanker"), ("J-16D", "J-16D", null), ("Su-27", "Su-27", null), ("F-16M", "F-16M", null) };
            Assert.Equal(new[] { "Flanker", "Flanker", "Flanker", "SU-27", "F-16" }, AircraftFamilies.OfAll(planes));
            Assert.Equal(new[] { "Flanker", "Flanker", "Flanker", "Flanker", "F-16" }, AircraftFamilies.OfAll(planes, AircraftFamilies.Parse("Su-27 = Su-33")));
        }

        [Theory]
        [InlineData("MQ-53 Mantis", "MQ-53", "MQ-53", "Mantis")]
        [InlineData("MQ-53 Mantis", "RQ-53", "MQ-53 Mantis", "")]
        [InlineData("Flanker", "Su-33M", "Flanker", "")]
        [InlineData("Flanker", null, "Flanker", "")]
        public void Split_LeavesTheCodeInFront(string title, string code, string name, string rest) => Assert.Equal((name, rest), AircraftFamilies.Split(title, code));
    }
}

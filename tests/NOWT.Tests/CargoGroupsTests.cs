using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class CargoGroupsTests
    {
        [Theory]
        [InlineData("LEO_INF_RIFLE_SQUAD", true, "", "Infantry Rifle Squad", "27", "Infantry")] // its type is no name of the game's
        [InlineData("LEO_FIELD_BARRICADE", true, "", "Field Barricade", "27", "Infantry")]
        [InlineData("LEO_FIELD_AA23", true, "", "Deployable 23mm AA Gun", "27", "Air defence")]
        [InlineData("LEO_FIELD_HOWITZER155", true, "", "Deployable 155mm Howitzer", "27", "Artillery")]
        [InlineData("LEO_AMMO_CACHE", true, "", "Field Ammunition Cache", "27", "Supply")]
        [InlineData("MBT1", true, "", "MBT", "MBT", "Armour")]
        [InlineData("HLT-SAM", true, "", "SAM R", "R_SAM", "Air defence")]
        [InlineData("SPAAG1", true, "", "SPAAG", "AAA", "Air defence")]
        [InlineData("RadarTruck", true, "Radar", "TRK", "TRUCK", "Air defence")] // the guide knows best
        [InlineData("Gunmaggedon_C127", true, "Gun emplacement", "C-127", "", "Artillery")]
        [InlineData("Gunmaggedon_R230", true, "Railgun, anti-air", "R-230", "", "Air defence")]
        [InlineData("HLT-AMMO", true, "", "AMMO", "TRUCK", "Supply")]
        [InlineData("Something", true, null, null, null, "Light vehicles")]
        [InlineData("MissilePallet_JASSM", false, "", "PLT", "", "Containers")]
        [InlineData(null, false, null, null, null, "Containers")]
        public void Of(string key, bool vehicle, string guide, string code, string type, string group) =>
            Assert.Equal(group, CargoGroups.Names[CargoGroups.Of(key, vehicle, guide, code, type)]);

        [Fact]
        public void EveryGroupHasItsName() => Assert.Equal(CargoGroups.Containers + 1, CargoGroups.Names.Length);
    }
}

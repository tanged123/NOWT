using System.Linq;
using Xunit;

namespace NOWT.Tests
{
    public class ForceTallyTests
    {
        private static string Rows(params (string name, int count)[] counts) =>
            string.Join(", ", ForceTally.Rows(counts.Select(c => new ForceRow(c.name, c.count))).Select(r => $"{r.Name} {r.Count}"));

        [Fact]
        public void MostNumerousFirstThenByName() =>
            Assert.Equal("Compass 4, Cricket 2, Revoker 2", Rows(("Revoker", 2), ("Compass", 4), ("Cricket", 2)));

        [Fact]
        public void LeavesOutWhatThereIsNoneOf() => Assert.Equal("Medusa 1", Rows(("Medusa", 1), ("Darkreach", 0), ("Ifrit", -1)));

        [Fact]
        public void SameNameIsOneRow() => Assert.Equal("Vortex 5", Rows(("Vortex", 2), (" vortex ", 3)));

        [Fact]
        public void NamelessUnitsAreOther() => Assert.Equal("Other 3", Rows((null, 1), ("", 2)));

        [Fact]
        public void NothingGivesNoRows()
        {
            Assert.Empty(ForceTally.Rows(new ForceRow[0]));
            Assert.Equal(0, ForceTally.Total(new ForceRow[0]));
        }

        [Fact]
        public void TotalAddsTheRows() => Assert.Equal(7, ForceTally.Total(new[] { new ForceRow("a", 3), new ForceRow("b", 4) }));

        [Theory]
        [InlineData("R_SAM", "Radar SAMs")]
        [InlineData("MBT", "Tanks")]
        [InlineData("NEW_TYPE", "NEW TYPE")]
        [InlineData(null, "")]
        public void VehicleNames(string type, string name) => Assert.Equal(name, ForceTally.VehicleName(type));

        [Theory]
        [InlineData("FAC", "Factories")]
        [InlineData("SILO", "SILO")]
        public void BuildingNames(string type, string name) => Assert.Equal(name, ForceTally.BuildingName(type));

        [Theory]
        [InlineData(0, 0)]
        [InlineData(1, 1)]
        [InlineData(4, 2)]
        [InlineData(5, 3)]
        public void LinesInTwoColumns(int count, int lines) => Assert.Equal(lines, ForceTally.Lines(count, 2));

        [Fact]
        public void ReadsDownTheFirstColumn()
        {
            Assert.Equal((0, 0), ForceTally.Slot(0, 5, 2));
            Assert.Equal((0, 2), ForceTally.Slot(2, 5, 2));
            Assert.Equal((1, 0), ForceTally.Slot(3, 5, 2));
            Assert.Equal((1, 1), ForceTally.Slot(4, 5, 2));
            Assert.Equal((0, 0), ForceTally.Slot(0, 1, 2));
        }
    }
}

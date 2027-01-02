using System.Collections.Generic;
using System.Linq;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class UnitFamiliesTests
    {
        [Fact]
        public void Read_TakesTheAnswer_AndNothingElse()
        {
            FamilyPlace at = FamilyPlace.Read(new[] { "Patriot", "AN/MPQ-53", "2", "added later" });
            Assert.Equal(("Patriot", "AN/MPQ-53", 2), (at.name, at.version, at.place));
            Assert.Null(FamilyPlace.Read(null).name);
            Assert.Null(FamilyPlace.Read(new[] { "Patriot", "" }).name);
            Assert.Null(FamilyPlace.Read(new[] { "", "", "0" }).name);
            Assert.Null(FamilyPlace.Read(new[] { "Patriot", "", "first" }).name);
        }

        [Theory]
        [InlineData("", "AFV8 EW", "EW")]
        [InlineData("", "S-75 (AFV8)", "S-75 (AFV8)")]
        [InlineData("", "AFV8", "AFV8")]
        [InlineData("Jammer", "AFV8 EW", "Jammer")]
        [InlineData("", null, "")]
        public void VersionName_IsWhatSetsItApart(string version, string unit, string expected) =>
            Assert.Equal(expected, UnitFamilies.VersionName(new FamilyPlace("AFV8", version, 1), unit));

        [Fact]
        public void Arrange_PutsVersionsTogether_TheLeadFirst()
        {
            var places = new Dictionary<string, FamilyPlace> { ["AFV8 EW"] = new FamilyPlace("AFV8", "", 1), ["AFV8 APC"] = new FamilyPlace("AFV8", "", 0), ["Su-25"] = new FamilyPlace("Su-25", "", 0) };
            List<ListEntry> all = new[] { ("AFV8 EW", 5), ("Abrams", 0), ("AFV8 APC", 1), ("Su-25", 2) }.Select(u => new ListEntry { name = u.Item1, group = u.Item2 }).ToList();
            UnitFamilies.Arrange(all, e => places.TryGetValue(e.name, out FamilyPlace at) ? at : default);

            Assert.Equal(new[] { "AFV8 APC", "AFV8 EW", "Abrams", "Su-25" }, all.Select(e => e.name));
            Assert.Equal(("AFV8", "AFV8", "EW", 1), (all[1].family, all[1].title, all[1].version, all[1].home));
            Assert.Equal(5, all[1].group); // its own stays
            Assert.Null(all[3].family); // none of its relatives are here
            Assert.Equal(-1, all[3].home);
        }
    }
}

using System.Linq;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class CargoBayTests
    {
        private static readonly CargoPiece Jeep = new CargoPiece("jeep", 2.1f, 4.6f, 2f, 5000f), Truck = new CargoPiece("truck", 2.5f, 8.2f, 3f, 20000f),
            Crate = new CargoPiece("crate", 1.2f, 1.2f, 1.2f, 1800f), Tower = new CargoPiece("tower", 1f, 1f, 9f, 100f);

        private static CargoBay C75() => new CargoBay(5f, 18f, 4.4f, 45000f);

        [Fact]
        public void Adding_weighs_the_load_and_stops_at_the_limit()
        {
            CargoBay bay = C75();
            Assert.Equal(CargoFit.Fits, bay.Add(Truck));
            Assert.Equal(CargoFit.Fits, bay.Add(Truck));
            Assert.Equal(40000f, bay.Mass);
            Assert.Equal(CargoFit.TooHeavy, bay.Add(Truck));
            Assert.Equal(2, bay.Load.Count);
        }

        [Fact]
        public void What_never_fits_is_told_apart_from_a_full_bay()
        {
            CargoBay bay = C75();
            Assert.Equal(CargoFit.TooBig, bay.Check(Tower));
            Assert.Equal(6, bay.Fill(Jeep)); // two abreast, three deep
            Assert.Equal(CargoFit.NoRoom, bay.Check(Jeep));
        }

        [Fact]
        public void A_unit_that_needs_it_rearranges_the_load()
        {
            // three wide: 1x1 then 2x4 leaves no 3 x 4 strip until the crate goes behind
            var bay = new CargoBay(3f, 8f, 5f, 1000f);
            var small = new CargoPiece("s", 1f, 4f, 1f, 1f);
            var middle = new CargoPiece("m", 3f, 1f, 1f, 1f);
            var large = new CargoPiece("l", 2f, 7f, 1f, 1f);
            bay.Add(small); bay.Add(middle);
            CargoFit fit = bay.Add(large);
            Assert.Equal(CargoFit.FitsRearranged, fit);
            Assert.Equal(3, bay.Load.Count);
            AssertPlaced(bay);
        }

        [Fact]
        public void Removing_takes_one_and_keeps_the_rest()
        {
            CargoBay bay = C75();
            bay.Add(Truck); bay.Add(Jeep); bay.Add(Jeep); bay.Add(Crate);
            Assert.True(bay.Remove("jeep"));
            Assert.Equal(new[] { "truck", "jeep", "crate" }, bay.Load.Select(u => u.Key));
            Assert.False(bay.Remove("tank"));
            AssertPlaced(bay);
        }

        [Fact]
        public void The_load_stands_in_the_middle_as_in_the_game()
        {
            CargoBay bay = C75();
            bay.Add(Jeep);
            (float x, float y) = bay.Place(0);
            Assert.Equal((5f - 2.1f) / 2f, x, 3);
            Assert.Equal((18f - 4.6f) / 2f, y, 3);
        }

        [Fact]
        public void Taking_over_a_saved_load_leaves_out_what_has_no_room()
        {
            CargoBay bay = C75();
            bay.Take(new[] { Truck, Tower, Truck, Truck, Crate });
            Assert.Equal(new[] { "truck", "truck", "crate" }, bay.Load.Select(u => u.Key));
        }

        [Fact]
        public void Arranging_a_tight_or_empty_bay_changes_nothing()
        {
            CargoBay bay = C75();
            Assert.False(bay.Arrange());
            bay.Fill(Jeep);
            Assert.False(bay.Arrange());
            bay.Clear();
            Assert.Empty(bay.Load);
            Assert.Equal(0f, bay.Mass);
        }

        [Fact]
        public void A_bay_never_holds_more_units_than_the_game_keeps()
        {
            var bay = new CargoBay(100f, 100f, 5f, 1e9f);
            Assert.Equal(CargoBay.MaxUnits, bay.Fill(Crate));
            Assert.Equal(CargoFit.NoRoom, bay.Check(Crate));
        }

        private static void AssertPlaced(CargoBay bay)
        {
            for (int i = 0; i < bay.Load.Count; i++)
            {
                (float x, float y) = bay.Place(i);
                CargoPiece u = bay.Load[i];
                Assert.InRange(x, -0.01f, bay.Width - u.Width + 0.01f);
                Assert.InRange(y, -0.01f, bay.Length - u.Length + 0.01f);
                for (int j = 0; j < i; j++)
                {
                    (float ox, float oy) = bay.Place(j);
                    CargoPiece o = bay.Load[j];
                    Assert.True(x >= ox + o.Width - 0.01f || ox >= x + u.Width - 0.01f || y >= oy + o.Length - 0.01f || oy >= y + u.Length - 0.01f, "overlap");
                }
            }
        }
    }
}

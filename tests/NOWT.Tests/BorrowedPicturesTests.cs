using Xunit;

namespace NOWT.Tests
{
    public class BorrowedPicturesTests
    {
        private static readonly object Trainer = new object(), Ifrit = new object(), Phantom = new object();

        [Fact]
        public void A_copy_that_kept_its_picture_borrows_it_from_the_games_aircraft()
        {
            var pictures = new[] { Trainer, Ifrit, Trainer };
            var modded = new[] { false, false, true };
            Assert.Equal(0, BorrowedPictures.OwnerOf(2, pictures, modded)); // a submarine made from the trainer
            Assert.Equal(-1, BorrowedPictures.OwnerOf(0, pictures, modded)); // which keeps its own
        }

        [Fact]
        public void The_games_aircraft_owns_it_even_when_a_mod_put_its_copy_in_front() =>
            Assert.Equal(1, BorrowedPictures.OwnerOf(0, new[] { Ifrit, Ifrit }, new[] { true, false }));

        [Fact]
        public void Of_two_modded_aircraft_the_first_owns_it()
        {
            var pictures = new[] { Phantom, Phantom };
            var modded = new[] { true, true };
            Assert.Equal(-1, BorrowedPictures.OwnerOf(0, pictures, modded));
            Assert.Equal(0, BorrowedPictures.OwnerOf(1, pictures, modded));
        }

        [Fact]
        public void A_picture_of_its_own_or_none_is_not_borrowed()
        {
            var pictures = new[] { Trainer, Phantom, null, null };
            var modded = new[] { false, true, true, true };
            Assert.Equal(-1, BorrowedPictures.OwnerOf(1, pictures, modded));
            Assert.Equal(-1, BorrowedPictures.OwnerOf(3, pictures, modded));
        }
    }
}

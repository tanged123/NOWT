using System;
using Xunit;

namespace NOWT.Tests
{
    public class EditorTextTests
    {
        private static readonly DateTime Now = new DateTime(2027, 1, 1, 15, 0, 0);

        [Fact]
        public void A_date_says_the_time_only_while_it_is_near()
        {
            Assert.Equal("Today, 14:02", EditorText.Date(new DateTime(2027, 1, 1, 14, 2, 0), Now));
            Assert.Equal("Yesterday, 09:30", EditorText.Date(new DateTime(2026, 12, 31, 9, 30, 0), Now));
            Assert.Equal("Dec 30, 2026", EditorText.Date(new DateTime(2026, 12, 30, 9, 30, 0), Now));
            Assert.Equal("Feb 3", EditorText.Date(new DateTime(2027, 2, 3), new DateTime(2027, 3, 1)));
            Assert.Equal("", EditorText.Date(null, Now));
        }

        [Theory]
        [InlineData("00_AutoSave_Timed", "Autosave")]
        [InlineData("03_AutoSave_OnPlay", "Autosave before playing")]
        [InlineData("01_AutoSave_OnExit", "Autosave on leaving")]
        [InlineData("V5_Backup", "Before the format change")]
        [InlineData("my_AutoSave_Timed", "my_AutoSave_Timed")]
        [InlineData("Before the convoy", "Before the convoy")]
        [InlineData("", "")]
        public void The_games_own_saves_get_a_readable_name(string folder, string shown) => Assert.Equal(shown, EditorText.Save(folder));

        [Theory]
        [InlineData(3, 1, 2)]
        [InlineData(2, 1, 3)]
        [InlineData(2, 2, 2)] // the last one stays on
        public void One_switch_always_stays_on(int flags, int bit, int then) => Assert.Equal(then, EditorText.Toggle(flags, bit));

        [Fact]
        public void A_search_finds_its_words_in_any_order()
        {
            Assert.True(EditorText.Matches("Modpack Fleet Duel", "duel fleet"));
            Assert.False(EditorText.Matches("Modpack Fleet Duel", "duel sub"));
            Assert.True(EditorText.Matches("Anything", " "));
        }

        [Fact]
        public void Missions_without_a_date_come_last()
        {
            Assert.True(EditorText.NewestFirst(Now, "B", null, "A") < 0);
            Assert.True(EditorText.NewestFirst(Now.AddDays(-1), "A", Now, "B") > 0);
            Assert.True(EditorText.NewestFirst(Now, "A", Now, "B") < 0);
        }
    }
}

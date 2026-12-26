using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace NOWT.Tests
{
    public class KillBookTests
    {
        private const int Us = 1, Them = 2;

        private static KillReport Kill(KillSort sort, string killer, string verb, string victim, bool enemyScored = true, long id = 1) => new KillReport
        {
            Sort = sort, Killer = killer, Verb = verb, Victim = victim, KillerId = id,
            KillerTeam = enemyScored ? Them : Us, KillerSide = enemyScored ? FeedSide.Hostile : FeedSide.Friendly,
            VictimTeam = enemyScored ? Us : Them, VictimSide = enemyScored ? FeedSide.Friendly : FeedSide.Hostile
        };

        private static KillReport Intercept(string killer, string munition, bool enemyScored = true, long id = 1) =>
            Kill(KillSort.Munition, killer, "intercepted", munition, enemyScored, id);

        private static string Text(FeedLine l) => string.Join(" ", l.Parts().Select(p => p.Text));
        private static string[] Texts(KillBook b) => b.Lines.Select(Text).ToArray();

        [Fact]
        public void The_screenshots_five_lines_become_two_with_the_aircraft_on_top()
        {
            var b = new KillBook(7);
            b.Add(Kill(KillSort.Aircraft, "Shard Class Corvette", "shot down", "A-19 Brawler"), 0f);
            b.Add(Intercept("AeroSentry SPAAG", "AGM-48", id: 2), 1f);
            b.Add(Intercept("AeroSentry SPAAG", "AGM-48", id: 2), 2f);
            b.Add(Intercept("Shard Class Corvette", "Eyeball Mk.II"), 3f);
            b.Add(Intercept("Shard Class Corvette", "Eyeball Mk.II"), 4f);
            Assert.Equal(new[]
            {
                "SHARD CLASS CORVETTE SHOT DOWN A-19 BRAWLER",
                "2 ENEMY UNITS INTERCEPTED AGM-48 ×2, EYEBALL MK.II ×2"
            }, Texts(b));
            Assert.True(b.Lines[0].Loss);
        }

        [Fact]
        public void A_storm_of_intercepts_never_pushes_a_kill_out()
        {
            var b = new KillBook(7);
            b.Add(Kill(KillSort.Ship, "Shard Class Corvette", "sank", "Hyperion Class Carrier"), 0f);
            for (int i = 0; i < 200; i++) b.Add(Intercept("SAM " + i, "Missile " + i, i % 2 == 0, i), i * 0.05f);
            Assert.Equal(3, b.Lines.Count); // the ship and a count for each side
            Assert.Equal(FeedRank.Major, b.Lines[0].Rank);
        }

        [Fact]
        public void One_unit_shooting_down_several_is_still_named()
        {
            var b = new KillBook(7);
            foreach (string m in new[] { "AGM-48", "AGM-48", "AGM-48", "Bomb", "Rocket", "Shell" }) b.Add(Intercept("Corvette", m), 0f);
            Assert.Equal("CORVETTE INTERCEPTED AGM-48 ×3, BOMB +2 MORE", Texts(b).Single());
        }

        [Fact]
        public void A_running_count_starts_over_after_a_while()
        {
            var b = new KillBook(7);
            for (float t = 0f; t <= KillBook.CountFor + 1f; t += 1f) b.Add(Intercept("Corvette", "AGM-48"), t);
            Assert.Equal("CORVETTE INTERCEPTED AGM-48", Texts(b).Single());
        }

        [Fact]
        public void Your_own_weapon_shot_down_is_told_apart_from_the_count()
        {
            var b = new KillBook(7);
            b.Add(Intercept("Corvette", "AGM-48"), 0f);
            KillReport yours = Intercept("Corvette", "AGM-48");
            yours.YourWeapon = true;
            b.Add(yours, 0f);
            Assert.Equal(new[] { "CORVETTE INTERCEPTED YOUR AGM-48", "CORVETTE INTERCEPTED AGM-48" }, Texts(b));
            Assert.True(b.Lines[0].Yours);
        }

        [Fact]
        public void Your_kills_are_major_whatever_they_are()
        {
            var b = new KillBook(7);
            KillReport k = Kill(KillSort.Vehicle, "Ace [F-15C]", "destroyed", "Truck", enemyScored: false);
            k.YouKiller = true;
            b.Add(k, 0f);
            b.Add(k, 1f);
            Assert.Equal("YOU DESTROYED TRUCK ×2", Texts(b).Single());
            Assert.Equal(FeedRank.Major, b.Lines[0].Rank);
            Assert.False(b.Lines[0].Loss);
        }

        [Fact]
        public void Each_ace_and_each_of_your_deaths_has_its_own_line()
        {
            var b = new KillBook(7);
            KillReport ace = Kill(KillSort.Aircraft, "F-15C", "shot down", "Su-57", enemyScored: false);
            ace.VictimAce = true;
            b.Add(ace, 0f);
            b.Add(ace, 1f);
            KillReport you = Kill(KillSort.Aircraft, "Su-57", "shot down", "Name [F-15C]");
            you.YouVictim = true;
            you.KillerAce = true;
            b.Add(you, 2f);
            Assert.Equal(new[] { "ACE SU-57 SHOT DOWN YOU", "F-15C SHOT DOWN ACE SU-57", "F-15C SHOT DOWN ACE SU-57" }, Texts(b));
        }

        [Fact]
        public void Kills_by_different_units_or_sides_stay_apart()
        {
            var b = new KillBook(7);
            b.Add(Kill(KillSort.Vehicle, "A-19", "destroyed", "Truck"), 0f);
            b.Add(Kill(KillSort.Vehicle, "F-15C", "destroyed", "Truck"), 0f);
            b.Add(Kill(KillSort.Vehicle, "A-19", "destroyed", "Truck", enemyScored: false), 0f);
            Assert.Equal(3, b.Lines.Count);
        }

        [Fact]
        public void Without_a_killer_the_verb_follows_the_name()
        {
            var b = new KillBook(7);
            b.Add(Kill(KillSort.Aircraft, null, "crashed", "A-19 Brawler"), 0f);
            b.Add(Kill(KillSort.Munition, null, "", "AGM-48"), 0f);
            Assert.Equal(new[] { "A-19 BRAWLER CRASHED", "AGM-48 WAS DESTROYED" }, Texts(b));
        }

        [Fact]
        public void A_full_feed_drops_the_oldest_of_the_least_important()
        {
            var b = new KillBook(3);
            b.Add(Kill(KillSort.Aircraft, "A", "shot down", "X"), 0f);
            b.Add(Kill(KillSort.Vehicle, "B", "destroyed", "X"), 1f);
            b.Add(Kill(KillSort.Vehicle, "C", "destroyed", "X"), 2f);
            b.Add(Kill(KillSort.Vehicle, "D", "destroyed", "X"), 3f);
            Assert.Equal(new[] { "A SHOT DOWN X", "D DESTROYED X", "C DESTROYED X" }, Texts(b));
        }

        [Fact]
        public void Important_lines_stay_longer()
        {
            var b = new KillBook(7);
            b.Add(Kill(KillSort.Aircraft, "A", "shot down", "X"), 0f);
            b.Add(Kill(KillSort.Vehicle, "A", "destroyed", "Y"), 0f);
            b.Add(Intercept("A", "Z"), 0f);
            Assert.False(b.Expire(5f));
            Assert.True(b.Expire(7f));
            Assert.Equal(2, b.Lines.Count);
            Assert.True(b.Expire(10f));
            Assert.Equal("A SHOT DOWN X", Texts(b).Single());
            Assert.True(b.Expire(16f));
            Assert.Empty(b.Lines);
        }

        [Fact]
        public void Repeated_messages_fold()
        {
            var b = new KillBook(7);
            for (int i = 0; i < 3; i++) b.Add(new List<FeedPart> { new FeedPart("RADAR", true, FeedSide.Friendly), new FeedPart("WAS REPAIRED") }, i);
            Assert.Equal("RADAR WAS REPAIRED ×3", Texts(b).Single());
        }
    }
}

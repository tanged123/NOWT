using System.Linq;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class VoicePackTests
    {
        private static readonly VoicePack Pack = VoicePack.Parse(new[]
        {
            "# squadron\tspeaker\tfile\tline",
            "#women\tAnya, Irina",
            "Grey Wolves\tWolf 1\tw1.ogg\tGot one. Count the rest.",
            "Grey Wolves\tWolf 2\tw2.ogg\tGot one. Count the rest.",
            "Grey Wolves\t-\ta1.ogg\t{target}, watch the gap.",
            "Leviathan\tRemora*\tr.ogg\tContact gone. (Really?)",
            "*\tm1\tg1.ogg\tToo fast, {target}. My turn.",
            "*\tf2\tg2.ogg\tToo fast, {target}. My turn.",
            "*\t-\tc.ogg\t{squadron} is broken.",
            "too\tfew\tfields",
            "Grey Wolves\t\tno-speaker.ogg\tNobody says this.",
            "",
        });

        private static string[] Files(string squadron, string speaker, string voice, string line) =>
            Pack.For(squadron, speaker, voice, line).Select(l => l.File).ToArray();

        [Fact]
        public void Parse_SkipsCommentsAndBrokenRows() => Assert.Equal(7, Pack.Lines.Count);

        [Fact]
        public void Parse_ReadsWhetherItSoundsLikeARadio()
        {
            Assert.False(Pack.HasRadioEffect);
            Assert.True(VoicePack.Parse(new[] { "#radio", "*\t-\tc.ogg\tLine." }).HasRadioEffect);
        }

        [Theory]
        [InlineData("Wolf 1", "w1.ogg")]
        [InlineData("wolf 2", "w2.ogg")]
        public void For_PicksTheSpeakersOwnVoice(string speaker, string file) =>
            Assert.Equal(new[] { file }, Files("Grey Wolves", speaker, "m1", "Got one. Count the rest."));

        [Fact]
        public void For_NeverBorrowsAnotherPilotsVoice()
        {
            Assert.Empty(Files("Grey Wolves", "Wolf 3", "m1", "Got one. Count the rest."));
            Assert.Empty(Files("Grey Wolves", "Wolf 1", "m1", "Too fast, Eddie. My turn.")); // nor one from the pool
            Assert.Empty(Files("Iron Bats", "Viper", "m2", "Too fast, Eddie. My turn."));
        }

        [Fact]
        public void For_GivesGeneratedPilotsTheirPoolVoice()
        {
            Assert.Equal(new[] { "g1.ogg" }, Files("Iron Bats", "Viper", "m1", "Too fast, Eddie. My turn."));
            Assert.Equal(new[] { "g2.ogg" }, Files("Iron Bats", "Raven", "f2", "too fast, X (1). My turn. "));
        }

        [Fact]
        public void For_LetsControllersSpeakForAnySquadron()
        {
            Assert.Equal(new[] { "a1.ogg" }, Files("Grey Wolves", "AWACS", null, "Eddie, watch the gap."));
            Assert.Equal(new[] { "c.ogg" }, Files("Grey Wolves", "AWACS", null, "Grey Wolves is broken."));
            Assert.Equal(new[] { "c.ogg" }, Files(null, "AWACS", null, "Iron Bats is broken."));
        }

        [Fact]
        public void For_MatchesCallsignsByTheirStart()
        {
            Assert.Equal(new[] { "r.ogg" }, Files("Leviathan", "Remora Three", null, "Contact gone. (Really?)"));
            Assert.Empty(Files("Leviathan", "Siren One", null, "Contact gone. (Really?)"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData(" ")]
        [InlineData("Too fast, Eddie. My turn. Again.")] // the whole line, not its start
        public void For_FindsNothingForOtherLines(string line) => Assert.Empty(Files("Iron Bats", "Viper", "m1", line));

        [Fact]
        public void Has_KnowsHandMadeSquadronsOnly()
        {
            Assert.True(Pack.Has("grey wolves"));
            Assert.False(Pack.Has("Iron Bats"));
            Assert.False(Pack.Has("*"));
        }

        [Fact]
        public void Needed_ControllersFirstWithoutVoicesTheSquadronNeverUses()
        {
            string[] Needed(string squadron, params string[] pilots) => Pack.Needed(squadron, pilots).Select(l => l.File).ToArray();
            Assert.Equal(new[] { "a1.ogg", "c.ogg", "w1.ogg", "w2.ogg" }, Needed("grey wolves", "Viktor Halden", "Anya Sokolova"));
            Assert.Equal(new[] { "c.ogg", "g1.ogg" }, Needed("Iron Bats", "Emil Falk"));
            Assert.Equal(new[] { "c.ogg", "g1.ogg", "g2.ogg" }, Needed("Iron Bats", "Emil Falk", "Irina Haas"));
            Assert.Equal(new[] { "c.ogg" }, Needed(null));
        }

        [Fact]
        public void Cast_GivesTheLeaderA1AndVariesTheRest()
        {
            Assert.Equal(new[] { "m1", "m2", "f2", "m1", "f1" }, Pack.Cast(new[] { "Viktor Halden", "Emil Falk", "Anya Lund", "Hugo Dahl", "Irina Haas" }, 0));
            Assert.Equal(new[] { "m2", "f1" }, Pack.Cast(new[] { null, "ANYA Lund" }, 1));
        }
    }
}

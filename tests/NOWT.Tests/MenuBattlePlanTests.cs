using System;
using System.Collections.Generic;
using System.Linq;
using NOWT;
using Xunit;

namespace NOWT.Tests
{
    public class MenuBattlePlanTests
    {
        private static readonly string[] GameShips = { "FleetCarrier1", "AssaultCarrier1", "Destroyer1", "Frigate1", "Corvette1" };

        private static HashSet<string> Everything()
        {
            var all = new HashSet<string>(GameShips);
            foreach (MenuBattleKind k in MenuBattlePlan.Kinds)
                foreach (MenuFleet f in new[] { k.left, k.right }) { all.UnionWith(f.flagships); all.UnionWith(f.escorts); }
            return all;
        }

        private static RangePicker Picker(int seed = 1) => new RangePicker(new Random(seed));

        [Fact]
        public void Next_WithoutMods_IsTheGamesShips()
        {
            MenuCast c = MenuBattlePlan.Next(new HashSet<string>(GameShips), Picker(), true);
            Assert.Equal(MenuBattlePlan.Vanilla.name, c.name);
            Assert.All(c.left.Concat(c.right), k => Assert.Contains(k, GameShips));
        }

        [Fact]
        public void Next_NothingInstalled_IsNull() => Assert.Null(MenuBattlePlan.Next(new HashSet<string>(), Picker(), true));

        [Fact]
        public void Next_FullSides_FlagshipFirst_NoRepeatBackToBack()
        {
            HashSet<string> all = Everything();
            RangePicker p = Picker();
            string last = null;
            var seen = new HashSet<string>();
            for (int i = 0; i < 100; i++)
            {
                MenuCast c = MenuBattlePlan.Next(all, p, false);
                MenuBattleKind k = MenuBattlePlan.Kinds.Single(x => x.name == c.name);
                Assert.NotEqual(last, c.name);
                Assert.Equal(1 + MenuBattlePlan.LeftEscorts, c.left.Count);
                Assert.Equal(1 + MenuBattlePlan.RightEscorts, c.right.Count);
                Assert.Contains(c.left[0], k.left.flagships);
                Assert.Contains(c.right[0], k.right.flagships);
                seen.Add(last = c.name);
            }
            Assert.Equal(MenuBattlePlan.Kinds.Length, seen.Count);
        }

        [Fact]
        public void Next_OnlyPicksInstalledShips()
        {
            HashSet<string> some = Everything();
            some.RemoveWhere(k => k.EndsWith("_CG") || k == "Missouri_BB");
            RangePicker p = Picker();
            for (int i = 0; i < 100; i++)
            {
                MenuCast c = MenuBattlePlan.Next(some, p, false);
                Assert.All(c.left.Concat(c.right), k => Assert.Contains(k, some));
            }
        }

        [Fact]
        public void Kinds_HaveNothingNuclear() => Assert.DoesNotContain("1509_Battleship1_N", Everything());

        [Fact]
        public void Place_KeepsShipsApart()
        {
            var at = Enumerable.Range(0, 1 + MenuBattlePlan.LeftEscorts).Select(i =>
            {
                MenuBattlePlan.Place(i, out float a, out float o);
                Assert.True(o >= 0f); // never towards the enemy
                return (a, o);
            }).ToList();
            Assert.Equal((0f, 0f), at[0]);
            for (int i = 0; i < at.Count; i++)
                for (int k = 0; k < i; k++)
                    Assert.True(Math.Abs(at[i].a - at[k].a) >= MenuBattlePlan.Spacing);
        }

        [Fact]
        public void DamageShare_GrowsToFull()
        {
            float last = MenuBattlePlan.DamageShare(0f, false);
            Assert.InRange(last, 0.1f, 0.3f);
            for (float t = 10f; t <= MenuBattlePlan.LongestBattle; t += 10f)
            {
                float s = MenuBattlePlan.DamageShare(t, false);
                Assert.True(s >= last);
                last = s;
            }
            Assert.Equal(1f, last);
            Assert.Equal(MenuBattlePlan.DamageShare(0f, false), MenuBattlePlan.DamageShare(400f, true)); // a launching carrier lasts
        }

        [Fact]
        public void DamageShare_NothingBeforeTheFight()
        {
            Assert.Equal(0f, MenuBattlePlan.DamageShare(-0.1f, false));
            Assert.Equal(0f, MenuBattlePlan.DamageShare(-MenuBattlePlan.Calm, true));
        }

        [Fact]
        public void Lines_LeaveRoomForTheLongestShips()
        {
            const float LongestShip = 400f;
            Assert.True(MenuBattlePlan.Spacing >= 1.5f * LongestShip);
            Assert.All(MenuBattlePlan.Gaps, g => Assert.True(g >= 6000f)); // 3 km was much too close
            Assert.Equal(MenuBattlePlan.Gaps.OrderByDescending(g => g), MenuBattlePlan.Gaps); // widest first
        }

        [Fact]
        public void Next_First_OpensOnTheProvenCarrier()
        {
            HashSet<string> all = Everything();
            RangePicker p = Picker();
            for (int i = 0; i < 50; i++) Assert.Equal(MenuBattlePlan.OpeningCarrier, MenuBattlePlan.Next(all, p, true).left[0]);
        }

        [Fact]
        public void Kinds_AllHaveACarrierToWatch() =>
            Assert.All(MenuBattlePlan.Kinds, k => Assert.Contains(MenuBattlePlan.OpeningCarrier, k.left.flagships));

        [Fact]
        public void Shots_TakeOffFirst_ButNotTwiceRunning()
        {
            var p = new MenuShotPicker(new Random(3));
            p.Opening();
            Assert.Equal(MenuShot.Launch, p.Next(true, true, true));
            Assert.NotEqual(MenuShot.Launch, p.Next(true, true, true));
            Assert.Equal(MenuShot.Launch, p.Next(true, true, true));
        }

        [Theory]
        [InlineData(10f, 0, 2, false)] // still assembling
        [InlineData(60f, 1, 2, false)]
        [InlineData(60f, 0, 2, true)]
        [InlineData(60f, 3, 0, true)]
        [InlineData(480f, 3, 2, true)]
        public void Over(float age, int left, int right, bool over) => Assert.Equal(over, MenuBattlePlan.Over(age, left, right));

        [Fact]
        public void MostInTheAir_GivesWayWhenFramesAreSlow()
        {
            (int fighters, int missiles) quick = MenuBattlePlan.MostInTheAir(1f / 140f), slow = MenuBattlePlan.MostInTheAir(1f / 30f);
            Assert.True(slow.fighters < quick.fighters && slow.missiles < quick.missiles);
            Assert.Equal(quick, MenuBattlePlan.MostInTheAir(0.0171f)); // a 60 Hz screen, as logged: as quick as it can be
            Assert.True(slow.fighters >= 1 && slow.missiles >= 1); // still a battle, with a jet to see
        }

        [Fact]
        public void TiltDown_LiftsTheSubjectIntoTheFreeBand()
        {
            Assert.Equal(0f, MenuBattlePlan.TiltDown(40f, 100f, 100f), 3);
            // bars of 104 and 288: the free band's middle is 92 units above the screen's, of 540
            double tilt = MenuBattlePlan.TiltDown(40f, 104f, 288f) * Math.PI / 180.0;
            Assert.Equal(92.0, Math.Tan(tilt) / Math.Tan(20.0 * Math.PI / 180.0) * 540.0, 1);
        }

        [Fact]
        public void LaunchPush_StopsAtTakeoffSpeedOnTheDeck()
        {
            Assert.Equal((12f, 0f), MenuBattlePlan.LaunchPush(20f, 70f, 0f, true));
            Assert.Equal((0f, 0f), MenuBattlePlan.LaunchPush(71f, 70f, 0f, true));
            Assert.Equal((12f, 0f), MenuBattlePlan.LaunchPush(40f, 0f, 0f, true)); // no number in the mod
            Assert.Equal((0f, 0f), MenuBattlePlan.LaunchPush(101f, 900f, 0f, true)); // a silly one
        }

        [Theory]
        [InlineData(45f)]
        [InlineData(60f)]
        public void LaunchPush_KeepsAJetWithoutAnyLiftOutOfTheSea(float leavesAt)
        {
            // falls like a stone, from a deck 18 m up, until it is fast enough to fly
            float speed = leavesAt, climb = 0f, height = 18f, lowest = height, t = 0f;
            for (; t < 20f; t += 0.02f)
            {
                (float ahead, float up) = MenuBattlePlan.LaunchPush(speed, 70f, climb, false);
                if (ahead <= 0f) break;
                speed += ahead * 0.02f;
                climb += (up - 9.81f) * 0.02f;
                height += climb * 0.02f;
                lowest = Math.Min(lowest, height);
            }
            Assert.True(t < 5f, $"{t} s");
            Assert.True(lowest > 10f, $"{lowest} m");
        }

        [Theory]
        [InlineData(0f, 0.5f)]
        [InlineData(0.2f, 0.5f)]
        [InlineData(0.4f, 0.65f)]
        [InlineData(0.9f, 1f)]
        public void DeckFuel_IsWellAboveWhereThePilotGoesHome(float lowFuel, float fuel)
        {
            Assert.Equal(fuel, MenuBattlePlan.DeckFuel(lowFuel), 3);
        }

        [Fact]
        public void LaunchPush_HoldsUpAFastJetToo()
        {
            Assert.Equal((0f, 14f), MenuBattlePlan.LaunchPush(150f, 70f, -3f, false)); // diving
            Assert.Equal((0f, 0f), MenuBattlePlan.LaunchPush(150f, 70f, 9f, false)); // climbing by itself
        }

        /// <summary>Off the ramp nose up, but turning down with the elevator hard over for the first second.</summary>
        [Theory]
        [InlineData(0.016f)]
        [InlineData(0.05f)]
        public void NoseHelp_StopsADiveOffTheRamp(float frame)
        {
            float nose = 12f, rate = -0.3f, lowest = nose;
            for (float t = 0f; t < 4f; t += frame)
            {
                if (t < 1f) rate -= 1.5f * frame;
                rate += MenuBattlePlan.NoseHelp(nose, rate, frame);
                nose += rate * 57.3f * frame;
                lowest = Math.Min(lowest, nose);
            }
            Assert.True(lowest > 0f, $"{lowest} degrees");
            Assert.InRange(nose, 6f, 10f);
        }

        [Fact]
        public void NoseHelp_LeavesAClimbingJetAlone()
        {
            Assert.Equal(0f, MenuBattlePlan.NoseHelp(15f, 0f, 0.02f));
            Assert.Equal(0f, MenuBattlePlan.NoseHelp(4f, 0.5f, 0.02f)); // already coming up
        }

        [Theory]
        [InlineData(true, 18f, 1f, false)] // just past the bow, as low as the deck
        [InlineData(true, 1f, 4f, true)] // in the water
        [InlineData(false, 9f, 4f, true)] // broke up on the way down
        [InlineData(false, 400f, 12f, false)] // shot down once it had climbed
        [InlineData(false, 9f, 60f, false)] // long after the launch: low flying, not the launch
        public void FellIn_OnlyCountsJetsThatNeverClimbed(bool up, float overSea, float since, bool fell)
        {
            Assert.Equal(fell, MenuBattlePlan.FellIn(up, overSea, since));
        }

        [Fact]
        public void Shots_NeverRepeat_AndOnlyShowWhatIsThere()
        {
            var p = new MenuShotPicker(new Random(3));
            MenuShot last = p.Opening();
            Assert.Equal(MenuShot.Orbit, last);
            var seen = new HashSet<MenuShot>();
            for (int i = 0; i < 300; i++)
            {
                bool planes = i % 3 != 0, missiles = i % 2 == 0;
                MenuShot s = p.Next(planes, missiles, false);
                Assert.NotEqual(last, s);
                if (s == MenuShot.Chase || s == MenuShot.Buzz) Assert.True(planes);
                if (s == MenuShot.Missile) Assert.True(missiles);
                Assert.True(p.Length(s) > 5f);
                seen.Add(last = s);
            }
            Assert.Equal(6, seen.Count);
        }
    }
}

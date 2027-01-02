using Xunit;
using Step = NOWT.MenuWorldLoad.Step;

namespace NOWT.Tests
{
    public class MenuWorldLoadTests
    {
        [Fact]
        public void ANormalStart_WaitsOnTheMenu_ThenIsUpWhileTheMapStillLoads()
        {
            Assert.Equal(Step.Wait, MenuWorldLoad.Next(inMainMenu: true, worldThere: false, loading: true, waited: 20f));
            Assert.Equal(Step.Up, MenuWorldLoad.Next(inMainMenu: false, worldThere: true, loading: true, waited: 21f));
            Assert.Equal(Step.Up, MenuWorldLoad.Next(inMainMenu: false, worldThere: true, loading: false, waited: 25f));
        }

        /// <summary>Dec 27: the missions menu opened during the load, and the loading screen stayed for ever.</summary>
        [Fact]
        public void AnotherSceneDuringTheLoad_IsLeftOnlyOnceTheLoadHasEnded()
        {
            Assert.Equal(Step.Wait, MenuWorldLoad.Next(inMainMenu: false, worldThere: false, loading: true, waited: 8f));
            Assert.Equal(Step.TakenOver, MenuWorldLoad.Next(inMainMenu: false, worldThere: false, loading: false, waited: 12f));
        }

        /// <summary>Dec 31: a slow frame between two steps of Blueprinter let the world start, and a hundred units were missing.</summary>
        [Theory]
        [InlineData("NotStarted")]
        [InlineData("LoadingBundles")]
        [InlineData("ApplyingPatches")]
        [InlineData("ApplyingOps")]
        public void WhileBlueprinterLoads_NoWorldStarts(string state) =>
            Assert.Equal(MenuWorldLoad.Mods.Loading, MenuWorldLoad.ModsFrom(state));

        [Theory]
        [InlineData("Ready", MenuWorldLoad.Mods.Done)]
        [InlineData("Failed", MenuWorldLoad.Mods.Failed)]
        [InlineData("a state of a later version", MenuWorldLoad.Mods.Done)]
        [InlineData(null, MenuWorldLoad.Mods.Done)]
        internal void AfterThat_ItMayStart_AndAFailureIsTold(string state, MenuWorldLoad.Mods expected) =>
            Assert.Equal(expected, MenuWorldLoad.ModsFrom(state));

        /// <summary>
        /// Jan 1: after an 88 minute match the world started while the game was still cleaning up behind the main menu.
        /// That load's end looked like the end of the world's own, and the battle was given up in the middle of it.
        /// </summary>
        [Fact]
        public void TheWorldStarts_OnlyOnceTheMainMenusOwnLoadHasEnded()
        {
            Assert.False(MenuWorldLoad.MayStart(loading: true, onMenu: 5f));
            Assert.False(MenuWorldLoad.MayStart(loading: false, onMenu: 0.5f));
            Assert.True(MenuWorldLoad.MayStart(loading: false, onMenu: 5f));
        }

        [Fact]
        public void AHostThatNeverStarts_IsGivenUpAfterAWhile()
        {
            Assert.Equal(Step.Wait, MenuWorldLoad.Next(inMainMenu: true, worldThere: false, loading: false, waited: 1f));
            Assert.Equal(Step.NotStarted, MenuWorldLoad.Next(inMainMenu: true, worldThere: false, loading: false, waited: MenuWorldLoad.ForHost + 0.1f));
        }
    }
}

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

        [Fact]
        public void AHostThatNeverStarts_IsGivenUpAfterAWhile()
        {
            Assert.Equal(Step.Wait, MenuWorldLoad.Next(inMainMenu: true, worldThere: false, loading: false, waited: 1f));
            Assert.Equal(Step.NotStarted, MenuWorldLoad.Next(inMainMenu: true, worldThere: false, loading: false, waited: MenuWorldLoad.ForHost + 0.1f));
        }
    }
}

using NOWT;
using Xunit;

public class OverlayRulesTests
{
    [Theory]
    [InlineData("UnityEngine.GUI", "Button", true)]
    [InlineData("UnityEngine.GUI", "Window", true)]
    [InlineData("UnityEngine.GUILayout", "BeginScrollView", true)]
    [InlineData("UnityEngine.GUI", "Label", false)]
    [InlineData("UnityEngine.GUI", "DrawTexture", false)]
    [InlineData("Some.Mod.Panel", "Button", false)] // a mod's own method: its body is judged instead
    public void Controls_are_the_calls_that_take_input(string type, string method, bool control) =>
        Assert.Equal(control, OverlayRules.IsControl(type, method));

    [Fact]
    public void A_mods_captions_are_put_away() =>
        Assert.True(OverlayRules.HidesCanvas(flat: true, ours: false, games: false, clickable: false, order: 120));

    [Theory]
    [InlineData(false, false, false, false, 120)] // a screen in the cockpit
    [InlineData(true, true, false, false, 100)]   // NOWT's
    [InlineData(true, false, true, false, 1)]     // the game's
    [InlineData(true, false, false, true, 200)]   // a window with buttons
    [InlineData(true, false, false, false, 31000)] // a loading curtain
    public void Everything_else_stays(bool flat, bool ours, bool games, bool clickable, int order) =>
        Assert.False(OverlayRules.HidesCanvas(flat, ours, games, clickable, order));
}

using Monopoly.Tui;
using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Input;
using Terminal.Gui.Views;

namespace Monopoly.Tui.Tests;

public class ActionBarViewTests
{
    private static string RenderBar(ActionBarView bar)
    {
        using var app = Application.Create().Init(DriverRegistry.Names.ANSI);
        var win = new Window { Width = 130, Height = 10 };
        win.Add(bar);
        app.Begin(win);
        app.Driver!.SetScreenSize(130, 10);
        app.LayoutAndDraw(true);
        return app.Driver.ToString();
    }

    [Fact]
    public void GetPitBounds_UsesSymmetricPadding()
    {
        var (pitStart, pitEnd) = ActionBarView.GetPitBounds(40);
        Assert.Equal(40, pitStart);
        Assert.Equal(111, pitEnd);
    }

    [Fact]
    public void Show_RendersBadgeOptionsHalfPipeAndShim()
    {
        var bar = new ActionBarView();
        bar.Show(
            " Your Turn ",
            [(KeyCode.T, "T", "Trade", () => { }), (KeyCode.Enter, "Enter", "End Turn", () => { })],
            onQuit: () => { });

        var screen = RenderBar(bar);

        Assert.Contains("Your Turn", screen);
        Assert.Contains("[T]", screen);
        Assert.Contains("Trade", screen);
        Assert.Contains("[Enter]", screen);
        Assert.Contains("End Turn", screen);
        Assert.Contains("◣", screen);
        Assert.Contains("◢", screen);
        Assert.Contains("▔", screen);
        Assert.Contains("[Q]", screen);
        Assert.Contains("Quit", screen);
    }

    [Fact]
    public void HandleKey_InvokesMatchingOptionHandler()
    {
        var bar = new ActionBarView();
        var called = false;
        bar.Show(" Your Turn ", [(KeyCode.T, "T", "Trade", () => called = true)], onQuit: null);

        var handled = bar.HandleKey(new Key(KeyCode.T));

        Assert.True(handled);
        Assert.True(called);
    }

    [Fact]
    public void HandleKey_InvokesOnQuitForQ()
    {
        var bar = new ActionBarView();
        var quit = false;
        bar.Show(" Welcome! ", [], onQuit: () => quit = true);

        var handled = bar.HandleKey(new Key(KeyCode.Q));

        Assert.True(handled);
        Assert.True(quit);
    }

    [Fact]
    public void HandleKey_ReturnsFalseForUnknownKey()
    {
        var bar = new ActionBarView();
        bar.Show(" Welcome! ", [], onQuit: () => { });

        Assert.False(bar.HandleKey(new Key(KeyCode.Z)));
    }

    [Fact]
    public void RefreshTheme_ReRendersActiveContent()
    {
        var bar = new ActionBarView();
        bar.Show(" Game Over ", [], onQuit: () => { });
        MonopolyTheme.SetCurrent("Classic Mint");
        try
        {
            bar.RefreshTheme();
            var screen = RenderBar(bar);
            Assert.Contains("Game Over", screen);
            Assert.Contains("[Q]", screen);
        }
        finally
        {
            MonopolyTheme.SetCurrent("Classic Sage");
        }
    }

    [Fact]
    public void StopAnimation_IsSafeWhenIdle()
    {
        var bar = new ActionBarView();
        var ex = Record.Exception(() => bar.StopAnimation());
        Assert.Null(ex);
    }
}

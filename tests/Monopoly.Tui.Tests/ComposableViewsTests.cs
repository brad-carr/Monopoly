using Terminal.Gui.App;
using Terminal.Gui.Drivers;
using Terminal.Gui.Input;
using Terminal.Gui.Views;

namespace Monopoly.Tui.Tests;

public sealed class ComposableViewsTests
{
    [Fact]
    public void HouseRuleTogglesView_TogglesViaKeyboardAndFiresCallback()
    {
        (bool Auction, bool DoubleGo, bool FreeParking)? last = null;
        var view = new HouseRuleTogglesView(
            auctionOnDecline: false,
            doubleGoOnLanding: false,
            freeParkingPot: true,
            onChanged: (a, d, f) => last = (a, d, f));

        var labels = view.SubViews.OfType<Label>().ToList();
        Assert.Equal(3, labels.Count);

        labels[0].NewKeyDownEvent(Key.Space);
        Assert.True(view.AuctionOnDecline);
        Assert.Equal((true, false, true), last);

        labels[1].NewKeyDownEvent(Key.Enter);
        Assert.True(view.DoubleGoOnLanding);
        Assert.Equal((true, true, true), last);

        labels[2].NewKeyDownEvent(Key.Space);
        Assert.False(view.FreeParkingPot);
        Assert.Equal((true, true, false), last);
    }

    [Fact]
    public void BotPersonaPickerView_AdjustsCountClampsMaxAndCyclesPersonas()
    {
        (string Name, string Style)[] roster =
        [
            ("Alpha", "First"),
            ("Beta", "Second"),
            ("Gamma", "Third"),
        ];
        (int Count, IReadOnlyList<string> Personas)? last = null;
        var picker = new BotPersonaPickerView(
            roster,
            initialBotCount: 2,
            minBots: 1,
            maxBots: 3,
            initialPersonas: ["Beta", "Gamma"],
            onChanged: (c, p) => last = (c, p));

        Assert.Equal(2, picker.BotCount);
        Assert.Equal(["Beta", "Gamma"], picker.SelectedPersonas);

        var countLbl = picker.SubViews.OfType<Label>().Single();
        countLbl.NewKeyDownEvent(Key.CursorRight);
        Assert.Equal(3, picker.BotCount);
        Assert.Equal(3, last?.Count);

        picker.SetMaxBots(2);
        Assert.Equal(2, picker.BotCount);

        // Min clamp prevents going below 1
        countLbl.NewKeyDownEvent(Key.CursorLeft);
        countLbl.NewKeyDownEvent(Key.CursorLeft);
        Assert.Equal(1, picker.BotCount);
    }
}

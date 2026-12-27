using Monopoly.ConsoleApp;
using Monopoly.Core.Data;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public class HumanConsolePersonaTests
{
    [Fact]
    public void IncomingTradeClearLines_MatchesRenderedLinesForAcceptRejectPrompt()
    {
        // Offer header (2) + offer line (1) + request line (1)
        // + turn header (2) + 2 options (2) + Choose prompt (1) + rejection line (1) = 10
        Assert.Equal(10, HumanConsolePersona.IncomingTradeClearLines(optionCount: 2));
    }

    [Fact]
    public void IsTradeable_ReturnsFalseWhenAnotherPropertyInColorGroupHasHouse()
    {
        var board = UkEditionLoader.LoadBoard();
        var owner = AccountId.New();
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .ToDictionary(t => t.Position, t => new PropertySnapshot(t.Position, owner, Houses: 0, IsMortgaged: false));

        var player = new AccountSnapshot(owner, "Charlie", "Dog", 500, 0, false, 0, 0, false, [21, 23, 24]);

        // Unimproved Red group: Fleet Street (23) is tradeable
        var unimprovedView = new GameView(1, owner, board.Tiles, [player], props.Values.ToList(), 32, 12);
        Assert.True(HumanConsolePersona.IsTradeable(unimprovedView, 23));

        // House on Strand (21): Fleet Street (23) is no longer tradeable
        props[21] = props[21] with { Houses = 1 };
        var improvedView = new GameView(1, owner, board.Tiles, [player], props.Values.ToList(), 31, 12);
        Assert.False(HumanConsolePersona.IsTradeable(improvedView, 23));
    }

    [Fact]
    public void FormatTradeFlow_DisplaysNetCashAndCenteredAssets()
    {
        var lines = HumanConsolePersona.FormatTradeFlow(
            "Brad",
            "Diana",
            offeredCash: 250,
            requestedCash: 50,
            offeredProps: ["Old Kent Road"],
            requestedProps: ["Regent Street"]);

        Assert.Equal(3, lines.Count);
        Assert.Equal($"  Brad  {Ansi.BrightRed}──►      £200       ──►{Ansi.Reset}  Diana", lines[0]);
        Assert.Equal($"  Brad  {Ansi.BrightRed}──►  Old Kent Road  ──►{Ansi.Reset}  Diana", lines[1]);
        Assert.Equal($"  Brad  {Ansi.BrightGreen}◄──  Regent Street  ◄──{Ansi.Reset}  Diana", lines[2]);
    }
}

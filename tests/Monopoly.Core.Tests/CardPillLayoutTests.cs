using System.Text.RegularExpressions;
using Monopoly.ConsoleApp;
using Monopoly.Core.Data;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public class CardPillLayoutTests
{
    private static string StripAnsi(string s) => Regex.Replace(s, @"\x1b\[[0-9;]*m", "");

    [Fact]
    public void GetPillLayout_MapsExtraCardLines()
    {
        Assert.Equal(BoardConsoleRenderer.PillLayout.Compact, BoardConsoleRenderer.GetPillLayout(0));
        Assert.Equal(BoardConsoleRenderer.PillLayout.BottomRow, BoardConsoleRenderer.GetPillLayout(1));
        Assert.Equal(BoardConsoleRenderer.PillLayout.PerimeterL, BoardConsoleRenderer.GetPillLayout(2));
    }

    [Fact]
    public void CompactMode_WithIconAnd5Visitors_KeepsOneSpaceAroundIcon()
    {
        var view = BuildView(position: 5, visitorCount: 5, ownerIndex: 0);
        var row2 = StripAnsi(BoardConsoleRenderer.FormatOwnerCell(5, view, extraCardLines: 0));

        // 3 left + space + icon(2) + space + 2 overflow + owner
        Assert.Equal("❶❷❸ 🚆 ❹❺①", row2);
    }

    [Fact]
    public void CompactMode_WithoutIconAnd5Visitors_RendersInline()
    {
        var view = BuildView(position: 1, visitorCount: 5, ownerIndex: 0);
        var row2 = StripAnsi(BoardConsoleRenderer.FormatOwnerCell(1, view, extraCardLines: 0));

        Assert.Equal("❶❷❸❹❺   ① ", row2);
    }

    [Fact]
    public void BottomRowMode_ExactRender()
    {
        var view = BuildView(position: 5, visitorCount: 2, ownerIndex: 0);
        var bottom = StripAnsi(BoardConsoleRenderer.FormatBottomCell(5, view, extraCardLines: 1));

        Assert.Equal("❶ ❷     ① ", bottom);
    }

    [Fact]
    public void PerimeterLMode_BottomRowExactRender()
    {
        var view = BuildView(position: 5, visitorCount: 3, ownerIndex: 0);
        var bottom = StripAnsi(BoardConsoleRenderer.FormatBottomCell(5, view, extraCardLines: 2));

        // 3 visitors => row3 has ❶, bottom has ❷ ❸ and owner ①
        Assert.Equal("❷ ❸     ① ", bottom);
    }

    [Fact]
    public void FormatDice_Compact_RendersSideBySide()
    {
        var lines = BoardConsoleRenderer.FormatDice(3, 2, isDouble: false, "Brad", BoardConsoleRenderer.PillLayout.Compact);

        Assert.Equal(6, lines.Count);
        Assert.Equal("Brad rolled 5", lines[0]);
        Assert.Equal("╭───────╮  ╭───────╮", lines[1]);
        Assert.Equal("╰───────╯  ╰───────╯", lines[5]);
    }

    [Fact]
    public void FormatDice_Stacked_RendersVertically()
    {
        var lines = BoardConsoleRenderer.FormatDice(3, 2, isDouble: true, "Brad", BoardConsoleRenderer.PillLayout.PerimeterL);

        Assert.Equal(15, lines.Count);
        Assert.Equal("Brad", lines[0]);
        Assert.Equal("Rolled", lines[1]);
        Assert.Equal("5!", lines[2]);
        Assert.Equal("╰───────╯", lines[14]);
    }

    [Fact]
    public void CompactMode_With5VisitorsAnd4Houses_SpacesOwnerFromHouses()
    {
        var view = BuildView(position: 1, visitorCount: 5, ownerIndex: 1, houses: 4);
        var row2 = StripAnsi(BoardConsoleRenderer.FormatOwnerCell(1, view, extraCardLines: 0));

        // 5 visitors + space + owner + space + ⌂4 = 10
        Assert.Equal("❶❷❸❹❺ ② ⌂4", row2);
    }

    [Fact]
    public void CompactMode_MortgagedStation_SpacesOwnerFromM()
    {
        var view = BuildView(position: 5, visitorCount: 2, ownerIndex: 1, houses: 0, isMortgaged: true);
        var row2 = StripAnsi(BoardConsoleRenderer.FormatOwnerCell(5, view, extraCardLines: 0));

        Assert.Equal("❶ ❷ 🚆 ② M", row2);
    }

    [Fact]
    public void CompactMode_FreeParkingWith5Visitors_FitsSignAndAllPills()
    {
        var view = BuildView(position: 20, visitorCount: 5, ownerIndex: 0);
        var row2 = StripAnsi(BoardConsoleRenderer.FormatOwnerCell(20, view, extraCardLines: 0));

        Assert.Equal("❶❷❸ ▐P▌ ❹❺", row2);
    }

    private static GameView BuildView(int position, int visitorCount, int ownerIndex, int houses = 0, bool isMortgaged = false)
    {
        var board = UkEditionLoader.LoadBoard();
        var players = Enumerable.Range(0, visitorCount)
            .Select(i => new AccountSnapshot(AccountId.New(), $"P{i + 1}", "Hat", 500, position, false, 0, 0, false, i == ownerIndex ? [position] : []))
            .ToList();

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .ToDictionary(t => t.Position, t => new PropertySnapshot(t.Position, t.Position == position ? players[ownerIndex].Id : null, Houses: t.Position == position ? houses : 0, IsMortgaged: t.Position == position && isMortgaged));

        return new GameView(1, players[0].Id, board.Tiles, players, props.Values.ToList(), 32, 12);
    }
}

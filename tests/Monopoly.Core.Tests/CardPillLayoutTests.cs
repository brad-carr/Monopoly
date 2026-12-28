using Monopoly.ConsoleApp;
using Monopoly.Core.Data;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public class CardPillLayoutTests
{
    [Fact]
    public void GetPillLayout_MapsExtraCardLines()
    {
        Assert.Equal(BoardConsoleRenderer.PillLayout.Compact, BoardConsoleRenderer.GetPillLayout(0));
        Assert.Equal(BoardConsoleRenderer.PillLayout.BottomRow, BoardConsoleRenderer.GetPillLayout(1));
        Assert.Equal(BoardConsoleRenderer.PillLayout.PerimeterL, BoardConsoleRenderer.GetPillLayout(2));
    }

    [Fact]
    public void CompactMode_RendersVisitorAndOwnerOnRow2()
    {
        var view = BuildStationView(visitorCount: 2, ownerIndex: 0);
        var row2 = BoardConsoleRenderer.FormatOwnerCell(5, view, extraCardLines: 0);

        Assert.Contains("❶", row2);
        Assert.Contains("❷", row2);
        Assert.Contains("①", row2);
    }

    [Fact]
    public void BottomRowMode_RendersVisitorsAndOwnerOnBottomRow()
    {
        var view = BuildStationView(visitorCount: 2, ownerIndex: 0);
        var bottom = BoardConsoleRenderer.FormatBottomCell(5, view, extraCardLines: 1);

        Assert.Contains("❶", bottom);
        Assert.Contains("❷", bottom);
        Assert.Contains("①", bottom);
    }

    private static GameView BuildStationView(int visitorCount, int ownerIndex)
    {
        var board = UkEditionLoader.LoadBoard();
        var players = Enumerable.Range(0, visitorCount)
            .Select(i => new AccountSnapshot(AccountId.New(), $"P{i + 1}", "Hat", 500, 5, false, 0, 0, false, i == ownerIndex ? [5] : []))
            .ToList();

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .ToDictionary(t => t.Position, t => new PropertySnapshot(t.Position, t.Position == 5 ? players[ownerIndex].Id : null, Houses: 0, IsMortgaged: false));

        return new GameView(1, players[0].Id, board.Tiles, players, props.Values.ToList(), 32, 12);
    }
}

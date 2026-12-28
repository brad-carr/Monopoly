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

        Assert.Equal("❶❷❸❹❺    ①", row2);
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

    private static GameView BuildView(int position, int visitorCount, int ownerIndex)
    {
        var board = UkEditionLoader.LoadBoard();
        var players = Enumerable.Range(0, visitorCount)
            .Select(i => new AccountSnapshot(AccountId.New(), $"P{i + 1}", "Hat", 500, position, false, 0, 0, false, i == ownerIndex ? [position] : []))
            .ToList();

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .ToDictionary(t => t.Position, t => new PropertySnapshot(t.Position, t.Position == position ? players[ownerIndex].Id : null, Houses: 0, IsMortgaged: false));

        return new GameView(1, players[0].Id, board.Tiles, players, props.Values.ToList(), 32, 12);
    }
}

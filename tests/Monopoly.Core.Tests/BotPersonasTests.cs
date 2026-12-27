using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Model;
using Monopoly.Core.Players;

namespace Monopoly.Core.Tests;

public class BotPersonasTests
{
    [Fact]
    public async Task AlwaysBuyBot_RejectsLopsidedTrade()
    {
        var bot = new AlwaysBuyBot("Charlie", "Dog");
        var view = BuildTradeView();
        var accept = new GameAction.AcceptTrade(view.Players[0].Id, OfferedCash: 10, RequestedCash: 0, OfferedPositions: [], RequestedPositions: [11]);
        var reject = new GameAction.RejectTrade(view.Players[0].Id, OfferedCash: 10, RequestedCash: 0, OfferedPositions: [], RequestedPositions: [11]);

        var action = await bot.ChooseActionAsync(view, [accept, reject]);

        Assert.IsType<GameAction.RejectTrade>(action);
    }

    [Fact]
    public async Task CautiousBot_RejectsLopsidedTrade()
    {
        var bot = new CautiousBot("Charlie", "Dog", minCashReserve: 300);
        var view = BuildTradeView();
        var accept = new GameAction.AcceptTrade(view.Players[0].Id, OfferedCash: 10, RequestedCash: 0, OfferedPositions: [], RequestedPositions: [11]);
        var reject = new GameAction.RejectTrade(view.Players[0].Id, OfferedCash: 10, RequestedCash: 0, OfferedPositions: [], RequestedPositions: [11]);

        var action = await bot.ChooseActionAsync(view, [accept, reject]);

        Assert.IsType<GameAction.RejectTrade>(action);
    }

    private static GameView BuildTradeView()
    {
        var board = UkEditionLoader.LoadBoard();
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .ToDictionary(t => t.Position, t => new PropertySnapshot(t.Position, OwnerId: null, Houses: 0, IsMortgaged: false));

        var p1 = new AccountSnapshot(AccountId.New(), "Brad", "Battleship", 1500, 0, false, 0, 0, false, []);
        var p2 = new AccountSnapshot(AccountId.New(), "Charlie", "Dog", 1500, 0, false, 0, 0, false, [11]);
        props[11] = props[11] with { OwnerId = p2.Id };

        return new GameView(1, p2.Id, board.Tiles, [p1, p2], props.Values.ToList(), 32, 12);
    }
}

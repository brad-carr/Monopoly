using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public class GameLedgerTests
{
    private static GameView CreateState(int aliceCash, int bobCash, params (int Position, PlayerId Owner, int Houses, bool Mortgaged)[] owned)
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = PlayerId.New();
        var bobId = PlayerId.New();

        var aliceOwned = owned.Where(o => o.Owner == aliceId).Select(o => o.Position).ToArray();
        var bobOwned = owned.Where(o => o.Owner == bobId).Select(o => o.Position).ToArray();

        var alice = new PlayerSnapshot(aliceId, "Alice", "Hat", aliceCash, 1, false, 0, 0, false, aliceOwned);
        var bob = new PlayerSnapshot(bobId, "Bob", "Car", bobCash, 3, false, 0, 0, false, bobOwned);

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t =>
            {
                var match = owned.FirstOrDefault(o => o.Position == t.Position);
                return match.Position == t.Position && match.Owner.Value != Guid.Empty
                    ? new PropertySnapshot(t.Position, match.Owner, match.Houses, match.Mortgaged)
                    : new PropertySnapshot(t.Position, null, 0, false);
            })
            .ToArray();

        return new GameView(1, aliceId, board.Tiles, [alice, bob], props, 32, 12);
    }

    [Fact]
    public void TryApply_TransferCash_WhenInsufficient_ReturnsShortfallAndLeavesStateUnchanged()
    {
        var state = CreateState(aliceCash: 20, bobCash: 100);
        var alice = state.Players[0];
        var bob = state.Players[1];

        var result = GameLedger.TryApply(state, new LedgerCommand.TransferCash(alice.Id, bob.Id, 50));

        Assert.False(result.Succeeded);
        Assert.Equal(30, result.Shortfall);
        Assert.Same(state, result.State);
        Assert.Empty(result.Events);
        Assert.Equal(20, result.State.GetPlayer(alice.Id).Cash);
    }

    [Fact]
    public void TryApply_MortgageRaisesFunds_ThenRetryTransferSucceeds()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = PlayerId.New();
        var bobId = PlayerId.New();

        var alice = new PlayerSnapshot(aliceId, "Alice", "Hat", 20, 1, false, 0, 0, false, [1]);
        var bob = new PlayerSnapshot(bobId, "Bob", "Car", 100, 3, false, 0, 0, false, []);
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(t.Position, t.Position == 1 ? aliceId : null, 0, false))
            .ToArray();

        var state = new GameView(1, aliceId, board.Tiles, [alice, bob], props, 32, 12);

        // First attempt fails with shortfall of £30
        var first = GameLedger.TryApply(state, new LedgerCommand.TransferCash(aliceId, bobId, 50));
        Assert.False(first.Succeeded);
        Assert.Equal(30, first.Shortfall);

        // Mediator instructs Alice to mortgage Old Kent Road (+£30)
        var mortgaged = GameLedger.TryApply(state, new LedgerCommand.MortgageProperty(aliceId, 1));
        Assert.True(mortgaged.Succeeded);
        Assert.Equal(50, mortgaged.State.GetPlayer(aliceId).Cash);
        Assert.True(mortgaged.State.GetProperty(1).IsMortgaged);

        // Retry succeeds cleanly with zero shortfall
        var paid = GameLedger.TryApply(mortgaged.State, new LedgerCommand.TransferCash(aliceId, bobId, 50));
        Assert.True(paid.Succeeded);
        Assert.Equal(0, paid.Shortfall);
        Assert.Equal(0, paid.State.GetPlayer(aliceId).Cash);
        Assert.Equal(150, paid.State.GetPlayer(bobId).Cash);
    }

    [Fact]
    public void TryApply_DeclareBankruptcy_TransfersAssetsToCreditor()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = PlayerId.New();
        var bobId = PlayerId.New();

        var alice = new PlayerSnapshot(aliceId, "Alice", "Hat", 15, 1, false, 0, 0, false, [1, 3]);
        var bob = new PlayerSnapshot(bobId, "Bob", "Car", 200, 5, false, 0, 0, false, []);
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(t.Position, t.Position is 1 or 3 ? aliceId : null, 0, false))
            .ToArray();

        var state = new GameView(1, aliceId, board.Tiles, [alice, bob], props, 32, 12);

        var result = GameLedger.TryApply(state, new LedgerCommand.DeclareBankruptcy(aliceId, bobId));
        Assert.True(result.Succeeded);
        Assert.True(result.State.GetPlayer(aliceId).IsBankrupt);
        Assert.Equal(0, result.State.GetPlayer(aliceId).Cash);
        Assert.Equal(215, result.State.GetPlayer(bobId).Cash);
        Assert.Equal(bobId, result.State.GetProperty(1).OwnerId);
        Assert.Equal(bobId, result.State.GetProperty(3).OwnerId);
        Assert.Single(result.Events.OfType<GameEvent.PlayerBankrupt>());
    }

    [Fact]
    public void CreateInitialWithBank_ConservesTotalCashAndDeedOwnership()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = PlayerId.New();
        var bobId = PlayerId.New();

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat"), (bobId, "Bob", "Car")]);
        var initialTotal = GameLedger.TotalCash(state);
        Assert.Equal(GameLedger.ClassicBankTreasury, initialTotal);
        Assert.Equal(28, state.GetPlayer(PlayerId.Bank).OwnedPositions.Count);

        // Opening moves: transfer starting cash (£1,500 each) from Bank to Alice and Bob
        var r1 = GameLedger.TryApply(state, new LedgerCommand.TransferCash(PlayerId.Bank, aliceId, 1500));
        var r2 = GameLedger.TryApply(r1.State, new LedgerCommand.TransferCash(PlayerId.Bank, bobId, 1500));

        Assert.True(r1.Succeeded && r2.Succeeded);
        Assert.Equal(1500, r2.State.GetPlayer(aliceId).Cash);
        Assert.Equal(1500, r2.State.GetPlayer(bobId).Cash);
        Assert.Equal(GameLedger.ClassicBankTreasury - 3000, r2.State.GetPlayer(PlayerId.Bank).Cash);
        // Total cash across the entire game remains strictly constant
        Assert.Equal(initialTotal, GameLedger.TotalCash(r2.State));
    }

    [Fact]
    public void TryApply_TransferProperty_FromBankToPlayer_ConservesCashAndDeeds()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = PlayerId.New();

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat")]);
        state = GameLedger.TryApply(state, new LedgerCommand.TransferCash(PlayerId.Bank, aliceId, 1500)).State;

        var result = GameLedger.TryApply(state, new LedgerCommand.TransferProperty(1, PlayerId.Bank, aliceId, 60));

        Assert.True(result.Succeeded);
        Assert.Equal(1440, result.State.GetPlayer(aliceId).Cash);
        Assert.Equal(GameLedger.ClassicBankTreasury - 1440, result.State.GetPlayer(PlayerId.Bank).Cash);
        Assert.Equal(aliceId, result.State.GetProperty(1).OwnerId);
        Assert.Equal(27, result.State.GetPlayer(PlayerId.Bank).OwnedPositions.Count);
        Assert.Equal([1], result.State.GetPlayer(aliceId).OwnedPositions);
        Assert.Equal(GameLedger.ClassicBankTreasury, GameLedger.TotalCash(result.State));
    }

    [Fact]
    public void TryApply_TransferProperty_WhenSellerDoesNotOwn_Throws()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = PlayerId.New();
        var bobId = PlayerId.New();

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat"), (bobId, "Bob", "Car")]);
        state = GameLedger.TryApply(state, new LedgerCommand.TransferCash(PlayerId.Bank, aliceId, 1500)).State;

        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.TransferProperty(1, bobId, aliceId, 60)));
    }
}

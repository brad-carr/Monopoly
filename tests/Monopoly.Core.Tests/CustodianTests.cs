using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public class CustodianTests
{
    [Fact]
    public void TryApply_OnShortfall_LeavesCurrentSnapshotUnchanged()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = PlayerId.New();
        var bobId = PlayerId.New();
        var initial = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat"), (bobId, "Bob", "Car")]);
        var custodian = new Custodian(initial);

        Assert.True(custodian.TryApply(new LedgerCommand.TransferCash(PlayerId.Bank, aliceId, 50)).Succeeded);
        var before = custodian.Current;

        var failed = custodian.TryApply(new LedgerCommand.TransferCash(aliceId, bobId, 200));

        Assert.False(failed.Succeeded);
        Assert.Equal(150, failed.Shortfall);
        Assert.Same(before, custodian.Current);
        Assert.Equal(50, custodian.Current.GetPlayer(aliceId).Cash);
    }

    [Fact]
    public void TryApply_OnSuccess_AdvancesCurrentSnapshot()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = PlayerId.New();
        var initial = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat")]);
        var custodian = new Custodian(initial);

        Assert.True(custodian.TryApply(new LedgerCommand.TransferCash(PlayerId.Bank, aliceId, 1500)).Succeeded);
        var bought = custodian.TryApply(new LedgerCommand.TransferProperty(1, PlayerId.Bank, aliceId, 60));

        Assert.True(bought.Succeeded);
        Assert.Equal(1440, custodian.Current.GetPlayer(aliceId).Cash);
        Assert.Equal(aliceId, custodian.Current.GetProperty(1).OwnerId);
        Assert.Equal(GameLedger.ClassicBankTreasury, GameLedger.TotalCash(custodian.Current));
    }

    [Fact]
    public void LifecycleMethods_UpdateOnlyBoardAndTurnFields()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = PlayerId.New();
        var initial = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat")]);
        var custodian = new Custodian(initial);

        custodian.AdvanceTurn(3, aliceId);
        custodian.MovePlayer(aliceId, 14);
        custodian.AddToFreeParkingPot(200);
        custodian.SendToJail(aliceId);
        custodian.IncrementJailTurn(aliceId);

        Assert.Equal(3, custodian.Current.TurnNumber);
        Assert.Equal(aliceId, custodian.Current.CurrentPlayerId);
        Assert.Equal(Board.JailPosition, custodian.Current.GetPlayer(aliceId).Position);
        Assert.True(custodian.Current.GetPlayer(aliceId).InJail);
        Assert.Equal(1, custodian.Current.GetPlayer(aliceId).JailTurns);
        Assert.Equal(200, custodian.Current.FreeParkingPot);

        custodian.ReleaseFromJail(aliceId);
        Assert.False(custodian.Current.GetPlayer(aliceId).InJail);
        Assert.Equal(0, custodian.Current.GetPlayer(aliceId).JailTurns);
        Assert.Equal(200, custodian.ClearFreeParkingPot());
        Assert.Equal(0, custodian.Current.FreeParkingPot);
    }
}

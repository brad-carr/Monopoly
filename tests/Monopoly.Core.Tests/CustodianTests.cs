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
        var aliceId = AccountId.New();
        var bobId = AccountId.New();
        var initial = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat"), (bobId, "Bob", "Car")]);
        var custodian = new Custodian(initial);

        Assert.True(custodian.TryApply(new LedgerCommand.TransferCash(AccountId.Bank, aliceId, 50)).Succeeded);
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
        var aliceId = AccountId.New();
        var initial = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat")]);
        var custodian = new Custodian(initial);

        Assert.True(custodian.TryApply(new LedgerCommand.TransferCash(AccountId.Bank, aliceId, 1500)).Succeeded);
        var bought = custodian.TryApply(new LedgerCommand.TransferProperty(1, AccountId.Bank, aliceId, 60));

        Assert.True(bought.Succeeded);
        Assert.Equal(1440, custodian.Current.GetPlayer(aliceId).Cash);
        Assert.Equal(aliceId, custodian.Current.GetProperty(1).OwnerId);
        Assert.Equal(GameLedger.ClassicBankTreasury, GameLedger.TotalCash(custodian.Current));
    }

    [Fact]
    public void LifecycleMethods_UpdateOnlyBoardAndTurnFields()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var initial = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat")]);
        initial = initial with
        {
            Players = [.. initial.Players, new AccountSnapshot(AccountId.FreeParking, "Free Parking", "Pot", 0, -1, false, 0, 0, false, [], [], AccountType.FreeParking)]
        };
        var custodian = new Custodian(initial);

        custodian.AdvanceTurn(3, aliceId);
        custodian.MovePlayer(aliceId, 14);
        Assert.True(custodian.TryApply(new LedgerCommand.TransferCash(AccountId.Bank, AccountId.FreeParking, 200)).Succeeded);
        custodian.SendToJail(aliceId);
        custodian.IncrementJailTurn(aliceId);

        Assert.Equal(3, custodian.Current.TurnNumber);
        Assert.Equal(aliceId, custodian.Current.CurrentPlayerId);
        Assert.Equal(Board.JailPosition, custodian.Current.GetPlayer(aliceId).Position);
        Assert.True(custodian.Current.GetPlayer(aliceId).InJail);
        Assert.Equal(1, custodian.Current.GetPlayer(aliceId).JailTurns);
        Assert.Equal(200, custodian.Current.GetPlayer(AccountId.FreeParking).Cash);

        custodian.ReleaseFromJail(aliceId);
        Assert.False(custodian.Current.GetPlayer(aliceId).InJail);
        Assert.Equal(0, custodian.Current.GetPlayer(aliceId).JailTurns);
        Assert.True(custodian.TryApply(new LedgerCommand.TransferCash(AccountId.FreeParking, aliceId, 200)).Succeeded);
        Assert.Equal(0, custodian.Current.GetPlayer(AccountId.FreeParking).Cash);
        Assert.Equal(200, custodian.Current.GetPlayer(aliceId).Cash);
    }

    [Fact]
    public void MintAccount_CreatesUniquePlayerAccountsAndPassiveAccounts()
    {
        var board = UkEditionLoader.LoadBoard();
        var emptyView = new GameView(0, AccountId.Bank, board.Tiles, [], [], 32, 12);
        var custodian = new Custodian(emptyView);

        var bank = custodian.MintAccount("Bank", "Bank", AccountType.Bank, GameLedger.ClassicBankTreasury);
        var freeParking = custodian.MintAccount("Free Parking", "Pot", AccountType.FreeParking);
        var alice = custodian.MintAccount("Alice", "Hat", AccountType.Player, 1500);
        var bob = custodian.MintAccount("Bob", "Car", AccountType.Player, 1500);

        Assert.Equal(AccountId.Bank, bank.Id);
        Assert.Equal(AccountId.FreeParking, freeParking.Id);
        Assert.NotEqual(alice.Id, bob.Id);
        Assert.Equal(AccountType.Player, alice.Type);
        Assert.Equal(1500, custodian.Current.GetPlayer(alice.Id).Cash);
        Assert.Equal(4, custodian.Current.Players.Count);
        Assert.Equal(2, custodian.Current.ActiveParticipants.Count);
    }
}

using Monopoly.Core.Data;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public sealed class PlayerStateTests
{
    [Fact]
    public void AccountId_FormatsBankFreeParkingAndPlayerIds()
    {
        Assert.True(AccountId.Bank.IsBank);
        Assert.False(AccountId.Bank.IsFreeParking);
        Assert.Equal("BANK", AccountId.Bank.ToString());

        Assert.True(AccountId.FreeParking.IsFreeParking);
        Assert.False(AccountId.FreeParking.IsBank);
        Assert.Equal("FREE_PARKING", AccountId.FreeParking.ToString());

        var playerId = AccountId.New();
        Assert.False(playerId.IsBank);
        Assert.False(playerId.IsFreeParking);
        Assert.Equal(8, playerId.ToString().Length);
        Assert.Equal(playerId.Value.ToString("N")[..8], playerId.ToString());
    }

    [Fact]
    public void Account_And_AccountSnapshot_HoldsGetOutOfJailCard()
    {
        var jailCard = new Card("j1", "GOOJF", CardEffect.GetOutOfJailFree);
        var cashCard = new Card("c1", "Receive", CardEffect.Receive, Amount: 50);

        var acctWithJail = new Account(AccountId.New(), AccountType.Player, 100, [], [jailCard]);
        var acctWithoutJail = new Account(AccountId.New(), AccountType.Player, 100, [], [cashCard]);
        Assert.True(acctWithJail.HoldsGetOutOfJailCard);
        Assert.False(acctWithoutJail.HoldsGetOutOfJailCard);

        var snapByCount = new AccountSnapshot(AccountId.New(), "A", "Hat", 100, 0, false, 0, 1, false, []);
        Assert.Empty(snapByCount.Cards);
        Assert.True(snapByCount.HoldsGetOutOfJailCard);

        var snapByCard = new AccountSnapshot(AccountId.New(), "B", "Car", 100, 0, false, 0, 0, false, [], [jailCard]);
        Assert.Single(snapByCard.Cards);
        Assert.True(snapByCard.HoldsGetOutOfJailCard);

        var snapNone = new AccountSnapshot(AccountId.New(), "C", "Boot", 100, 0, false, 0, 0, false, [], [cashCard]);
        Assert.False(snapNone.HoldsGetOutOfJailCard);
    }

    [Fact]
    public void GameView_ExposesAccountsActiveParticipantsAndFreeParkingPot()
    {
        var tiles = UkEditionLoader.LoadBoard().Tiles;
        var aliceId = AccountId.New();
        var bobId = AccountId.New();
        var players = new List<AccountSnapshot>
        {
            new(aliceId, "Alice", "Hat", 500, 1, false, 0, 0, false, [1, 3]),
            new(bobId, "Bob", "Car", 0, 5, false, 0, 0, true, []),
            new(AccountId.Bank, "Bank", "", 19000, 0, false, 0, 0, false, [], Type: AccountType.Bank),
            new(AccountId.FreeParking, "Free Parking", "", 250, 0, false, 0, 0, false, [], Type: AccountType.FreeParking),
        };
        var props = tiles.Select(t => new PropertySnapshot(t.Position, t.Position is 1 or 3 ? aliceId : null, 0, false)).ToList();
        var view = new GameView(1, aliceId, tiles, players, props, 32, 12);

        Assert.Equal(250, view.FreeParkingPot);
        Assert.Equal(4, view.Accounts.Count);
        Assert.Single(view.ActiveParticipants);
        Assert.Equal(aliceId, view.ActiveParticipants[0].AccountId);
        Assert.Equal(500, view.GetAccount(aliceId).Cash);
        Assert.Equal(aliceId, view.GetProperty(1).OwnerId);

        var noFpView = view with { Players = players.Where(p => p.Type != AccountType.FreeParking).ToList() };
        Assert.Equal(0, noFpView.FreeParkingPot);
    }

    [Fact]
    public void GameView_TradeableCostsNetWorthAndMonopolies()
    {
        var tiles = UkEditionLoader.LoadBoard().Tiles;
        var aliceId = AccountId.New();
        var alice = new AccountSnapshot(aliceId, "Alice", "Hat", 100, 0, false, 0, 0, false, [1, 5, 37]);
        var props = tiles.Select(t => t.Position switch
        {
            1 => new PropertySnapshot(1, aliceId, Houses: 2, IsMortgaged: false),   // Old Kent (£60, £50/house)
            5 => new PropertySnapshot(5, aliceId, Houses: 0, IsMortgaged: true),    // Kings X (mortgage £100)
            37 => new PropertySnapshot(37, aliceId, Houses: 0, IsMortgaged: false), // Park Lane (£350)
            _ => new PropertySnapshot(t.Position, null, 0, false),
        }).ToList();
        var view = new GameView(1, aliceId, tiles, [alice], props, 30, 12);

        // Station (ColorGroup.None) with 0 houses is tradeable
        Assert.True(view.IsTradeable(5));
        // Street group with houses on pos 1 blocks pos 3 (Whitechapel)
        Assert.False(view.IsTradeable(1));
        Assert.False(view.IsTradeable(3));
        // DarkBlue has 0 houses
        Assert.True(view.IsTradeable(37));

        Assert.Equal((int)Math.Ceiling(tiles[5].MortgageValue * 1.1), view.GetUnmortgageCost(5));
        Assert.Equal(tiles[1].HouseCost / 2, view.GetHouseSellProceeds(1));

        // Net worth = cash(100) + OldKent(60 + 2*50) + KingsX(mortgage 100) + ParkLane(350) = 710
        Assert.Equal(710, view.GetNetWorth(alice));

        // Adding Mayfair (39) completes DarkBlue monopoly
        var monopolies = view.GetNewlyCompletedMonopolies(alice, [39]);
        Assert.Equal([ColorGroup.DarkBlue], monopolies);
        // Adding nothing completes nothing
        Assert.Empty(view.GetNewlyCompletedMonopolies(alice, [5]));
    }
}

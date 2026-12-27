using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public class GameLedgerTests
{
    private static GameView CreateState(int aliceCash, int bobCash, params (int Position, AccountId Owner, int Houses, bool Mortgaged)[] owned)
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var bobId = AccountId.New();

        var aliceOwned = owned.Where(o => o.Owner == aliceId).Select(o => o.Position).ToArray();
        var bobOwned = owned.Where(o => o.Owner == bobId).Select(o => o.Position).ToArray();

        var alice = new AccountSnapshot(aliceId, "Alice", "Hat", aliceCash, 1, false, 0, 0, false, aliceOwned);
        var bob = new AccountSnapshot(bobId, "Bob", "Car", bobCash, 3, false, 0, 0, false, bobOwned);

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
        var aliceId = AccountId.New();
        var bobId = AccountId.New();

        var alice = new AccountSnapshot(aliceId, "Alice", "Hat", 20, 1, false, 0, 0, false, [1]);
        var bob = new AccountSnapshot(bobId, "Bob", "Car", 100, 3, false, 0, 0, false, []);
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
        var aliceId = AccountId.New();
        var bobId = AccountId.New();

        var alice = new AccountSnapshot(aliceId, "Alice", "Hat", 15, 1, false, 0, 0, false, [1, 3]);
        var bob = new AccountSnapshot(bobId, "Bob", "Car", 200, 5, false, 0, 0, false, []);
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
        var aliceId = AccountId.New();
        var bobId = AccountId.New();

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat"), (bobId, "Bob", "Car")]);
        var initialTotal = GameLedger.TotalCash(state);
        Assert.Equal(GameLedger.ClassicBankTreasury, initialTotal);
        Assert.Equal(28, state.GetPlayer(AccountId.Bank).OwnedPositions.Count);

        // Opening moves: transfer starting cash (£1,500 each) from Bank to Alice and Bob
        var r1 = GameLedger.TryApply(state, new LedgerCommand.TransferCash(AccountId.Bank, aliceId, 1500));
        var r2 = GameLedger.TryApply(r1.State, new LedgerCommand.TransferCash(AccountId.Bank, bobId, 1500));

        Assert.True(r1.Succeeded && r2.Succeeded);
        Assert.Equal(1500, r2.State.GetPlayer(aliceId).Cash);
        Assert.Equal(1500, r2.State.GetPlayer(bobId).Cash);
        Assert.Equal(GameLedger.ClassicBankTreasury - 3000, r2.State.GetPlayer(AccountId.Bank).Cash);
        // Total cash across the entire game remains strictly constant
        Assert.Equal(initialTotal, GameLedger.TotalCash(r2.State));
    }

    [Fact]
    public void TryApply_TransferProperty_FromBankToPlayer_ConservesCashAndDeeds()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat")]);
        state = GameLedger.TryApply(state, new LedgerCommand.TransferCash(AccountId.Bank, aliceId, 1500)).State;

        var result = GameLedger.TryApply(state, new LedgerCommand.TransferProperty(1, AccountId.Bank, aliceId, 60));

        Assert.True(result.Succeeded);
        Assert.Equal(1440, result.State.GetPlayer(aliceId).Cash);
        Assert.Equal(GameLedger.ClassicBankTreasury - 1440, result.State.GetPlayer(AccountId.Bank).Cash);
        Assert.Equal(aliceId, result.State.GetProperty(1).OwnerId);
        Assert.Equal(27, result.State.GetPlayer(AccountId.Bank).OwnedPositions.Count);
        Assert.Equal([1], result.State.GetPlayer(aliceId).OwnedPositions);
        Assert.Equal(GameLedger.ClassicBankTreasury, GameLedger.TotalCash(result.State));
    }

    [Fact]
    public void TryApply_TransferProperty_WhenSellerDoesNotOwn_Throws()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var bobId = AccountId.New();

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat"), (bobId, "Bob", "Car")]);
        state = GameLedger.TryApply(state, new LedgerCommand.TransferCash(AccountId.Bank, aliceId, 1500)).State;

        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.TransferProperty(1, bobId, aliceId, 60)));
    }

    [Fact]
    public void TryApply_TransferCash_PlayerToPlayer_ConservesCashAndEmitsNoDomainEvent()
    {
        var state = CreateState(aliceCash: 100, bobCash: 50);
        var alice = state.Players[0];
        var bob = state.Players[1];

        var result = GameLedger.TryApply(state, new LedgerCommand.TransferCash(alice.Id, bob.Id, 40));

        Assert.True(result.Succeeded);
        Assert.Equal(60, result.State.GetPlayer(alice.Id).Cash);
        Assert.Equal(90, result.State.GetPlayer(bob.Id).Cash);
        Assert.Equal(150, GameLedger.TotalCash(result.State));
        Assert.Empty(result.Events);
    }

    [Fact]
    public void TryApply_MortgageProperty_WhenNotOwnedAlreadyMortgagedOrHasHouses_Throws()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var bobId = AccountId.New();

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => t.Position switch
            {
                1 => new PropertySnapshot(t.Position, bobId, 0, false),   // owned by Bob
                3 => new PropertySnapshot(t.Position, aliceId, 0, true),  // already mortgaged
                6 => new PropertySnapshot(t.Position, aliceId, 1, false), // has house
                _ => new PropertySnapshot(t.Position, null, 0, false)
            })
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [
                new AccountSnapshot(aliceId, "Alice", "Hat", 100, 1, false, 0, 0, false, [3, 6]),
                new AccountSnapshot(bobId, "Bob", "Car", 100, 3, false, 0, 0, false, [1])
            ],
            props, 31, 12);

        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.MortgageProperty(aliceId, 1)));
        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.MortgageProperty(aliceId, 3)));
        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.MortgageProperty(aliceId, 6)));
    }

    [Fact]
    public void TryApply_UnmortgageProperty_HappyPath_DeductsCostAndClearsFlag()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var mortgageValue = board.GetTile(1).MortgageValue; // Old Kent Road: 30
        var expectedCost = (int)Math.Ceiling(mortgageValue * 1.1); // 33

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(t.Position, t.Position == 1 ? aliceId : null, 0, t.Position == 1))
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [new AccountSnapshot(aliceId, "Alice", "Hat", 100, 1, false, 0, 0, false, [1])],
            props, 32, 12);

        var result = GameLedger.TryApply(state, new LedgerCommand.UnmortgageProperty(aliceId, 1));

        Assert.True(result.Succeeded);
        Assert.Equal(100 - expectedCost, result.State.GetPlayer(aliceId).Cash);
        Assert.False(result.State.GetProperty(1).IsMortgaged);
        var ev = Assert.Single(result.Events.OfType<GameEvent.PropertyUnmortgaged>());
        Assert.Equal(expectedCost, ev.Cost);
    }

    [Fact]
    public void TryApply_UnmortgageProperty_WhenInsufficientCash_ReturnsShortfall()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(t.Position, t.Position == 1 ? aliceId : null, 0, t.Position == 1))
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [new AccountSnapshot(aliceId, "Alice", "Hat", 10, 1, false, 0, 0, false, [1])],
            props, 32, 12);

        var result = GameLedger.TryApply(state, new LedgerCommand.UnmortgageProperty(aliceId, 1));

        Assert.False(result.Succeeded);
        Assert.Equal(23, result.Shortfall); // 33 - 10
        Assert.Same(state, result.State);
        Assert.True(result.State.GetProperty(1).IsMortgaged);
    }

    [Fact]
    public void TryApply_UnmortgageProperty_WhenNotOwnedOrNotMortgaged_Throws()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var bobId = AccountId.New();

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => t.Position switch
            {
                1 => new PropertySnapshot(t.Position, bobId, 0, true),   // owned by Bob
                3 => new PropertySnapshot(t.Position, aliceId, 0, false), // not mortgaged
                _ => new PropertySnapshot(t.Position, null, 0, false)
            })
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [
                new AccountSnapshot(aliceId, "Alice", "Hat", 200, 1, false, 0, 0, false, [3]),
                new AccountSnapshot(bobId, "Bob", "Car", 200, 3, false, 0, 0, false, [1])
            ],
            props, 32, 12);

        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.UnmortgageProperty(aliceId, 1)));
        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.UnmortgageProperty(aliceId, 3)));
    }

    [Fact]
    public void TryApply_SellHouse_HappyPath_RefundsHalfAndUpdatesInventory()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var refund = board.GetTile(1).HouseCost / 2; // 25

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => t.Position switch
            {
                1 => new PropertySnapshot(t.Position, aliceId, 2, false),
                3 => new PropertySnapshot(t.Position, aliceId, 5, false), // hotel
                _ => new PropertySnapshot(t.Position, null, 0, false)
            })
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [new AccountSnapshot(aliceId, "Alice", "Hat", 100, 1, false, 0, 0, false, [1, 3])],
            props, AvailableHouses: 26, AvailableHotels: 11);

        var r1 = GameLedger.TryApply(state, new LedgerCommand.SellHouse(aliceId, 1));
        Assert.True(r1.Succeeded);
        Assert.Equal(100 + refund, r1.State.GetPlayer(aliceId).Cash);
        Assert.Equal(1, r1.State.GetProperty(1).Houses);
        Assert.Equal(27, r1.State.AvailableHouses);
        Assert.Equal(11, r1.State.AvailableHotels);
        Assert.Single(r1.Events.OfType<GameEvent.HouseSold>());

        var r2 = GameLedger.TryApply(r1.State, new LedgerCommand.SellHouse(aliceId, 3));
        Assert.True(r2.Succeeded);
        Assert.Equal(4, r2.State.GetProperty(3).Houses);
        Assert.Equal(23, r2.State.AvailableHouses);
        Assert.Equal(12, r2.State.AvailableHotels);
    }

    [Fact]
    public void TryApply_SellHouse_WhenNotOwnedOrNoHouses_Throws()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var bobId = AccountId.New();

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => t.Position switch
            {
                1 => new PropertySnapshot(t.Position, bobId, 1, false),
                3 => new PropertySnapshot(t.Position, aliceId, 0, false),
                _ => new PropertySnapshot(t.Position, null, 0, false)
            })
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [
                new AccountSnapshot(aliceId, "Alice", "Hat", 100, 1, false, 0, 0, false, [3]),
                new AccountSnapshot(bobId, "Bob", "Car", 100, 3, false, 0, 0, false, [1])
            ],
            props, 31, 12);

        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.SellHouse(aliceId, 1)));
        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.SellHouse(aliceId, 3)));
    }

    [Fact]
    public void TryApply_TransferProperty_WhenInsufficientCash_ReturnsShortfall()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat")]);
        state = GameLedger.TryApply(state, new LedgerCommand.TransferCash(AccountId.Bank, aliceId, 20)).State;

        var result = GameLedger.TryApply(state, new LedgerCommand.TransferProperty(1, AccountId.Bank, aliceId, 60));

        Assert.False(result.Succeeded);
        Assert.Equal(40, result.Shortfall);
        Assert.Same(state, result.State);
        Assert.Equal(AccountId.Bank, result.State.GetProperty(1).OwnerId);
    }

    [Fact]
    public void TryApply_DeclareBankruptcy_ToBank_ReturnsPropertiesUnmortgaged()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(t.Position, t.Position is 1 or 3 ? aliceId : null, t.Position == 1 ? 2 : 0, t.Position == 3))
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [new AccountSnapshot(aliceId, "Alice", "Hat", 15, 1, false, 0, 0, false, [1, 3])],
            props, 30, 12);

        var result = GameLedger.TryApply(state, new LedgerCommand.DeclareBankruptcy(aliceId, null));

        Assert.True(result.Succeeded);
        Assert.True(result.State.GetPlayer(aliceId).IsBankrupt);
        Assert.Equal(0, result.State.GetPlayer(aliceId).Cash);
        Assert.Empty(result.State.GetPlayer(aliceId).OwnedPositions);
        Assert.Null(result.State.GetProperty(1).OwnerId);
        Assert.Equal(0, result.State.GetProperty(1).Houses);
        Assert.Null(result.State.GetProperty(3).OwnerId);
        Assert.False(result.State.GetProperty(3).IsMortgaged);
        Assert.Single(result.Events.OfType<GameEvent.PlayerBankrupt>());
    }

    [Fact]
    public void TryApply_TransferCard_BankToPlayerAndBack_MovesToRearOfBankPile()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var jailFreeChance = new Card("jail_chance", "Get Out of Jail Free", CardEffect.GetOutOfJailFree, Deck: DeckType.Chance);
        var otherCard = new Card("other_chance", "Bank pays dividend", CardEffect.Receive, Amount: 50, Deck: DeckType.Chance);

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat")]);
        state = state with
        {
            Players = state.Players.Select(p =>
                p.Id.IsBank ? p with { OwnedCards = [jailFreeChance, otherCard] } : p).ToArray()
        };

        // Transfer from Bank to Alice
        var toAlice = GameLedger.TryApply(state, new LedgerCommand.TransferCard(AccountId.Bank, aliceId, jailFreeChance));
        Assert.True(toAlice.Succeeded);
        Assert.True(toAlice.State.GetPlayer(aliceId).HoldsGetOutOfJailCard);
        Assert.Equal([jailFreeChance], toAlice.State.GetPlayer(aliceId).Cards);
        Assert.Equal([otherCard], toAlice.State.GetPlayer(AccountId.Bank).Cards);

        // Transfer back from Alice to Bank -> joins rear of Bank's pile
        var backToBank = GameLedger.TryApply(toAlice.State, new LedgerCommand.TransferCard(aliceId, AccountId.Bank, jailFreeChance));
        Assert.True(backToBank.Succeeded);
        Assert.False(backToBank.State.GetPlayer(aliceId).HoldsGetOutOfJailCard);
        Assert.Empty(backToBank.State.GetPlayer(aliceId).Cards);
        Assert.Equal([otherCard, jailFreeChance], backToBank.State.GetPlayer(AccountId.Bank).Cards);
    }

    [Fact]
    public void TryApply_TransferCard_WhenSenderDoesNotHoldCard_Throws()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var jailFreeCard = new Card("jail_chest", "Get Out of Jail Free", CardEffect.GetOutOfJailFree, Deck: DeckType.CommunityChest);

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat")]);

        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.TransferCard(aliceId, AccountId.Bank, jailFreeCard)));
    }

    [Fact]
    public void Deck_ReturnToBottom_PlacesReturnedJailFreeCardAtBackOfPile()
    {
        var jailFree = new Card("get_out_of_jail_free", "Get Out of Jail Free", CardEffect.GetOutOfJailFree);
        var card2 = new Card("c2", "Card 2", CardEffect.Receive, Amount: 10);
        var card3 = new Card("c3", "Card 3", CardEffect.Receive, Amount: 20);

        var deck = new Deck(DeckType.Chance, [jailFree, card2, card3]);
        var drawn = deck.Draw();

        Assert.Equal(DeckType.Chance, drawn.Deck);
        Assert.Equal(jailFree.Id, drawn.Id);
        Assert.Equal(2, deck.Count);

        deck.ReturnToBottom(drawn);
        Assert.Equal(3, deck.Count);
        Assert.Equal(card2.Id, deck.Draw().Id);
        Assert.Equal(card3.Id, deck.Draw().Id);
        Assert.Equal(jailFree.Id, deck.Draw().Id);
    }

    [Fact]
    public void TryApply_BuildHouse_HappyPath_DeductsCostAndUpdatesInventory()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var cost = board.GetTile(1).HouseCost; // Old Kent Road: 50

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => t.Position switch
            {
                1 => new PropertySnapshot(t.Position, aliceId, 0, false),
                3 => new PropertySnapshot(t.Position, aliceId, 4, false),
                _ => new PropertySnapshot(t.Position, null, 0, false)
            })
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [new AccountSnapshot(aliceId, "Alice", "Hat", 200, 1, false, 0, 0, false, [1, 3])],
            props, AvailableHouses: 28, AvailableHotels: 12);

        // Normal house build
        var r1 = GameLedger.TryApply(state, new LedgerCommand.BuildHouse(aliceId, 1));
        Assert.True(r1.Succeeded);
        Assert.Equal(200 - cost, r1.State.GetPlayer(aliceId).Cash);
        Assert.Equal(1, r1.State.GetProperty(1).Houses);
        Assert.Equal(27, r1.State.AvailableHouses);
        Assert.Equal(12, r1.State.AvailableHotels);
        Assert.Single(r1.Events.OfType<GameEvent.HouseBuilt>());

        // Hotel upgrade (returns 4 houses, consumes 1 hotel)
        var r2 = GameLedger.TryApply(r1.State, new LedgerCommand.BuildHouse(aliceId, 3));
        Assert.True(r2.Succeeded);
        Assert.Equal(5, r2.State.GetProperty(3).Houses);
        Assert.Equal(31, r2.State.AvailableHouses);
        Assert.Equal(11, r2.State.AvailableHotels);
    }

    [Fact]
    public void TryApply_BuildHouse_WhenInsufficientCash_ReturnsShortfall()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(t.Position, t.Position == 1 ? aliceId : null, 0, false))
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [new AccountSnapshot(aliceId, "Alice", "Hat", 20, 1, false, 0, 0, false, [1])],
            props, 32, 12);

        var result = GameLedger.TryApply(state, new LedgerCommand.BuildHouse(aliceId, 1));

        Assert.False(result.Succeeded);
        Assert.Equal(30, result.Shortfall);
        Assert.Same(state, result.State);
    }

    [Fact]
    public void TryApply_BuildHouse_WhenNotOwnedMortgagedOrAtHotel_Throws()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var bobId = AccountId.New();

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => t.Position switch
            {
                1 => new PropertySnapshot(t.Position, bobId, 0, false),   // owned by Bob
                3 => new PropertySnapshot(t.Position, aliceId, 0, true),  // mortgaged
                6 => new PropertySnapshot(t.Position, aliceId, 5, false), // already hotel
                _ => new PropertySnapshot(t.Position, null, 0, false)
            })
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [
                new AccountSnapshot(aliceId, "Alice", "Hat", 500, 1, false, 0, 0, false, [3, 6]),
                new AccountSnapshot(bobId, "Bob", "Car", 500, 3, false, 0, 0, false, [1])
            ],
            props, 27, 11);

        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.BuildHouse(aliceId, 1)));
        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.BuildHouse(aliceId, 3)));
        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.BuildHouse(aliceId, 6)));
    }

    [Fact]
    public void TryApply_TransferCash_WhenNegativeAmount_Throws()
    {
        var state = CreateState(aliceCash: 100, bobCash: 100);
        var alice = state.Players[0];
        var bob = state.Players[1];

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.TransferCash(alice.Id, bob.Id, -50)));
    }

    [Fact]
    public void TryApply_SellHouse_HotelWithInsufficientHousesInBank_Throws()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(t.Position, t.Position == 1 ? aliceId : null, t.Position == 1 ? 5 : 0, false))
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [new AccountSnapshot(aliceId, "Alice", "Hat", 100, 1, false, 0, 0, false, [1])],
            props, AvailableHouses: 2, AvailableHotels: 11);

        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.SellHouse(aliceId, 1)));
    }

    [Fact]
    public void TryApply_DeclareBankruptcy_ToBank_ReturnsBuildingsAndClearsCards()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var jailFree = new Card("get_out_of_jail_free", "Get Out of Jail Free", CardEffect.GetOutOfJailFree, Deck: DeckType.Chance);

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => t.Position switch
            {
                1 => new PropertySnapshot(t.Position, aliceId, 2, false), // 2 houses
                3 => new PropertySnapshot(t.Position, aliceId, 5, false), // 1 hotel
                _ => new PropertySnapshot(t.Position, null, 0, false)
            })
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [new AccountSnapshot(aliceId, "Alice", "Hat", 15, 1, false, 0, 1, false, [1, 3], [jailFree])],
            props, AvailableHouses: 20, AvailableHotels: 10);

        var result = GameLedger.TryApply(state, new LedgerCommand.DeclareBankruptcy(aliceId, null));

        Assert.True(result.Succeeded);
        Assert.Equal(22, result.State.AvailableHouses);
        Assert.Equal(11, result.State.AvailableHotels);
        Assert.Empty(result.State.GetPlayer(aliceId).Cards);
        Assert.Equal(0, result.State.GetPlayer(aliceId).GetOutOfJailFreeCards);
    }

    [Fact]
    public void TryApply_TransferProperty_WhenSiblingInColorGroupHasHouses_Throws()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var bobId = AccountId.New();

        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => t.Position switch
            {
                1 => new PropertySnapshot(t.Position, aliceId, 0, false), // Old Kent Road (Brown, no houses)
                3 => new PropertySnapshot(t.Position, aliceId, 1, false), // Whitechapel Road (Brown, 1 house)
                _ => new PropertySnapshot(t.Position, null, 0, false)
            })
            .ToArray();

        var state = new GameView(
            1, aliceId, board.Tiles,
            [
                new AccountSnapshot(aliceId, "Alice", "Hat", 500, 1, false, 0, 0, false, [1, 3]),
                new AccountSnapshot(bobId, "Bob", "Car", 500, 3, false, 0, 0, false, [])
            ],
            props, 31, 12);

        Assert.Throws<InvalidOperationException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.TransferProperty(1, aliceId, bobId, 60)));
    }

    [Fact]
    public void TryApply_DeclareBankruptcy_TransfersHeldCardsToCreditorOrBank()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();
        var bobId = AccountId.New();
        var jailFree = new Card("get_out_of_jail_free", "Get Out of Jail Free", CardEffect.GetOutOfJailFree, Deck: DeckType.Chance);

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat"), (bobId, "Bob", "Car")]);
        var bankWithCard = state with
        {
            Players = state.Players.Select(p =>
                p.Id == aliceId ? p with { OwnedCards = [jailFree], GetOutOfJailFreeCards = 1 } : p).ToArray()
        };

        // Bankruptcy to creditor Bob -> Bob receives the card
        var toBob = GameLedger.TryApply(bankWithCard, new LedgerCommand.DeclareBankruptcy(aliceId, bobId));
        Assert.True(toBob.Succeeded);
        Assert.Empty(toBob.State.GetPlayer(aliceId).Cards);
        Assert.Equal([jailFree], toBob.State.GetPlayer(bobId).Cards);
        Assert.Equal(1, toBob.State.GetPlayer(bobId).GetOutOfJailFreeCards);

        // Bankruptcy to Bank (null creditor) -> Bank receives the card back
        var toBank = GameLedger.TryApply(bankWithCard, new LedgerCommand.DeclareBankruptcy(aliceId, null));
        Assert.True(toBank.Succeeded);
        Assert.Empty(toBank.State.GetPlayer(aliceId).Cards);
        Assert.Contains(jailFree, toBank.State.GetPlayer(AccountId.Bank).Cards);
    }

    [Fact]
    public void TryApply_DeclareBankruptcy_ToExplicitBank_ConservesCashAndPropertyOwnership()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat")]);
        state = GameLedger.TryApply(state, new LedgerCommand.TransferCash(AccountId.Bank, aliceId, 160)).State;
        state = GameLedger.TryApply(state, new LedgerCommand.TransferProperty(1, AccountId.Bank, aliceId, 60)).State;
        var totalBefore = GameLedger.TotalCash(state);

        var result = GameLedger.TryApply(state, new LedgerCommand.DeclareBankruptcy(aliceId, null));

        Assert.True(result.Succeeded);
        Assert.Equal(totalBefore, GameLedger.TotalCash(result.State));
        Assert.Equal(AccountId.Bank, result.State.GetProperty(1).OwnerId);
        Assert.Contains(1, result.State.GetPlayer(AccountId.Bank).OwnedPositions);
    }

    [Fact]
    public void TryApply_TransferProperty_WhenNegativePrice_Throws()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat")]);
        state = GameLedger.TryApply(state, new LedgerCommand.TransferCash(AccountId.Bank, aliceId, 500)).State;

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameLedger.TryApply(state, new LedgerCommand.TransferProperty(1, AccountId.Bank, aliceId, -100)));
    }

    [Fact]
    public void TryApply_DeclareBankruptcy_ToFreeParking_SweepsCashToPotAndReturnsPropertyToBank()
    {
        var board = UkEditionLoader.LoadBoard();
        var aliceId = AccountId.New();

        var state = GameLedger.CreateInitialWithBank(board, [(aliceId, "Alice", "Hat")]);
        state = state with
        {
            Players = [.. state.Players, new AccountSnapshot(AccountId.FreeParking, "Free Parking", "Pot", 0, -1, false, 0, 0, false, [], [], AccountType.FreeParking)]
        };
        state = GameLedger.TryApply(state, new LedgerCommand.TransferCash(AccountId.Bank, aliceId, 135)).State;
        state = GameLedger.TryApply(state, new LedgerCommand.TransferProperty(1, AccountId.Bank, aliceId, 60)).State;

        var result = GameLedger.TryApply(state, new LedgerCommand.DeclareBankruptcy(aliceId, AccountId.FreeParking));

        Assert.True(result.Succeeded);
        Assert.Equal(75, result.State.GetPlayer(AccountId.FreeParking).Cash);
        Assert.Empty(result.State.GetPlayer(AccountId.FreeParking).OwnedPositions);
        Assert.Equal(AccountId.Bank, result.State.GetProperty(1).OwnerId);
        Assert.Equal(GameLedger.ClassicBankTreasury, GameLedger.TotalCash(result.State));
    }
}

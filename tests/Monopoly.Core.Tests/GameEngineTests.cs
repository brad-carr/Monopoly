using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;
using Monopoly.Core.Players;
using NSubstitute;

namespace Monopoly.Core.Tests;

public class GameEngineTests
{
    [Fact]
    public void UkEditionLoader_LoadsExpectedBoardAndDecks()
    {
        var board = UkEditionLoader.LoadBoard();
        var chance = UkEditionLoader.LoadChanceCards();
        var chest = UkEditionLoader.LoadCommunityChestCards();

        Assert.Equal(40, board.Tiles.Count);
        Assert.Equal("Old Kent Road", board.GetTile(1).Name);
        Assert.Equal("Mayfair", board.GetTile(39).Name);
        Assert.Equal(16, chance.Count);
        Assert.Equal(16, chest.Count);
    }

    [Fact]
    public async Task Engine_RunsHeadlessGameWithNoOpRenderer()
    {
        var rng = new Random(42);
        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), rng),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), rng),
            [
                new AlwaysBuyBot("Alice", "Top Hat"),
                new CautiousBot("Bob", "Car", minCashReserve: 250)
            ],
            new RandomDiceRoller(rng),
            NoOpRenderer.Instance);

        var winnerId = await engine.RunAsync(maxTurns: 200);
        var view = engine.CreateView();

        Assert.Contains(view.Players, p => p.Id == winnerId && !p.IsBankrupt);
        Assert.True(view.TurnNumber > 0);
    }

    private sealed class RecordingPersona(string name, string token) : IPlayerPersona
    {
        public string Name { get; } = name;
        public string Token { get; } = token;
        public AccountId? LastSeenCurrentPlayerId { get; private set; }

        public bool AcceptTrades { get; init; }

        public Task<GameAction> ChooseActionAsync(GameView view, IReadOnlyList<GameAction> validActions, CancellationToken ct = default)
        {
            LastSeenCurrentPlayerId = view.CurrentPlayerId;
            if (AcceptTrades)
            {
                var accept = validActions.OfType<GameAction.AcceptTrade>().FirstOrDefault();
                if (accept is not null) return Task.FromResult<GameAction>(accept);
            }
            return Task.FromResult<GameAction>(validActions.OfType<GameAction.RejectTrade>().FirstOrDefault() ?? validActions[0]);
        }
    }

    [Fact]
    public async Task ProposeTradeAsync_PassesRecipientAsCurrentPlayerId()
    {
        var board = UkEditionLoader.LoadBoard();
        var alice = new RecordingPersona("Alice", "Top Hat");
        var bob = new RecordingPersona("Bob", "Car") { AcceptTrades = true };
        var engine = new GameEngine(
            board,
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), new Random(1)),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), new Random(1)),
            [alice, bob],
            new RandomDiceRoller(new Random(1)),
            NoOpRenderer.Instance);

        var view = engine.CreateView();
        var aliceId = view.Players[0].Id;
        var bobId = view.Players[1].Id;

        await engine.ProposeTradeAsync(aliceId, new GameAction.ProposeTrade(bobId, 100, 50, [], []));

        Assert.Equal(bobId, bob.LastSeenCurrentPlayerId);
    }

    [Fact]
    public async Task ProposeTradeAsync_RejectsWhenSiblingInColorGroupHasHouses_WithoutMovingCash()
    {
        var board = UkEditionLoader.LoadBoard();
        var alice = new RecordingPersona("Alice", "Top Hat");
        var bob = new RecordingPersona("Bob", "Car") { AcceptTrades = true };
        var engine = new GameEngine(
            board,
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), new Random(1)),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), new Random(1)),
            [alice, bob],
            new RandomDiceRoller(new Random(1)),
            NoOpRenderer.Instance);

        var view = engine.CreateView();
        var aliceId = view.Players[0].Id;
        var bobId = view.Players[1].Id;

        // Give Alice Old Kent Road (1) and Whitechapel Road (3), build 1 house on Whitechapel Road (3)
        var custodianField = typeof(GameEngine).GetField("_custodian", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var custodian = (Custodian)custodianField.GetValue(engine)!;
        Assert.True(custodian.TryApply(new LedgerCommand.TransferProperty(1, AccountId.Bank, aliceId, 60)).Succeeded);
        Assert.True(custodian.TryApply(new LedgerCommand.TransferProperty(3, AccountId.Bank, aliceId, 60)).Succeeded);
        Assert.True(custodian.TryApply(new LedgerCommand.BuildHouse(aliceId, 3)).Succeeded);

        var aliceCashBefore = engine.CreateView().GetPlayer(aliceId).Cash;
        var bobCashBefore = engine.CreateView().GetPlayer(bobId).Cash;

        // Attempting to trade Old Kent Road (1) with cash should return false cleanly without moving cash
        var accepted = await engine.ProposeTradeAsync(aliceId, new GameAction.ProposeTrade(bobId, 100, 0, [1], []));

        Assert.False(accepted);
        Assert.Equal(aliceCashBefore, engine.CreateView().GetPlayer(aliceId).Cash);
        Assert.Equal(bobCashBefore, engine.CreateView().GetPlayer(bobId).Cash);
    }

    [Fact]
    public async Task RunAsync_KeepsCustodianTurnNumberAndCurrentPlayerInSync()
    {
        var rng = new Random(42);
        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), rng),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), rng),
            [
                new AlwaysBuyBot("Alice", "Top Hat"),
                new CautiousBot("Bob", "Car", minCashReserve: 250)
            ],
            new RandomDiceRoller(rng),
            NoOpRenderer.Instance);

        await engine.RunAsync(maxTurns: 10);

        var custodianField = typeof(GameEngine).GetField("_custodian", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var custodian = (Custodian)custodianField.GetValue(engine)!;
        var view = engine.CreateView();

        Assert.Equal(view.TurnNumber, custodian.Current.TurnNumber);
        Assert.True(custodian.Current.TurnNumber > 0);
    }

    [Fact]
    public void CanSellHouse_ReturnsFalseForHotel_WhenBankHasFewerThan4Houses()
    {
        var board = UkEditionLoader.LoadBoard();
        var alice = new RecordingPersona("Alice", "Top Hat");
        var bob = new RecordingPersona("Bob", "Car");
        var engine = new GameEngine(
            board,
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), new Random(1)),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), new Random(1)),
            [alice, bob],
            new RandomDiceRoller(new Random(1)),
            NoOpRenderer.Instance);

        var view = engine.CreateView();
        var aliceId = view.Players[0].Id;

        var custodianField = typeof(GameEngine).GetField("_custodian", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var stateField = typeof(Custodian).GetField("_state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var custodian = (Custodian)custodianField.GetValue(engine)!;
        Assert.True(custodian.TryApply(new LedgerCommand.TransferProperty(1, AccountId.Bank, aliceId, 60)).Succeeded);
        Assert.True(custodian.TryApply(new LedgerCommand.TransferProperty(3, AccountId.Bank, aliceId, 60)).Succeeded);
        var modified = custodian.Current with
        {
            AvailableHouses = 2,
            AvailableHotels = 11,
            Properties = custodian.Current.Properties
                .Select(p => p.Position == 1 ? p with { Houses = 5 } : p)
                .ToArray()
        };
        stateField.SetValue(custodian, modified);

        var canSellMethod = typeof(GameEngine).GetMethod("CanSellHouse", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var canSell = (bool)canSellMethod.Invoke(engine, [aliceId, 1])!;

        Assert.False(canSell);
    }

    [Fact]
    public async Task ProposeTradeAsync_RejectsNegativeCashAmounts()
    {
        var board = UkEditionLoader.LoadBoard();
        var alice = new RecordingPersona("Alice", "Top Hat");
        var bob = new RecordingPersona("Bob", "Car") { AcceptTrades = true };
        var engine = new GameEngine(
            board,
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), new Random(1)),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), new Random(1)),
            [alice, bob],
            new RandomDiceRoller(new Random(1)),
            NoOpRenderer.Instance);

        var view = engine.CreateView();
        var aliceId = view.Players[0].Id;
        var bobId = view.Players[1].Id;

        var acceptedNegOffer = await engine.ProposeTradeAsync(aliceId, new GameAction.ProposeTrade(bobId, -100, 0, [], []));
        var acceptedNegRequest = await engine.ProposeTradeAsync(aliceId, new GameAction.ProposeTrade(bobId, 0, -100, [], []));

        Assert.False(acceptedNegOffer);
        Assert.False(acceptedNegRequest);
        Assert.Equal(1500, engine.CreateView().GetPlayer(aliceId).Cash);
        Assert.Equal(1500, engine.CreateView().GetPlayer(bobId).Cash);
    }

    [Fact]
    public async Task ProposeTradeAsync_DeduplicatesRepeatedPositions()
    {
        var board = UkEditionLoader.LoadBoard();
        var alice = new RecordingPersona("Alice", "Top Hat");
        var bob = new RecordingPersona("Bob", "Car") { AcceptTrades = true };
        var engine = new GameEngine(
            board,
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), new Random(1)),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), new Random(1)),
            [alice, bob],
            new RandomDiceRoller(new Random(1)),
            NoOpRenderer.Instance);

        var view = engine.CreateView();
        var aliceId = view.Players[0].Id;
        var bobId = view.Players[1].Id;

        var custodianField = typeof(GameEngine).GetField("_custodian", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var custodian = (Custodian)custodianField.GetValue(engine)!;
        Assert.True(custodian.TryApply(new LedgerCommand.TransferProperty(1, AccountId.Bank, aliceId, 60)).Succeeded);

        var accepted = await engine.ProposeTradeAsync(aliceId, new GameAction.ProposeTrade(bobId, 0, 60, [1, 1], []));

        Assert.True(accepted);
        Assert.Equal(bobId, engine.CreateView().GetProperty(1).OwnerId);
    }

    [Fact]
    public async Task TaxTile_OnlyCreditsFreeParkingPotWithAmountActuallyPaid()
    {
        var board = UkEditionLoader.LoadBoard();
        var alice = new RecordingPersona("Alice", "Top Hat");
        var bob = new RecordingPersona("Bob", "Car");
        var engine = new GameEngine(
            board,
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), new Random(1)),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), new Random(1)),
            [alice, bob],
            new RandomDiceRoller(new Random(1)),
            NoOpRenderer.Instance,
            new GameRules { FreeParkingPot = true });

        var aliceId = engine.CreateView().Players[0].Id;
        var custodianField = typeof(GameEngine).GetField("_custodian", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var custodian = (Custodian)custodianField.GetValue(engine)!;
        // Leave Alice with only £40 (Income Tax is £200)
        Assert.True(custodian.TryApply(new LedgerCommand.TransferCash(aliceId, null, 1460)).Succeeded);

        var resolveMethod = typeof(GameEngine).GetMethod("ResolveLandingAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        await (Task)resolveMethod.Invoke(engine, [aliceId, board.GetTile(4), 4, CancellationToken.None])!;

        Assert.True(engine.CreateView().GetPlayer(aliceId).IsBankrupt);
        Assert.Equal(40, engine.CreateView().GetPlayer(AccountId.FreeParking).Cash);
    }

    [Fact]
    public async Task ChargePlayerAsync_BankruptcyToBank_ReturnsHeldJailFreeCardsToDeck()
    {
        var board = UkEditionLoader.LoadBoard();
        var chanceDeck = new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), new Random(1));
        var chestDeck = new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), new Random(1));
        var alice = new RecordingPersona("Alice", "Top Hat");
        var bob = new RecordingPersona("Bob", "Car");
        var engine = new GameEngine(board, chanceDeck, chestDeck, [alice, bob], new RandomDiceRoller(new Random(1)), NoOpRenderer.Instance);

        var aliceId = engine.CreateView().Players[0].Id;
        var custodianField = typeof(GameEngine).GetField("_custodian", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var custodian = (Custodian)custodianField.GetValue(engine)!;

        // Draw the Chance Get Out of Jail Free card out of chanceDeck (count drops from 16 to 15)
        Card? jailFree = null;
        for (var i = 0; i < 16; i++)
        {
            var c = chanceDeck.Draw();
            if (c.Effect == CardEffect.GetOutOfJailFree)
            {
                jailFree = c;
                break;
            }
        }
        Assert.NotNull(jailFree);
        Assert.Equal(15, chanceDeck.Count);
        Assert.True(custodian.TryApply(new LedgerCommand.TransferCard(AccountId.Bank, aliceId, jailFree)).Succeeded);

        // Force Alice to go bankrupt to the Bank
        var chargeMethod = typeof(GameEngine).GetMethod("ChargePlayerAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        await (Task)chargeMethod.Invoke(engine, [aliceId, 5000, null, CancellationToken.None])!;

        Assert.True(engine.CreateView().GetPlayer(aliceId).IsBankrupt);
        Assert.Equal(16, chanceDeck.Count);
    }

    private sealed class MortgageThenBankruptPersona(string name, string token) : IPlayerPersona
    {
        public string Name { get; } = name;
        public string Token { get; } = token;

        public Task<GameAction> ChooseActionAsync(GameView view, IReadOnlyList<GameAction> validActions, CancellationToken ct = default)
        {
            var mortgage = validActions.OfType<GameAction.MortgageProperty>().FirstOrDefault();
            if (mortgage is not null)
                return Task.FromResult<GameAction>(mortgage);

            return Task.FromResult<GameAction>(validActions.OfType<GameAction.DeclareBankruptcy>().FirstOrDefault() ?? validActions[0]);
        }
    }

    [Fact]
    public async Task TaxTile_FreeParkingPotIncludesCashRaisedBeforeBankruptcy()
    {
        var board = UkEditionLoader.LoadBoard();
        var alice = new MortgageThenBankruptPersona("Alice", "Top Hat");
        var bob = new RecordingPersona("Bob", "Car");
        var engine = new GameEngine(
            board,
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), new Random(1)),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), new Random(1)),
            [alice, bob],
            new RandomDiceRoller(new Random(1)),
            NoOpRenderer.Instance,
            new GameRules { FreeParkingPot = true });

        var aliceId = engine.CreateView().Players[0].Id;
        var custodianField = typeof(GameEngine).GetField("_custodian", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var custodian = (Custodian)custodianField.GetValue(engine)!;

        // Buy Old Kent Road (1, price 60, mortgage value 30), then reduce cash to £50
        Assert.True(custodian.TryApply(new LedgerCommand.TransferProperty(1, AccountId.Bank, aliceId, 60)).Succeeded);
        Assert.True(custodian.TryApply(new LedgerCommand.TransferCash(aliceId, null, 1390)).Succeeded);
        Assert.Equal(50, engine.CreateView().GetPlayer(aliceId).Cash);

        // Landing on Income Tax (£200): Alice mortgages Old Kent Road (+£30 -> £80), then goes bankrupt
        var resolveMethod = typeof(GameEngine).GetMethod("ResolveLandingAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        await (Task)resolveMethod.Invoke(engine, [aliceId, board.GetTile(4), 4, CancellationToken.None])!;

        Assert.True(engine.CreateView().GetPlayer(aliceId).IsBankrupt);
        Assert.Equal(80, engine.CreateView().GetPlayer(AccountId.FreeParking).Cash);
    }

    [Fact]
    public async Task PayEachPlayer_StopsChargingAfterBankruptcy_EmitsSingleBankruptEvent()
    {
        var board = UkEditionLoader.LoadBoard();
        var renderer = Substitute.For<IGameRenderer>();
        var payEachCard = new Card("chairman", "Pay each player £50", CardEffect.PayEachPlayer, Amount: 50);
        var chanceDeck = new Deck(DeckType.Chance, [payEachCard]);
        var chestDeck = new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), new Random(1));
        var engine = new GameEngine(
            board,
            chanceDeck,
            chestDeck,
            [new RecordingPersona("Alice", "Hat"), new RecordingPersona("Bob", "Car"), new RecordingPersona("Charlie", "Boot")],
            new RandomDiceRoller(new Random(1)),
            renderer);

        var aliceId = engine.CreateView().Players[0].Id;
        var custodianField = typeof(GameEngine).GetField("_custodian", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var custodian = (Custodian)custodianField.GetValue(engine)!;
        // Leave Alice with £10 so she goes bankrupt paying Bob (£50)
        Assert.True(custodian.TryApply(new LedgerCommand.TransferCash(aliceId, null, 1490)).Succeeded);

        var drawMethod = typeof(GameEngine).GetMethod("DrawAndApplyCardAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        await (Task)drawMethod.Invoke(engine, [aliceId, chanceDeck, 4, CancellationToken.None])!;

        Assert.True(engine.CreateView().GetPlayer(aliceId).IsBankrupt);
        var bobId = engine.CreateView().Players[1].Id;
        await renderer.Received(1).OnEventAsync(
            Arg.Is<GameEvent>(e => e.GetType() == typeof(GameEvent.PlayerBankrupt)
                && ((GameEvent.PlayerBankrupt)e).AccountId == aliceId
                && ((GameEvent.PlayerBankrupt)e).CreditorId == bobId),
            Arg.Is<GameView>(v => v.GetPlayer(aliceId).IsBankrupt),
            CancellationToken.None);
    }

    [Fact]
    public async Task ProposeTradeAsync_RejectsOneSidedTrade()
    {
        var board = UkEditionLoader.LoadBoard();
        var alice = new RecordingPersona("Alice", "Top Hat");
        var bob = new RecordingPersona("Bob", "Car") { AcceptTrades = true };
        var engine = new GameEngine(
            board,
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), new Random(1)),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), new Random(1)),
            [alice, bob],
            new RandomDiceRoller(new Random(1)),
            NoOpRenderer.Instance);

        var view = engine.CreateView();
        var aliceId = view.Players[0].Id;
        var bobId = view.Players[1].Id;

        var acceptedGift = await engine.ProposeTradeAsync(aliceId, new GameAction.ProposeTrade(bobId, 100, 0, [], []));
        var acceptedDemand = await engine.ProposeTradeAsync(aliceId, new GameAction.ProposeTrade(bobId, 0, 100, [], []));

        Assert.False(acceptedGift);
        Assert.False(acceptedDemand);
        Assert.Equal(1500, engine.CreateView().GetPlayer(aliceId).Cash);
        Assert.Equal(1500, engine.CreateView().GetPlayer(bobId).Cash);
    }
}

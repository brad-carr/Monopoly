using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public class MechanicsTests
{
    private sealed class FixedDiceRoller(params DiceRoll[] rolls) : IDiceRoller
    {
        private int _index;
        public DiceRoll Roll() => rolls[_index++ % rolls.Length];
    }

    private sealed class ScriptedPersona(
        string name,
        string token,
        Func<GameView, IReadOnlyList<GameAction>, GameAction> decide) : IPlayerPersona
    {
        public string Name { get; } = name;
        public string Token { get; } = token;

        public Task<GameAction> ChooseActionAsync(
            GameView view,
            IReadOnlyList<GameAction> validActions,
            CancellationToken ct = default) =>
            Task.FromResult(decide(view, validActions));
    }

    private static Deck FixedDeck(DeckType type, params Card[] cards) => new(type, cards);

    [Fact]
    public async Task Auction_WhenDeclined_HighestBidderWins()
    {
        var bidCount = 0;
        var p1 = new ScriptedPersona("Alice", "Hat", (_, actions) =>
            actions.OfType<GameAction.DeclineProperty>().FirstOrDefault() as GameAction
            ?? actions.OfType<GameAction.PassAuction>().FirstOrDefault() as GameAction
            ?? actions.First());

        var p2 = new ScriptedPersona("Bob", "Car", (_, actions) =>
        {
            var bid = actions.OfType<GameAction.PlaceBid>().FirstOrDefault();
            if (bid is not null && bidCount < 2)
            {
                bidCount++;
                return bid;
            }
            return actions.OfType<GameAction.PassAuction>().FirstOrDefault() as GameAction
                ?? actions.First();
        });

        var events = new List<GameEvent>();
        var recorder = new EventRecorder(events);

        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            FixedDeck(DeckType.Chance, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            FixedDeck(DeckType.CommunityChest, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            [p1, p2],
            new FixedDiceRoller(new DiceRoll(1, 0), new DiceRoll(1, 2)), // Alice lands on Old Kent Road (pos 1)
            recorder,
            new GameRules(AuctionOnDecline: true, AuctionMinIncrement: 10));

        await engine.RunAsync(maxTurns: 1);

        var won = Assert.Single(events.OfType<GameEvent.AuctionWon>());
        Assert.Equal(1, won.Position);
        Assert.Equal(10, won.Amount);
        Assert.Equal(won.WinnerId, engine.CreateView().GetProperty(1).OwnerId);
    }

    [Fact]
    public async Task FreeParkingPot_CollectsTaxAndPaysOut()
    {
        var p1 = new ScriptedPersona("Alice", "Hat", (_, actions) => actions.First());
        var p2 = new ScriptedPersona("Bob", "Car", (_, actions) => actions.First());

        var events = new List<GameEvent>();
        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            FixedDeck(DeckType.Chance, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            FixedDeck(DeckType.CommunityChest, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            [p1, p2],
            new FixedDiceRoller(
                new DiceRoll(1, 3),   // Alice -> pos 4 (Income Tax, £200)
                new DiceRoll(10, 10)  // Bob -> pos 20 (Free Parking)
            ),
            new EventRecorder(events),
            new GameRules(FreeParkingPot: true, ClassicTenPercentIncomeTax: false));

        await engine.RunAsync(maxTurns: 2);

        var collected = Assert.Single(events.OfType<GameEvent.FreeParkingCollected>());
        Assert.Equal(200, collected.Amount);
    }

    [Fact]
    public async Task FreeParkingPot_DoesNotPayOutWhilePlayerRemainsParked()
    {
        var p1 = new ScriptedPersona("Alice", "Hat", (_, actions) => actions.First());
        var p2 = new ScriptedPersona("Bob", "Car", (_, actions) => actions.First());

        var events = new List<GameEvent>();
        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            FixedDeck(DeckType.Chance, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            FixedDeck(DeckType.CommunityChest, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            [p1, p2],
            new FixedDiceRoller(
                new DiceRoll(10, 10), // Alice lands on pos 20 (Free Parking) while pot is £0 (double)
                new DiceRoll(1, 2),   // Alice leaves Free Parking -> pos 23
                new DiceRoll(1, 3)    // Bob lands on pos 4 (Income Tax, adds £200 to pot)
            ),
            new EventRecorder(events),
            new GameRules(FreeParkingPot: true, ClassicTenPercentIncomeTax: false));

        await engine.RunAsync(maxTurns: 2);

        Assert.Empty(events.OfType<GameEvent.FreeParkingCollected>());
        Assert.Equal(200, engine.CreateView().GetPlayer(AccountId.FreeParking).Cash);
    }

    [Fact]
    public async Task DoubleGoOnLanding_Awards400WhenLandingDirectlyOnGo()
    {
        var p1 = new ScriptedPersona("Alice", "Hat", (_, actions) => actions.First());
        var p2 = new ScriptedPersona("Bob", "Car", (_, actions) => actions.First());

        var events = new List<GameEvent>();
        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            FixedDeck(DeckType.Chance, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            FixedDeck(DeckType.CommunityChest, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            [p1, p2],
            new FixedDiceRoller(
                new DiceRoll(20, 20), // Alice lands directly on pos 0 (GO) from pos 0 (double)
                new DiceRoll(1, 2)    // Alice leaves GO -> pos 3
            ),
            new EventRecorder(events),
            new GameRules(DoubleGoOnLanding: true));

        await engine.RunAsync(maxTurns: 1);

        var alice = engine.CreateView().Players.First(p => p.Name == "Alice");
        // Starting £1500 + £200 passing GO + £200 double GO bonus - £60 Whitechapel = £1840
        Assert.Equal(1840, alice.Cash);
    }

    [Fact]
    public async Task DoubleGoOnLanding_AwardsOnly200WhenPassingGo()
    {
        var p1 = new ScriptedPersona("Alice", "Hat", (_, actions) => actions.First());
        var p2 = new ScriptedPersona("Bob", "Car", (_, actions) => actions.First());

        var events = new List<GameEvent>();
        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            FixedDeck(DeckType.Chance, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            FixedDeck(DeckType.CommunityChest, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            [p1, p2],
            new FixedDiceRoller(
                new DiceRoll(20, 21) // Alice passes GO and lands on pos 1 (Old Kent Road, £60)
            ),
            new EventRecorder(events),
            new GameRules(DoubleGoOnLanding: true));

        await engine.RunAsync(maxTurns: 1);

        var alice = engine.CreateView().Players.First(p => p.Name == "Alice");
        // Starting £1500 + £200 passing GO - £60 Old Kent Road = £1640 (no double bonus)
        Assert.Equal(1640, alice.Cash);
    }

    [Fact]
    public async Task ClassicTenPercentIncomeTax_AllowsPercentChoice()
    {
        var p1 = new ScriptedPersona("Alice", "Hat", (_, actions) =>
            actions.OfType<GameAction.PayIncomeTaxPercent>().FirstOrDefault() as GameAction
            ?? actions.First());
        var p2 = new ScriptedPersona("Bob", "Car", (_, actions) => actions.First());

        var events = new List<GameEvent>();
        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            FixedDeck(DeckType.Chance, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            FixedDeck(DeckType.CommunityChest, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            [p1, p2],
            new FixedDiceRoller(new DiceRoll(1, 3), new DiceRoll(1, 2)), // Alice -> Income Tax (pos 4)
            new EventRecorder(events),
            new GameRules(ClassicTenPercentIncomeTax: true));

        await engine.RunAsync(maxTurns: 1);

        var tax = Assert.Single(events.OfType<GameEvent.TaxPaid>());
        Assert.Equal(150, tax.Amount); // 10% of £1500
    }

    [Fact]
    public async Task Trade_Accepted_SwapsCashAndProperties()
    {
        var p1 = new ScriptedPersona("Alice", "Hat", (_, actions) =>
            actions.OfType<GameAction.BuyProperty>().FirstOrDefault() as GameAction ?? actions.First());
        var p2 = new ScriptedPersona("Bob", "Car", (_, actions) =>
            actions.OfType<GameAction.AcceptTrade>().FirstOrDefault() as GameAction
            ?? actions.OfType<GameAction.BuyProperty>().FirstOrDefault() as GameAction
            ?? actions.First());

        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            FixedDeck(DeckType.Chance, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            FixedDeck(DeckType.CommunityChest, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            [p1, p2],
            new FixedDiceRoller(new DiceRoll(0, 1), new DiceRoll(1, 2)), // Alice -> Old Kent Rd (pos 1), Bob -> Whitechapel Rd (pos 3)
            NoOpRenderer.Instance);

        await engine.RunAsync(maxTurns: 2);
        var before = engine.CreateView();
        var alice = before.Players[0];
        var bob = before.Players[1];

        var traded = await engine.ProposeTradeAsync(
            alice.Id,
            new GameAction.ProposeTrade(bob.Id, OfferedCash: 100, RequestedCash: 0, OfferedPositions: [1], RequestedPositions: [3]));

        Assert.True(traded);
        var after = engine.CreateView();
        Assert.Equal(bob.Id, after.GetProperty(1).OwnerId);
        Assert.Equal(alice.Id, after.GetProperty(3).OwnerId);
        Assert.Equal(alice.Cash - 100, after.GetPlayer(alice.Id).Cash);
        Assert.Equal(bob.Cash + 100, after.GetPlayer(bob.Id).Cash);
    }

    [Fact]
    public async Task Trade_Rejected_LeavesStateUnchanged()
    {
        var p1 = new ScriptedPersona("Alice", "Hat", (_, actions) =>
            actions.OfType<GameAction.BuyProperty>().FirstOrDefault() as GameAction ?? actions.First());
        var p2 = new ScriptedPersona("Bob", "Car", (_, actions) =>
            actions.OfType<GameAction.RejectTrade>().FirstOrDefault() as GameAction
            ?? actions.OfType<GameAction.BuyProperty>().FirstOrDefault() as GameAction
            ?? actions.First());

        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            FixedDeck(DeckType.Chance, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            FixedDeck(DeckType.CommunityChest, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            [p1, p2],
            new FixedDiceRoller(new DiceRoll(0, 1), new DiceRoll(1, 2)),
            NoOpRenderer.Instance);

        await engine.RunAsync(maxTurns: 2);
        var before = engine.CreateView();
        var alice = before.Players[0];
        var bob = before.Players[1];

        var traded = await engine.ProposeTradeAsync(
            alice.Id,
            new GameAction.ProposeTrade(bob.Id, OfferedCash: 100, RequestedCash: 0, OfferedPositions: [1], RequestedPositions: [3]));

        Assert.False(traded);
        var after = engine.CreateView();
        Assert.Equal(alice.Id, after.GetProperty(1).OwnerId);
        Assert.Equal(bob.Id, after.GetProperty(3).OwnerId);
    }

    [Fact]
    public async Task Trade_ProposalIncludesFullDetailsForRecipient()
    {
        GameAction.AcceptTrade? receivedAccept = null;
        GameAction.RejectTrade? receivedReject = null;

        var p1 = new ScriptedPersona("Alice", "Hat", (_, actions) =>
            actions.OfType<GameAction.BuyProperty>().FirstOrDefault() as GameAction ?? actions.First());
        var p2 = new ScriptedPersona("Bob", "Car", (_, actions) =>
        {
            var accept = actions.OfType<GameAction.AcceptTrade>().FirstOrDefault();
            if (accept is not null)
            {
                receivedAccept = accept;
                receivedReject = actions.OfType<GameAction.RejectTrade>().FirstOrDefault();
                return accept;
            }
            return actions.OfType<GameAction.BuyProperty>().FirstOrDefault() as GameAction ?? actions.First();
        });

        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            FixedDeck(DeckType.Chance, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            FixedDeck(DeckType.CommunityChest, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            [p1, p2],
            new FixedDiceRoller(new DiceRoll(0, 1), new DiceRoll(1, 2)),
            NoOpRenderer.Instance);

        await engine.RunAsync(maxTurns: 2);
        var view = engine.CreateView();
        var alice = view.Players[0];
        var bob = view.Players[1];

        var traded = await engine.ProposeTradeAsync(
            alice.Id,
            new GameAction.ProposeTrade(bob.Id, OfferedCash: 120, RequestedCash: 30, OfferedPositions: [1], RequestedPositions: [3]));

        Assert.True(traded);
        Assert.NotNull(receivedAccept);
        Assert.Equal(alice.Id, receivedAccept.FromPlayerId);
        Assert.Equal(120, receivedAccept.OfferedCash);
        Assert.Equal(30, receivedAccept.RequestedCash);
        Assert.Equal([1], receivedAccept.OfferedPositions);
        Assert.Equal([3], receivedAccept.RequestedPositions);

        Assert.NotNull(receivedReject);
        Assert.Equal(alice.Id, receivedReject.FromPlayerId);
    }

    [Fact]
    public async Task MortgageAndUnmortgage_AndHouseBuilding_WorkAsExpected()
    {
        var built = false;
        var mortgaged = false;
        var unmortgaged = false;

        var p1 = new ScriptedPersona("Alice", "Hat", (_, actions) =>
        {
            var buy = actions.OfType<GameAction.BuyProperty>().FirstOrDefault();
            if (buy is not null) return buy;

            if (!built)
            {
                var build = actions.OfType<GameAction.BuildHouse>().FirstOrDefault();
                if (build is not null) { built = true; return build; }
            }

            if (!mortgaged)
            {
                var m = actions.OfType<GameAction.MortgageProperty>().FirstOrDefault(x => x.Position == 5);
                if (m is not null) { mortgaged = true; return m; }
            }

            if (mortgaged && !unmortgaged)
            {
                var u = actions.OfType<GameAction.UnmortgageProperty>().FirstOrDefault(x => x.Position == 5);
                if (u is not null) { unmortgaged = true; return u; }
            }

            return actions.OfType<GameAction.EndTurnManagement>().FirstOrDefault() as GameAction
                ?? actions.First();
        });

        var p2 = new ScriptedPersona("Bob", "Car", (_, actions) =>
            actions.OfType<GameAction.EndTurnManagement>().FirstOrDefault() as GameAction
            ?? actions.OfType<GameAction.DeclineProperty>().FirstOrDefault() as GameAction
            ?? actions.First());

        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            FixedDeck(DeckType.Chance, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            FixedDeck(DeckType.CommunityChest, new Card("noop", "No-op", CardEffect.Receive, Amount: 0)),
            [p1, p2],
            new FixedDiceRoller(
                new DiceRoll(0, 1), // T1 Alice -> pos 1 (Old Kent Rd)
                new DiceRoll(0, 0), // T2 Bob (stays Go)
                new DiceRoll(0, 2), // T3 Alice -> pos 3 (Whitechapel Rd -> Brown monopoly!)
                new DiceRoll(0, 0), // T4 Bob
                new DiceRoll(0, 2), // T5 Alice -> pos 5 (King's Cross Station)
                new DiceRoll(0, 0), // T6 Bob
                new DiceRoll(0, 0)  // T7 Alice (management phase runs!)
            ),
            NoOpRenderer.Instance,
            new GameRules(AuctionOnDecline: false));

        await engine.RunAsync(maxTurns: 7);

        Assert.True(built);
        Assert.True(mortgaged);
        Assert.True(unmortgaged);

        var view = engine.CreateView();
        Assert.Equal(1, view.GetProperty(1).Houses + view.GetProperty(3).Houses);
        Assert.False(view.GetProperty(5).IsMortgaged);
    }

    [Fact]
    public void SnapshotSerializer_RoundTripsGameView()
    {
        var engine = new GameEngine(
            UkEditionLoader.LoadBoard(),
            FixedDeck(DeckType.Chance, UkEditionLoader.LoadChanceCards().ToArray()),
            FixedDeck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards().ToArray()),
            [
                new ScriptedPersona("Alice", "Hat", (_, a) => a.First()),
                new ScriptedPersona("Bob", "Car", (_, a) => a.First())
            ]);

        var original = engine.CreateView();
        var json = GameSnapshotSerializer.ToJson(original);
        var restored = GameSnapshotSerializer.FromJson(json);

        Assert.Equal(original.TurnNumber, restored.TurnNumber);
        Assert.Equal(original.CurrentPlayerId, restored.CurrentPlayerId);
        Assert.Equal(original.Tiles.Count, restored.Tiles.Count);
        Assert.Equal(original.Players.Count, restored.Players.Count);
        Assert.Equal(original.AvailableHouses, restored.AvailableHouses);
        Assert.Equal(original.AvailableHotels, restored.AvailableHotels);
    }

    private sealed class EventRecorder(List<GameEvent> events) : IGameRenderer
    {
        public Task OnEventAsync(GameEvent gameEvent, GameView view, CancellationToken ct = default)
        {
            events.Add(gameEvent);
            return Task.CompletedTask;
        }
    }
}

using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;
using Monopoly.Core.Players;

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
        public PlayerId? LastSeenCurrentPlayerId { get; private set; }

        public Task<GameAction> ChooseActionAsync(GameView view, IReadOnlyList<GameAction> validActions, CancellationToken ct = default)
        {
            LastSeenCurrentPlayerId = view.CurrentPlayerId;
            return Task.FromResult<GameAction>(validActions.OfType<GameAction.RejectTrade>().FirstOrDefault() ?? validActions[0]);
        }
    }

    [Fact]
    public async Task ProposeTradeAsync_PassesRecipientAsCurrentPlayerId()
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
        var bobId = view.Players[1].Id;

        await engine.ProposeTradeAsync(aliceId, new GameAction.ProposeTrade(bobId, 100, 0, [], []));

        Assert.Equal(bobId, bob.LastSeenCurrentPlayerId);
    }
}

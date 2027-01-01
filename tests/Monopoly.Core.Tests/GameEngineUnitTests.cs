using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;
using NSubstitute;

namespace Monopoly.Core.Tests;

public sealed class GameEngineUnitTests
{
    private sealed class FixedRoller(params DiceRoll[] rolls) : IDiceRoller
    {
        private int _i;
        public DiceRoll Roll() => rolls[_i++ % rolls.Length];
    }

    private sealed class FuncPersona(string name, string token, Func<GameView, IReadOnlyList<GameAction>, GameAction> pick) : IPlayerPersona
    {
        public string Name => name;
        public string Token => token;
        public Task<GameAction> ChooseActionAsync(GameView view, IReadOnlyList<GameAction> validActions, CancellationToken ct = default) =>
            Task.FromResult(pick(view, validActions));
    }

    [Fact]
    public async Task GoToJail_MovesToJailWithoutPassingGo()
    {
        var board = UkEditionLoader.LoadBoard();
        var renderer = Substitute.For<IGameRenderer>();
        var alice = new FuncPersona("Alice", "Hat", (_, a) => a.FirstOrDefault(x => x is GameAction.EndTurnManagement) ?? a[0]);
        var bob = new FuncPersona("Bob", "Car", (_, a) => a.FirstOrDefault(x => x is GameAction.EndTurnManagement) ?? a[0]);
        var engine = new GameEngine(
            board,
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), new Random(1)),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), new Random(1)),
            [alice, bob],
            new FixedRoller(new DiceRoll(1, 2)),
            renderer);

        var aliceId = engine.CreateView().Players[0].Id;
        var resolve = typeof(GameEngine).GetMethod("ResolveLandingAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        await (Task)resolve.Invoke(engine, [aliceId, board.GetTile(30), 3, CancellationToken.None])!;

        var snap = engine.CreateView().GetPlayer(aliceId);
        Assert.True(snap.InJail);
        Assert.Equal(Board.JailPosition, snap.Position);
        Assert.Equal(1500, snap.Cash);
        await renderer.Received(1).OnEventAsync(
            Arg.Is<GameEvent>(e => e.GetType() == typeof(GameEvent.SentToJail) && ((GameEvent.SentToJail)e).AccountId == aliceId),
            Arg.Is<GameView>(v => v.GetPlayer(aliceId).InJail),
            CancellationToken.None);
    }

    [Fact]
    public async Task FreeParking_CollectsPotOnlyWhenRuleEnabled()
    {
        var board = UkEditionLoader.LoadBoard();
        var alice = new FuncPersona("Alice", "Hat", (_, a) => a.FirstOrDefault(x => x is GameAction.EndTurnManagement) ?? a[0]);
        var bob = new FuncPersona("Bob", "Car", (_, a) => a.FirstOrDefault(x => x is GameAction.EndTurnManagement) ?? a[0]);
        var engine = new GameEngine(
            board,
            new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), new Random(1)),
            new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), new Random(1)),
            [alice, bob],
            new FixedRoller(new DiceRoll(1, 2)),
            NoOpRenderer.Instance,
            rules: new GameRules(FreeParkingPot: true));

        var aliceId = engine.CreateView().Players[0].Id;
        var custodian = (Custodian)typeof(GameEngine).GetField("_custodian", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(engine)!;
        Assert.True(custodian.TryApply(new LedgerCommand.TransferCash(AccountId.Bank, AccountId.FreeParking, 300)).Succeeded);

        var resolve = typeof(GameEngine).GetMethod("ResolveLandingAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        await (Task)resolve.Invoke(engine, [aliceId, board.GetTile(20), 3, CancellationToken.None])!;

        Assert.Equal(1800, engine.CreateView().GetPlayer(aliceId).Cash);
        Assert.Equal(0, engine.CreateView().FreeParkingPot);
    }
}

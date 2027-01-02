using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Monopoly.Server;

namespace Monopoly.Server.Tests;

public sealed class GameSessionTests
{
    [Fact]
    public void ResetRoomAfterGame_ResetsStatusClearsDeadlineAndKeepsOnlyBotsReady()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Brad");
        var (ok, room, _) = lobby.CreateRoom("u1", "Friday Night", maxPlayers: 3, botCount: 2);
        Assert.True(ok);
        Assert.NotNull(room);

        var (startOk, started, _) = lobby.StartGame(room!.RoomId);
        Assert.True(startOk);
        Assert.Equal("in_progress", started!.Status);

        var reset = lobby.ResetRoomAfterGame(room.RoomId);
        Assert.NotNull(reset);
        Assert.Equal("waiting", reset!.Status);
        Assert.Null(reset.StartDeadline);

        var human = Assert.Single(reset.Seats, s => !s.IsBot);
        Assert.False(human.IsReady);
        Assert.All(reset.Seats.Where(s => s.IsBot), s => Assert.True(s.IsReady));
    }

    [Fact]
    public void ResetRoomAfterGame_UnknownRoom_ReturnsNull()
    {
        var lobby = new LobbyManager();
        Assert.Null(lobby.ResetRoomAfterGame("missing"));
    }

    [Fact]
    public void TrySubmitAction_UnknownRequestId_ReturnsFalse()
    {
        var session = new GameSession(
            "r1",
            "Room",
            [],
            new GameRules(),
            _ => null);

        Assert.False(session.TrySubmitAction("missing", 0));
        session.MarkUserLeft("u1");
    }

    [Fact]
    public async Task MarkUserLeft_EndsSessionOnlyWhenLastHumanLeaves()
    {
        string? endedWinner = null;
        var seats = new[]
        {
            new RoomSeat("u1", "Brad", "Hat", IsBot: false, Connected: true, IsReady: true),
            new RoomSeat("u2", "Alice", "Car", IsBot: false, Connected: true, IsReady: true),
            new RoomSeat(null, "Bot", "Dog", IsBot: true, Connected: true, IsReady: true),
        };
        var session = new GameSession(
            "r1",
            "Room",
            seats,
            new GameRules(),
            _ => null,
            (_, _, winner) => { endedWinner = winner; return Task.CompletedTask; });

        Assert.True(session.HasRemainingHumans());
        session.MarkUserLeft("u1");
        Assert.True(session.HasRemainingHumans());

        session.MarkUserLeft("u2");
        Assert.False(session.HasRemainingHumans());

        await session.RunAsync();
        Assert.Equal("No humans remaining", endedWinner);
    }

    [Fact]
    public void CreateRandomBot_ReturnsSupportedPersonaTypes()
    {
        var seenTypes = Enumerable.Range(0, 60)
            .Select(_ => GameSession.CreateRandomBot("Bot", "🎩"))
            .Select(b => b.GetType().Name)
            .ToHashSet();

        Assert.Subset(seenTypes, new HashSet<string> { "SmartBot", "AlwaysBuyBot", "CautiousBot" });
        Assert.True(seenTypes.Count >= 2, $"Expected multiple bot personas across 60 draws, got: {string.Join(", ", seenTypes)}");
    }

    [Fact]
    public void DescribePendingAction_ReturnsSpecificActivityLabels()
    {
        var id = new AccountId(Guid.NewGuid());
        Assert.Equal("responding to trade", GameSession.DescribePendingAction([new GameAction.AcceptTrade(id, 0, 0, [], [])]));
        Assert.Equal("bidding in auction", GameSession.DescribePendingAction([new GameAction.PlaceBid(1, 10)]));
        Assert.Equal("deciding to buy", GameSession.DescribePendingAction([new GameAction.BuyProperty(1)]));
        Assert.Equal("deciding jail move", GameSession.DescribePendingAction([new GameAction.PayJailFine()]));
        Assert.Equal("choosing income tax", GameSession.DescribePendingAction([new GameAction.PayIncomeTaxFlat(200)]));
        Assert.Equal("raising funds", GameSession.DescribePendingAction([new GameAction.DeclareBankruptcy(50)]));
        Assert.Equal("taking turn", GameSession.DescribePendingAction([new GameAction.EndTurnManagement()]));
        Assert.Equal("thinking", GameSession.DescribePendingAction([]));
    }

    [Fact]
    public void ShouldEnforceTimeout_RespectsMinHumansForTimeout()
    {
        var original = GameSession.MinHumansForTimeout;
        try
        {
            GameSession.MinHumansForTimeout = 2;
            var seats = new[]
            {
                new RoomSeat("u1", "Alice", "Hat", IsBot: false, Connected: true, IsReady: true),
                new RoomSeat("u2", "Bob", "Car", IsBot: false, Connected: true, IsReady: true),
            };
            var session = new GameSession("r1", "Room", seats, new GameRules(), _ => null, (_, _, _) => Task.CompletedTask);

            Assert.True(session.ShouldEnforceTimeout());

            session.MarkUserLeft("u2");
            Assert.False(session.ShouldEnforceTimeout());

            // Override for single-human testing via per-room option
            var soloSession = new GameSession("r2", "Solo", [seats[0]], new GameRules(), _ => null, (_, _, _) => Task.CompletedTask, minHumansForTimeout: 1);
            Assert.True(soloSession.ShouldEnforceTimeout());
        }
        finally
        {
            GameSession.MinHumansForTimeout = original;
        }
    }

    [Fact]
    public async Task Spectators_KeepGameRunningAfterAllHumansLeave()
    {
        string? endedWinner = null;
        var seats = new[]
        {
            new RoomSeat("u1", "Alice", "Hat", IsBot: false, Connected: true, IsReady: true),
            new RoomSeat(null, "Bot", "Dog", IsBot: true, Connected: true, IsReady: true),
        };
        var session = new GameSession("r1", "Room", seats, new GameRules(), _ => null, (_, _, winner) =>
        {
            endedWinner = winner;
            return Task.CompletedTask;
        });

        session.AddSpectator("spec1");
        Assert.Equal(1, session.SpectatorCount);

        // Last human leaves, but spectator is still watching -> game stays alive
        session.MarkUserLeft("u1");
        Assert.False(session.HasRemainingHumans());
        Assert.True(session.HasRemainingViewers());

        // Last spectator leaves -> game ends cleanly
        session.RemoveSpectator("spec1");
        Assert.Equal(0, session.SpectatorCount);
        Assert.False(session.HasRemainingViewers());

        await session.RunAsync();
        Assert.Equal("No humans remaining", endedWinner);
    }
}

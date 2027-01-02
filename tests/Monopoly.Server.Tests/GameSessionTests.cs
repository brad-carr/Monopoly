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
}

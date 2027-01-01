using Monopoly.Server;

namespace Monopoly.Server.Tests;

public sealed class LobbyManagerTests
{
    [Fact]
    public void Identify_AddsUserToSnapshot()
    {
        var lobby = new LobbyManager();
        var user = lobby.Identify("u1", "  Brad  ", rank: 1200);

        Assert.Equal("Brad", user.DisplayName);
        Assert.Equal(1200, user.Rank);
        var snap = lobby.GetSnapshot();
        Assert.Single(snap.OnlineUsers);
        Assert.Equal("u1", snap.OnlineUsers[0].UserId);
    }

    [Fact]
    public void CreateRoom_ValidatesHostAndLimits()
    {
        var lobby = new LobbyManager();
        var unauth = lobby.CreateRoom("missing", "Room", maxPlayers: 4);
        Assert.False(unauth.Ok);

        lobby.Identify("u1", "Brad", rank: 500);
        Assert.False(lobby.CreateRoom("u1", "Too small", maxPlayers: 1).Ok);
        Assert.False(lobby.CreateRoom("u1", "Too big", maxPlayers: 6).Ok);
        Assert.False(lobby.CreateRoom("u1", "All bots", maxPlayers: 2, botCount: 2).Ok);
        Assert.False(lobby.CreateRoom("u1", "Bad rank", maxPlayers: 2, minRank: -1).Ok);

        var ok = lobby.CreateRoom("u1", "Friday Night", maxPlayers: 4, botCount: 2, minRank: 300);
        Assert.True(ok.Ok);
        Assert.NotNull(ok.Room);
        Assert.Equal(3, ok.Room!.Seats.Count);
        Assert.Equal(2, ok.Room.Seats.Count(s => s.IsBot));
        Assert.Equal(300, ok.Room.MinRank);
    }

    [Fact]
    public void JoinRoom_EnforcesMinRankAndMaxPlayers()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Brad", rank: 1000);
        lobby.Identify("u2", "Rookie", rank: 100);
        lobby.Identify("u3", "Veteran", rank: 900);
        lobby.Identify("u4", "Extra", rank: 950);

        var created = lobby.CreateRoom("u1", "High Stakes", maxPlayers: 2, minRank: 500);
        Assert.True(created.Ok);
        var roomId = created.Room!.RoomId;

        var deniedRank = lobby.JoinRoom("u2", roomId);
        Assert.False(deniedRank.Ok);
        Assert.Contains("rank", deniedRank.Error!, StringComparison.OrdinalIgnoreCase);

        var joined = lobby.JoinRoom("u3", roomId);
        Assert.True(joined.Ok);
        Assert.Equal(2, joined.Room!.Seats.Count);

        var deniedFull = lobby.JoinRoom("u4", roomId);
        Assert.False(deniedFull.Ok);
        Assert.Contains("full", deniedFull.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LeaveRoom_TransfersHostAndRemovesEmptyRooms()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Brad");
        lobby.Identify("u2", "Alice");

        var created = lobby.CreateRoom("u1", "Table 1", maxPlayers: 3, botCount: 1);
        var roomId = created.Room!.RoomId;
        lobby.JoinRoom("u2", roomId);

        var afterHostLeaves = lobby.LeaveRoom("u1", roomId);
        Assert.True(afterHostLeaves.Ok);
        Assert.False(afterHostLeaves.Removed);
        Assert.Equal("u2", afterHostLeaves.Room!.HostUserId);

        var afterLastHumanLeaves = lobby.LeaveRoom("u2", roomId);
        Assert.True(afterLastHumanLeaves.Ok);
        Assert.True(afterLastHumanLeaves.Removed);
        Assert.Empty(lobby.GetSnapshot().Rooms);
    }

    [Fact]
    public void RemoveUser_CleansUpPresenceAndRooms()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Brad");
        var created = lobby.CreateRoom("u1", "Solo Room", maxPlayers: 2, botCount: 1);
        Assert.Single(lobby.GetSnapshot().Rooms);

        var updates = lobby.RemoveUser("u1");
        Assert.Single(updates);
        Assert.Equal("removed", updates[0].Status);
        Assert.Equal(created.Room!.RoomId, updates[0].RoomId);
        Assert.Empty(lobby.GetSnapshot().OnlineUsers);
        Assert.Empty(lobby.GetSnapshot().Rooms);
    }

    [Fact]
    public void ServerTime_NowUnixNanos_ReturnsPositiveNanosecondTimestamp()
    {
        var t1 = ServerTime.NowUnixNanos();
        Assert.True(t1 > 1_700_000_000_000_000_000L);
    }
}

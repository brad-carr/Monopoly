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

    [Fact]
    public void Identify_ClampsNegativeRankAndTryGetUserWorks()
    {
        var lobby = new LobbyManager();
        Assert.False(lobby.TryGetUser("missing", out _));

        var user = lobby.Identify("u1", "  Alice  ", rank: -50);
        Assert.Equal(0, user.Rank);
        Assert.Equal("Alice", user.DisplayName);
        Assert.Null(user.RoomId);

        Assert.True(lobby.TryGetUser("u1", out var fetched));
        Assert.Equal(user, fetched);
    }

    [Fact]
    public void CreateRoom_ChecksBoundariesAndSetsHostRoomId()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Brad");

        Assert.False(lobby.CreateRoom("u1", "Neg bots", maxPlayers: 3, botCount: -1).Ok);
        var minRoom = lobby.CreateRoom("u1", "  Mini  ", maxPlayers: 2, botCount: 0, minRank: 0, preferredToken: "Boot");
        Assert.True(minRoom.Ok);
        Assert.Equal("Mini", minRoom.Room!.Name);
        Assert.Equal("waiting", minRoom.Room.Status);
        Assert.Equal("u1", minRoom.Room.HostUserId);
        Assert.Equal("Boot", minRoom.Room.Seats[0].Token);
        Assert.True(lobby.TryGetUser("u1", out var updatedHost));
        Assert.Equal(minRoom.Room.RoomId, updatedHost!.RoomId);

        var maxRoom = lobby.CreateRoom("u1", "Maxi", maxPlayers: 5, botCount: 4);
        Assert.True(maxRoom.Ok);
        Assert.Equal(5, maxRoom.Room!.Seats.Count);
    }

    [Fact]
    public void JoinRoom_HandlesMissingUnauthIdempotentAndExactMinRank()
    {
        var lobby = new LobbyManager();
        Assert.False(lobby.JoinRoom("missing", "nope").Ok);

        lobby.Identify("u1", "Brad", rank: 500);
        lobby.Identify("u2", "Exact", rank: 500);
        Assert.False(lobby.JoinRoom("u1", "missing-room").Ok);

        var created = lobby.CreateRoom("u1", "Exact Rank", maxPlayers: 3, minRank: 500);
        var roomId = created.Room!.RoomId;

        var idempotent = lobby.JoinRoom("u1", roomId);
        Assert.True(idempotent.Ok);
        Assert.Single(idempotent.Room!.Seats);

        var joined = lobby.JoinRoom("u2", roomId, preferredToken: "Iron");
        Assert.True(joined.Ok);
        Assert.Equal(2, joined.Room!.Seats.Count);
        Assert.Equal("Iron", joined.Room.Seats[1].Token);
        Assert.True(lobby.TryGetUser("u2", out var u2));
        Assert.Equal(roomId, u2!.RoomId);
    }

    [Fact]
    public void LeaveRoom_HandlesMissingAndNonHostAndClearsUserRoomId()
    {
        var lobby = new LobbyManager();
        Assert.False(lobby.LeaveRoom("u1", "missing").Ok);

        lobby.Identify("u1", "Brad");
        lobby.Identify("u2", "Alice");
        var roomId = lobby.CreateRoom("u1", "Keep Host", maxPlayers: 3).Room!.RoomId;
        lobby.JoinRoom("u2", roomId);

        var nonHostLeave = lobby.LeaveRoom("u2", roomId);
        Assert.True(nonHostLeave.Ok);
        Assert.False(nonHostLeave.Removed);
        Assert.Equal("u1", nonHostLeave.Room!.HostUserId);
        Assert.Single(nonHostLeave.Room.Seats);
        Assert.True(lobby.TryGetUser("u2", out var u2));
        Assert.Null(u2!.RoomId);
    }

    [Fact]
    public void RemoveUser_NonHostKeepsRoomAndTransfersHostOnlyWhenHostLeaves()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Brad");
        lobby.Identify("u2", "Alice");
        lobby.Identify("u3", "Charlie");

        var roomId = lobby.CreateRoom("u1", "Multi", maxPlayers: 4).Room!.RoomId;
        lobby.JoinRoom("u2", roomId);

        // u3 is not in any room
        Assert.Empty(lobby.RemoveUser("u3"));

        // u2 is non-host: host stays u1
        var afterU2 = lobby.RemoveUser("u2");
        Assert.Single(afterU2);
        Assert.Equal("u1", afterU2[0].HostUserId);
        Assert.Single(afterU2[0].Seats);
    }

    [Fact]
    public void JoinRoom_StartsCountdownWhenFull_AndLeaveRoomAbortsIt()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Brad");
        lobby.Identify("u2", "Alice");

        var created = lobby.CreateRoom("u1", "Duel", maxPlayers: 2);
        Assert.True(created.Ok);
        Assert.Null(created.Room!.StartDeadline);
        Assert.True(created.Room.Seats.Single(s => s.UserId == "u1").IsReady);

        var joined = lobby.JoinRoom("u2", created.Room.RoomId);
        Assert.True(joined.Ok);
        Assert.Null(joined.Room!.StartDeadline);

        var ready = lobby.SetPlayerReady("u2", created.Room.RoomId, true);
        Assert.NotNull(ready.Room!.StartDeadline);

        var left = lobby.LeaveRoom("u2", created.Room.RoomId);
        Assert.True(left.Ok);
        Assert.Null(left.Room!.StartDeadline);
    }

    [Fact]
    public void CreateRoom_AssignsRealisticNonConflictingBotNames()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Arthur");

        var created = lobby.CreateRoom("u1", "Named Bots", maxPlayers: 5, botCount: 4);
        Assert.True(created.Ok);

        var botNames = created.Room!.Seats.Where(s => s.IsBot).Select(s => s.DisplayName).ToList();
        Assert.Equal(4, botNames.Count);
        Assert.All(botNames, name => Assert.DoesNotMatch(@"^Bot \d+$", name));
        Assert.DoesNotContain("Arthur", botNames);
        Assert.Equal(4, botNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void SetPlayerReady_StartsCountdownOnlyWhenFullAndAllReady_AndUnreadyAbortsIt()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Brad");
        lobby.Identify("u2", "Alice");

        var created = lobby.CreateRoom("u1", "Ready Room", maxPlayers: 2);
        var roomId = created.Room!.RoomId;

        // Host is already ready; full room alone does NOT start countdown until joiner is ready
        var joined = lobby.JoinRoom("u2", roomId);
        Assert.True(joined.Ok);
        Assert.Null(joined.Room!.StartDeadline);
        Assert.True(joined.Room.Seats.Single(s => s.UserId == "u1").IsReady);
        Assert.False(joined.Room.Seats.Single(s => s.UserId == "u2").IsReady);

        // Joiner ready -> all players ready -> countdown starts
        var r2 = lobby.SetPlayerReady("u2", roomId, true);
        Assert.True(r2.Ok);
        Assert.NotNull(r2.Room!.StartDeadline);

        // One player unreadies -> countdown aborts
        var r3 = lobby.SetPlayerReady("u2", roomId, false);
        Assert.True(r3.Ok);
        Assert.Null(r3.Room!.StartDeadline);
    }

    [Fact]
    public void CreateRoom_StoresHouseRulesOnRoomSummary()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Brad");

        var created = lobby.CreateRoom(
            "u1",
            "Rules Room",
            maxPlayers: 4,
            botCount: 1,
            minRank: 0,
            auctionOnDecline: true,
            doubleGoOnLanding: true,
            freeParkingPot: false);

        Assert.True(created.Ok);
        Assert.True(created.Room!.AuctionOnDecline);
        Assert.True(created.Room.DoubleGoOnLanding);
        Assert.False(created.Room.FreeParkingPot);
    }

    [Fact]
    public void StartGame_TransitionsWaitingFullReadyRoomToInProgress()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Brad");
        lobby.Identify("u2", "Alice");

        var created = lobby.CreateRoom("u1", "Start Me", maxPlayers: 2);
        var roomId = created.Room!.RoomId;

        // Not full yet -> cannot start
        Assert.False(lobby.StartGame(roomId).Ok);

        lobby.JoinRoom("u2", roomId);
        // Full, but u2 not ready -> cannot start
        Assert.False(lobby.StartGame(roomId).Ok);

        lobby.SetPlayerReady("u2", roomId, true);
        var started = lobby.StartGame(roomId);
        Assert.True(started.Ok);
        Assert.Equal("in_progress", started.Room!.Status);
        Assert.Null(started.Room.StartDeadline);

        // Already in progress -> cannot start again
        Assert.False(lobby.StartGame(roomId).Ok);
    }

    [Fact]
    public void GetCountdownDelay_ReturnsZeroForSoloHumanWithBots()
    {
        var now = DateTimeOffset.UtcNow;
        var room = new RoomSummary(
            "r1",
            "Bots",
            "u1",
            "waiting",
            MaxPlayers: 2,
            BotCount: 1,
            MinRank: 0,
            Seats:
            [
                new RoomSeat("u1", "Brad", "🎩", IsBot: false, Connected: true, IsReady: true),
                new RoomSeat(null, "Arthur", "🤖", IsBot: true, Connected: true, IsReady: true),
            ],
            StartDeadline: now.AddSeconds(5));

        Assert.Equal(TimeSpan.Zero, LobbyManager.GetCountdownDelay(room, now));
    }

    [Fact]
    public void GetCountdownDelay_ReturnsRemainingTimeForMultipleHumans()
    {
        var now = DateTimeOffset.UtcNow;
        var room = new RoomSummary(
            "r2",
            "Humans",
            "u1",
            "waiting",
            MaxPlayers: 2,
            BotCount: 0,
            MinRank: 0,
            Seats:
            [
                new RoomSeat("u1", "Brad", "🎩", IsBot: false, Connected: true, IsReady: true),
                new RoomSeat("u2", "Alice", "🚗", IsBot: false, Connected: true, IsReady: true),
            ],
            StartDeadline: now.AddSeconds(5));

        Assert.Equal(TimeSpan.FromSeconds(5), LobbyManager.GetCountdownDelay(room, now));
        Assert.Equal(TimeSpan.Zero, LobbyManager.GetCountdownDelay(room with { StartDeadline = now.AddSeconds(-1) }, now));
        Assert.Equal(TimeSpan.Zero, LobbyManager.GetCountdownDelay(room with { StartDeadline = null }, now));
    }

    [Fact]
    public void LeaveRoom_AndDisconnect_ReassignsHostOnlyWhenHostLeaves()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Host");
        lobby.Identify("u2", "GuestA");
        lobby.Identify("u3", "GuestB");

        var created = lobby.CreateRoom("u1", "Host Test", maxPlayers: 3);
        var roomId = created.Room!.RoomId;
        lobby.JoinRoom("u2", roomId);
        lobby.JoinRoom("u3", roomId);

        // Non-host leaves -> host stays u1
        var afterGuestLeave = lobby.LeaveRoom("u2", roomId);
        Assert.True(afterGuestLeave.Ok);
        Assert.Equal("u1", afterGuestLeave.Room!.HostUserId);

        // Host leaves -> host becomes u3 (remaining human)
        var afterHostLeave = lobby.LeaveRoom("u1", roomId);
        Assert.True(afterHostLeave.Ok);
        Assert.Equal("u3", afterHostLeave.Room!.HostUserId);

        // Disconnect non-host vs host
        lobby.JoinRoom("u1", roomId);
        lobby.RemoveUser("u1");
        Assert.Equal("u3", lobby.GetSnapshot().Rooms.Single(r => r.RoomId == roomId).HostUserId);

        lobby.JoinRoom("u2", roomId);
        lobby.RemoveUser("u3");
        Assert.Equal("u2", lobby.GetSnapshot().Rooms.Single(r => r.RoomId == roomId).HostUserId);
    }

    [Fact]
    public void RoomOperations_ReturnErrorsForMissingOrInvalidState()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Alice");
        lobby.Identify("u2", "Bob");

        Assert.False(lobby.LeaveRoom("u1", "missing").Ok);
        Assert.NotEmpty(lobby.LeaveRoom("u1", "missing").Error!);

        Assert.False(lobby.SetPlayerReady("u1", "missing", true).Ok);
        Assert.NotEmpty(lobby.SetPlayerReady("u1", "missing", true).Error!);

        Assert.False(lobby.StartGame("missing").Ok);
        Assert.NotEmpty(lobby.StartGame("missing").Error!);

        var roomId = lobby.CreateRoom("u1", "Active", maxPlayers: 2).Room!.RoomId;
        Assert.False(lobby.SetPlayerReady("u2", roomId, true).Ok);
        Assert.NotEmpty(lobby.SetPlayerReady("u2", roomId, true).Error!);

        lobby.JoinRoom("u2", roomId);
        lobby.SetPlayerReady("u2", roomId, true);
        var roomAfterReady = lobby.GetSnapshot().Rooms.Single(r => r.RoomId == roomId);
        Assert.True(roomAfterReady.Seats.Single(s => s.UserId == "u1").IsReady);
        Assert.True(roomAfterReady.Seats.Single(s => s.UserId == "u2").IsReady);

        // Toggle u2 back to false -> u1 must stay true
        lobby.SetPlayerReady("u2", roomId, false);
        var roomAfterUnready = lobby.GetSnapshot().Rooms.Single(r => r.RoomId == roomId);
        Assert.True(roomAfterUnready.Seats.Single(s => s.UserId == "u1").IsReady);
        Assert.False(roomAfterUnready.Seats.Single(s => s.UserId == "u2").IsReady);

        lobby.SetPlayerReady("u2", roomId, true);
        Assert.True(lobby.StartGame(roomId).Ok);

        // Cannot join room in progress
        lobby.Identify("u3", "Charlie");
        var joinStarted = lobby.JoinRoom("u3", roomId);
        Assert.False(joinStarted.Ok);
        Assert.NotEmpty(joinStarted.Error!);
    }

    [Fact]
    public void GetSnapshot_SortsUsersAndRoomsAscending()
    {
        var lobby = new LobbyManager();
        lobby.Identify("u1", "Zara");
        lobby.Identify("u2", "Aaron");
        lobby.CreateRoom("u1", "Zulu Room", maxPlayers: 2);
        lobby.CreateRoom("u2", "Alpha Room", maxPlayers: 2);

        var snap = lobby.GetSnapshot();
        Assert.Equal(["Aaron", "Zara"], snap.OnlineUsers.Select(u => u.DisplayName).ToArray());
        Assert.Equal(["Alpha Room", "Zulu Room"], snap.Rooms.Select(r => r.Name).ToArray());
    }
}

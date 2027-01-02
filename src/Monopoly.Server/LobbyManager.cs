using System.Collections.Concurrent;

namespace Monopoly.Server;

public static class ServerTime
{
    public static long NowUnixNanos() =>
        (DateTime.UtcNow.Ticks - DateTime.UnixEpoch.Ticks) * 100L;
}

public enum RoomStatus
{
    Waiting,
    InProgress,
}

public sealed record OnlineUser(string UserId, string DisplayName, int Rank = 0, string? RoomId = null);

public sealed record RoomSeat(string? UserId, string DisplayName, string Token, bool IsBot, bool Connected, bool IsReady = false);

public sealed record RoomSummary(
    string RoomId,
    string Name,
    string HostUserId,
    string Status,
    int MaxPlayers,
    int BotCount,
    int MinRank,
    IReadOnlyList<RoomSeat> Seats,
    DateTimeOffset? StartDeadline = null,
    bool AuctionOnDecline = false,
    bool DoubleGoOnLanding = false,
    bool FreeParkingPot = true,
    int MinHumansForTimeout = 2);

public sealed record LobbySnapshotPayload(
    IReadOnlyList<OnlineUser> OnlineUsers,
    IReadOnlyList<RoomSummary> Rooms);

/// <summary>
/// Thread-safe in-memory lobby presence and room registry.
/// </summary>
public sealed class LobbyManager
{
    private readonly ConcurrentDictionary<string, OnlineUser> _users = new();
    private readonly ConcurrentDictionary<string, RoomSummary> _rooms = new();
    private readonly object _lock = new();

    public OnlineUser Identify(string userId, string displayName, int rank = 0)
    {
        var user = new OnlineUser(userId, displayName.Trim(), Math.Max(0, rank), RoomId: null);
        _users[userId] = user;
        return user;
    }

    public bool TryGetUser(string userId, out OnlineUser? user) =>
        _users.TryGetValue(userId, out user);

    public IReadOnlyList<RoomSummary> RemoveUser(string userId)
    {
        var updatedRooms = new List<RoomSummary>();
        lock (_lock)
        {
            _users.TryRemove(userId, out _);
            foreach (var (roomId, room) in _rooms.ToList())
            {
                if (room.Seats.All(s => s.UserId != userId))
                    continue;

                var remaining = room.Seats.Where(s => s.UserId != userId).ToList();
                if (remaining.Count == 0 || remaining.All(s => s.IsBot))
                {
                    _rooms.TryRemove(roomId, out _);
                    updatedRooms.Add(room with { Status = "removed", Seats = [] });
                }
                else
                {
                    var hostId = room.HostUserId == userId
                        ? remaining.First(s => !s.IsBot).UserId!
                        : room.HostUserId;
                    var updated = room with { HostUserId = hostId, Seats = remaining, StartDeadline = null };
                    _rooms[roomId] = updated;
                    updatedRooms.Add(updated);
                }
            }
        }
        return updatedRooms;
    }

    public (bool Ok, RoomSummary? Room, string? Error) CreateRoom(
        string hostUserId,
        string name,
        int maxPlayers,
        int botCount = 0,
        int minRank = 0,
        string preferredToken = "Top Hat",
        bool auctionOnDecline = false,
        bool doubleGoOnLanding = false,
        bool freeParkingPot = true,
        int minHumansForTimeout = 2)
    {
        lock (_lock)
        {
            if (!_users.TryGetValue(hostUserId, out var host))
                return (false, null, "Must identify before creating a room.");
            if (maxPlayers is < 2 or > 5)
                return (false, null, "maxPlayers must be between 2 and 5.");
            if (botCount < 0 || botCount >= maxPlayers)
                return (false, null, "botCount must leave room for at least 1 human player.");
            if (minRank < 0)
                return (false, null, "minRank cannot be negative.");

            var roomId = Guid.NewGuid().ToString("N")[..8];
            var seats = new List<RoomSeat>
            {
                new(host.UserId, host.DisplayName, preferredToken, IsBot: false, Connected: true, IsReady: true),
            };
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { host.DisplayName };
            string[] botNamePool = ["Arthur", "Beatrice", "Clara", "Edward", "Eleanor", "George", "Harriet", "Oliver", "Sophie", "Victor"];
            var availableNames = botNamePool.Where(n => !usedNames.Contains(n)).ToList();
            for (var i = 0; i < botCount; i++)
            {
                var botName = i < availableNames.Count ? availableNames[i] : $"Guest {i + 1}";
                usedNames.Add(botName);
                seats.Add(new(null, botName, $"BotToken{i + 1}", IsBot: true, Connected: true, IsReady: true));
            }

            DateTimeOffset? startDeadline = seats.Count == maxPlayers && seats.All(s => s.IsReady)
                ? DateTimeOffset.UtcNow.AddSeconds(5)
                : null;
            var room = new RoomSummary(
                RoomId: roomId,
                Name: name.Trim(),
                HostUserId: host.UserId,
                Status: "waiting",
                MaxPlayers: maxPlayers,
                BotCount: botCount,
                MinRank: minRank,
                Seats: seats,
                AuctionOnDecline: auctionOnDecline,
                DoubleGoOnLanding: doubleGoOnLanding,
                FreeParkingPot: freeParkingPot,
                StartDeadline: startDeadline,
                MinHumansForTimeout: minHumansForTimeout);

            _rooms[roomId] = room;
            _users[hostUserId] = host with { RoomId = roomId };
            return (true, room, null);
        }
    }

    public (bool Ok, RoomSummary? Room, string? Error) JoinRoom(
        string userId,
        string roomId,
        string preferredToken = "Car")
    {
        lock (_lock)
        {
            if (!_users.TryGetValue(userId, out var user))
                return (false, null, "Must identify before joining a room.");
            if (!_rooms.TryGetValue(roomId, out var room))
                return (false, null, $"Room '{roomId}' not found.");
            if (room.Status != "waiting")
                return (false, null, "Game already in progress.");
            if (user.Rank < room.MinRank)
                return (false, null, $"Minimum rank {room.MinRank} required to join this room.");
            if (room.Seats.Any(s => s.UserId == userId))
                return (true, room, null);
            if (room.Seats.Count >= room.MaxPlayers)
                return (false, null, "Room is full.");

            var updatedSeats = room.Seats.ToList();
            updatedSeats.Add(new RoomSeat(user.UserId, user.DisplayName, preferredToken, IsBot: false, Connected: true));
            var startDeadline = updatedSeats.Count >= room.MaxPlayers && updatedSeats.All(s => s.IsReady)
                ? DateTimeOffset.UtcNow.AddSeconds(5)
                : (DateTimeOffset?)null;
            var updated = room with { Seats = updatedSeats, StartDeadline = startDeadline };
            _rooms[roomId] = updated;
            _users[userId] = user with { RoomId = roomId };
            return (true, updated, null);
        }
    }

    public (bool Ok, RoomSummary? Room, bool Removed, string? Error) LeaveRoom(string userId, string roomId)
    {
        lock (_lock)
        {
            if (!_rooms.TryGetValue(roomId, out var room))
                return (false, null, false, $"Room '{roomId}' not found.");
            var remaining = room.Seats.Where(s => s.UserId != userId).ToList();
            if (_users.TryGetValue(userId, out var user) && user.RoomId == roomId)
                _users[userId] = user with { RoomId = null };

            if (remaining.Count == 0 || remaining.All(s => s.IsBot))
            {
                _rooms.TryRemove(roomId, out _);
                return (true, null, true, null);
            }

            var hostId = room.HostUserId == userId
                ? remaining.First(s => !s.IsBot).UserId!
                : room.HostUserId;
            var updated = room with { HostUserId = hostId, Seats = remaining, StartDeadline = null };
            _rooms[roomId] = updated;
            return (true, updated, false, null);
        }
    }

    public (bool Ok, RoomSummary? Room, string? Error) SetPlayerReady(string userId, string roomId, bool ready)
    {
        lock (_lock)
        {
            if (!_rooms.TryGetValue(roomId, out var room))
                return (false, null, $"Room '{roomId}' not found.");
            if (!room.Seats.Any(s => s.UserId == userId))
                return (false, null, "Not a member of this room.");

            var updatedSeats = room.Seats
                .Select(s => s.UserId == userId ? s with { IsReady = ready } : s)
                .ToList();
            var startDeadline = updatedSeats.Count >= room.MaxPlayers && updatedSeats.All(s => s.IsReady)
                ? DateTimeOffset.UtcNow.AddSeconds(5)
                : (DateTimeOffset?)null;
            var updated = room with { Seats = updatedSeats, StartDeadline = startDeadline };
            _rooms[roomId] = updated;
            return (true, updated, null);
        }
    }

    public (bool Ok, RoomSummary? Room, string? Error) StartGame(string roomId)
    {
        lock (_lock)
        {
            if (!_rooms.TryGetValue(roomId, out var room))
                return (false, null, $"Room '{roomId}' not found.");
            if (room.Status != "waiting")
                return (false, null, "Game already in progress.");
            if (room.Seats.Count < room.MaxPlayers || !room.Seats.All(s => s.IsReady))
                return (false, null, "All players must join and be ready before starting.");

            var started = room with { Status = "in_progress", StartDeadline = null };
            _rooms[roomId] = started;
            return (true, started, null);
        }
    }

    public RoomSummary? ResetRoomAfterGame(string roomId)
    {
        lock (_lock)
        {
            if (!_rooms.TryGetValue(roomId, out var room))
                return null;
            var resetSeats = room.Seats
                .Select(s => s with { IsReady = s.IsBot })
                .ToList();
            var reset = room with { Status = "waiting", StartDeadline = null, Seats = resetSeats };
            _rooms[roomId] = reset;
            return reset;
        }
    }

    public static TimeSpan GetCountdownDelay(RoomSummary room, DateTimeOffset now)
    {
        if (room.StartDeadline is not { } deadline)
            return TimeSpan.Zero;
        if (room.Seats.Count(s => !s.IsBot) <= 1)
            return TimeSpan.Zero;
        var remaining = deadline - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    public LobbySnapshotPayload GetSnapshot() =>
        new(
            OnlineUsers: _users.Values.OrderBy(u => u.DisplayName).ToList(),
            Rooms: _rooms.Values.OrderBy(r => r.Name).ToList());
}

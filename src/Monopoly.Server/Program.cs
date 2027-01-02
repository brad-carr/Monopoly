using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Monopoly.Server;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.UseWebSockets();

var lobby = new LobbyManager();
long nextUserId = 0;
var lobbySockets = new ConcurrentDictionary<string, WebSocket>();
var roomSockets = new ConcurrentDictionary<string, ConcurrentDictionary<string, WebSocket>>();
var roomCountdowns = new ConcurrentDictionary<string, CancellationTokenSource>();
var activeSessions = new ConcurrentDictionary<string, GameSession>();

void CancelRoomCountdown(string roomId)
{
    if (roomCountdowns.TryRemove(roomId, out var oldCts))
    {
        oldCts.Cancel();
        oldCts.Dispose();
    }
}

void ScheduleRoomCountdownIfNeeded(RoomSummary? room)
{
    if (room is null) return;
    CancelRoomCountdown(room.RoomId);
    if (room.StartDeadline is not { } deadline) return;

    var cts = new CancellationTokenSource();
    roomCountdowns[room.RoomId] = cts;
    var roomId = room.RoomId;
    _ = Task.Run(async () =>
    {
        try
        {
            var delay = LobbyManager.GetCountdownDelay(room, DateTimeOffset.UtcNow);
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, cts.Token);
            if (cts.IsCancellationRequested) return;
            var (ok, started, _) = lobby.StartGame(roomId);
            if (!ok || started is null) return;
            var roomMemberSockets = started.Seats
                .Where(s => s.UserId is not null && lobbySockets.ContainsKey(s.UserId))
                .Select(s => lobbySockets[s.UserId!])
                .ToList();
            await BroadcastAsync(roomMemberSockets, new
            {
                type = "initialise_game",
                serverTime = ServerTime.NowUnixNanos(),
                seq = 0,
                roomId,
                roster = started.Seats.Select(s => new
                {
                    userId = s.UserId,
                    displayName = s.DisplayName,
                    token = s.Token,
                    isBot = s.IsBot,
                }).ToList(),
                houseRules = new
                {
                    auctionOnDecline = started.AuctionOnDecline,
                    doubleGoOnLanding = started.DoubleGoOnLanding,
                    freeParkingPot = started.FreeParkingPot,
                },
            }, CancellationToken.None);
            await BroadcastAsync(lobbySockets.Values, new
            {
                type = "game_started",
                serverTime = ServerTime.NowUnixNanos(),
                roomId,
                roomName = started.Name,
                room = started,
            }, CancellationToken.None);

            var rules = new Monopoly.Core.Model.GameRules(
                AuctionOnDecline: started.AuctionOnDecline,
                DoubleGoOnLanding: started.DoubleGoOnLanding,
                FreeParkingPot: started.FreeParkingPot);
            var session = new GameSession(
                roomId,
                started.Name,
                started.Seats,
                rules,
                uid => lobbySockets.TryGetValue(uid, out var sock) ? sock : null,
                async (endedRoomId, endedRoomName, winner) =>
                {
                    activeSessions.TryRemove(endedRoomId, out _);
                    var resetRoom = lobby.ResetRoomAfterGame(endedRoomId);
                    await BroadcastAsync(lobbySockets.Values, new
                    {
                        type = "game_ended",
                        serverTime = ServerTime.NowUnixNanos(),
                        roomId = endedRoomId,
                        roomName = endedRoomName,
                        winner,
                    }, CancellationToken.None);
                    if (resetRoom is not null)
                    {
                        await BroadcastAsync(lobbySockets.Values, new
                        {
                            type = "room_updated",
                            serverTime = ServerTime.NowUnixNanos(),
                            room = resetRoom,
                        }, CancellationToken.None);
                    }
                },
                minHumansForTimeout: started.MinHumansForTimeout);
            activeSessions[roomId] = session;
            _ = Task.Run(async () =>
            {
                try { await session.RunAsync(); }
                catch { activeSessions.TryRemove(roomId, out _); }
            });
        }
        catch (OperationCanceledException) { }
        finally
        {
            roomCountdowns.TryRemove(roomId, out _);
            cts.Dispose();
        }
    });
}

static async Task SendJsonAsync(WebSocket ws, object payload, CancellationToken ct)
{
    if (ws.State != WebSocketState.Open) return;
    var json = JsonSerializer.Serialize(payload);
    await ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, endOfMessage: true, ct);
}

static async Task BroadcastAsync(IEnumerable<WebSocket> sockets, object payload, CancellationToken ct)
{
    var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
    foreach (var ws in sockets)
    {
        if (ws.State == WebSocketState.Open)
        {
            try
            {
                await ws.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
            }
            catch (WebSocketException)
            {
                // Ignore disconnected sockets during broadcast.
            }
        }
    }
}

app.MapGet("/health", () => Results.Ok(new { status = "ok", serverTime = ServerTime.NowUnixNanos() }));

app.Map("/ws/lobby", async (HttpContext ctx) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
    var userId = $"u{Interlocked.Increment(ref nextUserId)}";
    lobbySockets[userId] = ws;

    await SendJsonAsync(ws, new
    {
        type = "welcome",
        protocolVersion = "0.1.0",
        userId,
        serverTime = ServerTime.NowUnixNanos(),
    }, ctx.RequestAborted);

    var snap = lobby.GetSnapshot();
    await SendJsonAsync(ws, new
    {
        type = "lobby_snapshot",
        serverTime = ServerTime.NowUnixNanos(),
        onlineUsers = snap.OnlineUsers,
        rooms = snap.Rooms,
    }, ctx.RequestAborted);

    var buffer = new byte[8192];
    using var socketCts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, app.Lifetime.ApplicationStopping);
    try
    {
        while (ws.State == WebSocketState.Open && !socketCts.IsCancellationRequested)
        {
            var result = await ws.ReceiveAsync(buffer, socketCts.Token);
            if (result.MessageType == WebSocketMessageType.Close)
                break;

            using var doc = JsonDocument.Parse(buffer.AsMemory(0, result.Count));
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var typeProp))
                continue;

            var msgType = typeProp.GetString();
            switch (msgType)
            {
                case "identify":
                {
                    var name = root.TryGetProperty("displayName", out var d) ? d.GetString() ?? "Player" : "Player";
                    var rank = root.TryGetProperty("rank", out var r) && r.TryGetInt32(out var rv) ? rv : 0;
                    lobby.Identify(userId, name, rank);
                    await BroadcastAsync(lobbySockets.Values, new
                    {
                        type = "presence_updated",
                        serverTime = ServerTime.NowUnixNanos(),
                        onlineUsers = lobby.GetSnapshot().OnlineUsers,
                    }, ctx.RequestAborted);
                    break;
                }
                case "create_room":
                {
                    var name = root.TryGetProperty("name", out var n) ? n.GetString() ?? "Room" : "Room";
                    var maxPlayers = root.TryGetProperty("maxPlayers", out var mp) ? mp.GetInt32() : 4;
                    var botCount = root.TryGetProperty("botCount", out var bc) ? bc.GetInt32() : 0;
                    var minRank = root.TryGetProperty("minRank", out var mr) ? mr.GetInt32() : 0;
                    var auctionOnDecline = root.TryGetProperty("auctionOnDecline", out var aod) && aod.GetBoolean();
                    var doubleGoOnLanding = root.TryGetProperty("doubleGoOnLanding", out var dgol) && dgol.GetBoolean();
                    var freeParkingPot = !root.TryGetProperty("freeParkingPot", out var fpp) || fpp.GetBoolean();
                    var minHumansForTimeout = root.TryGetProperty("minHumansForTimeout", out var mh) && mh.TryGetInt32(out var mhVal) && mhVal >= 1 ? mhVal : 2;
                    var (ok, room, err) = lobby.CreateRoom(userId, name, maxPlayers, botCount, minRank, auctionOnDecline: auctionOnDecline, doubleGoOnLanding: doubleGoOnLanding, freeParkingPot: freeParkingPot, minHumansForTimeout: minHumansForTimeout);
                    if (!ok)
                    {
                        await SendJsonAsync(ws, new
                        {
                            type = "error",
                            serverTime = ServerTime.NowUnixNanos(),
                            code = "create_room_failed",
                            message = err,
                        }, ctx.RequestAborted);
                        break;
                    }
                    await BroadcastAsync(lobbySockets.Values, new
                    {
                        type = "room_updated",
                        serverTime = ServerTime.NowUnixNanos(),
                        room,
                    }, ctx.RequestAborted);
                    ScheduleRoomCountdownIfNeeded(room);
                    break;
                }
                case "spectate_room":
                {
                    var roomId = root.TryGetProperty("roomId", out var rid) ? rid.GetString() ?? "" : "";
                    if (!activeSessions.TryGetValue(roomId, out var specSession))
                    {
                        await SendJsonAsync(ws, new
                        {
                            type = "error",
                            serverTime = ServerTime.NowUnixNanos(),
                            code = "ROOM_NOT_ACTIVE",
                            message = "No active game found for this room.",
                        }, ctx.RequestAborted);
                        break;
                    }
                    specSession.AddSpectator(userId);
                    await SendJsonAsync(ws, new
                    {
                        type = "initialise_game",
                        serverTime = ServerTime.NowUnixNanos(),
                        seq = 0,
                        roomId,
                        spectating = true,
                    }, ctx.RequestAborted);
                    break;
                }
                case "join_room":
                {
                    var roomId = root.TryGetProperty("roomId", out var rid) ? rid.GetString() ?? "" : "";
                    var (ok, room, err) = lobby.JoinRoom(userId, roomId);
                    if (!ok)
                    {
                        await SendJsonAsync(ws, new
                        {
                            type = "error",
                            serverTime = ServerTime.NowUnixNanos(),
                            code = "join_room_failed",
                            message = err,
                        }, ctx.RequestAborted);
                        break;
                    }
                    ScheduleRoomCountdownIfNeeded(room);
                    await BroadcastAsync(lobbySockets.Values, new
                    {
                        type = "room_updated",
                        serverTime = ServerTime.NowUnixNanos(),
                        room,
                    }, ctx.RequestAborted);
                    ScheduleRoomCountdownIfNeeded(room);
                    break;
                }
                case "set_ready":
                {
                    var roomId = root.TryGetProperty("roomId", out var rid) ? rid.GetString() ?? "" : "";
                    var ready = !root.TryGetProperty("ready", out var rdy) || rdy.GetBoolean();
                    var (ok, room, err) = lobby.SetPlayerReady(userId, roomId, ready);
                    if (!ok)
                    {
                        await SendJsonAsync(ws, new
                        {
                            type = "error",
                            serverTime = ServerTime.NowUnixNanos(),
                            code = "set_ready_failed",
                            message = err,
                        }, ctx.RequestAborted);
                        break;
                    }
                    ScheduleRoomCountdownIfNeeded(room);
                    await BroadcastAsync(lobbySockets.Values, new
                    {
                        type = "room_updated",
                        serverTime = ServerTime.NowUnixNanos(),
                        room,
                    }, ctx.RequestAborted);
                    ScheduleRoomCountdownIfNeeded(room);
                    break;
                }
                case "leave_room":
                {
                    var roomId = root.TryGetProperty("roomId", out var rid) ? rid.GetString() ?? "" : "";
                    if (activeSessions.TryGetValue(roomId, out var activeSession))
                        activeSession.MarkUserLeft(userId);
                    var (ok, room, removed, err) = lobby.LeaveRoom(userId, roomId);
                    if (!ok)
                    {
                        await SendJsonAsync(ws, new
                        {
                            type = "error",
                            serverTime = ServerTime.NowUnixNanos(),
                            code = "leave_room_failed",
                            message = err,
                        }, ctx.RequestAborted);
                        break;
                    }
                    CancelRoomCountdown(roomId);
                    if (removed)
                    {
                        await BroadcastAsync(lobbySockets.Values, new
                        {
                            type = "room_removed",
                            serverTime = ServerTime.NowUnixNanos(),
                            roomId,
                        }, ctx.RequestAborted);
                    }
                    else
                    {
                        await BroadcastAsync(lobbySockets.Values, new
                        {
                            type = "room_updated",
                            serverTime = ServerTime.NowUnixNanos(),
                            room,
                        }, ctx.RequestAborted);
                    }
                    break;
                }
                case "send_lobby_chat":
                {
                    var text = root.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
                    var from = lobby.TryGetUser(userId, out var u) && u is not null ? u.DisplayName : "Unknown";
                    await BroadcastAsync(lobbySockets.Values, new
                    {
                        type = "lobby_chat_message",
                        serverTime = ServerTime.NowUnixNanos(),
                        userId,
                        from,
                        text,
                        timestamp = DateTimeOffset.UtcNow,
                    }, ctx.RequestAborted);
                    break;
                }
                case "player_action_response":
                {
                    var roomId = root.TryGetProperty("roomId", out var rid) ? rid.GetString() ?? "" : "";
                    var requestId = root.TryGetProperty("requestId", out var reqId) ? reqId.GetString() ?? "" : "";
                    var actionIndex = root.TryGetProperty("actionIndex", out var ai) ? ai.GetInt32() : 0;
                    Monopoly.Core.Abstractions.GameAction? explicitAction = null;
                    if (root.TryGetProperty("action", out var actEl) && actEl.ValueKind == JsonValueKind.Object)
                    {
                        var kind = actEl.TryGetProperty("kind", out var k) ? k.GetString() : null;
                        if (kind == "ProposeTrade"
                            && actEl.TryGetProperty("targetPlayerId", out var tid)
                            && Guid.TryParse(tid.GetString(), out var tGuid))
                        {
                            var offeredCash = actEl.TryGetProperty("offeredCash", out var oc) ? oc.GetInt32() : 0;
                            var requestedCash = actEl.TryGetProperty("requestedCash", out var rc) ? rc.GetInt32() : 0;
                            var offeredPos = actEl.TryGetProperty("offeredPositions", out var op) && op.ValueKind == JsonValueKind.Array
                                ? op.EnumerateArray().Select(x => x.GetInt32()).ToList()
                                : new List<int>();
                            var requestedPos = actEl.TryGetProperty("requestedPositions", out var rp) && rp.ValueKind == JsonValueKind.Array
                                ? rp.EnumerateArray().Select(x => x.GetInt32()).ToList()
                                : new List<int>();
                            explicitAction = new Monopoly.Core.Abstractions.GameAction.ProposeTrade(
                                new Monopoly.Core.Model.AccountId(tGuid),
                                offeredCash,
                                requestedCash,
                                offeredPos,
                                requestedPos);
                        }
                        else if (kind == "PlaceBid")
                        {
                            var pos = actEl.TryGetProperty("position", out var p) ? p.GetInt32() : 0;
                            var amt = actEl.TryGetProperty("amount", out var a) ? a.GetInt32() : 0;
                            explicitAction = new Monopoly.Core.Abstractions.GameAction.PlaceBid(pos, amt);
                        }
                    }
                    if (activeSessions.TryGetValue(roomId, out var session))
                        session.TrySubmitAction(requestId, actionIndex, explicitAction);
                    break;
                }
            }
        }
    }
    finally
    {
        lobbySockets.TryRemove(userId, out _);
        var updatedRooms = lobby.RemoveUser(userId);
        foreach (var room in updatedRooms)
        {
            if (room.Status == "removed")
            {
                await BroadcastAsync(lobbySockets.Values, new
                {
                    type = "room_removed",
                    serverTime = ServerTime.NowUnixNanos(),
                    roomId = room.RoomId,
                }, CancellationToken.None);
            }
            else
            {
                await BroadcastAsync(lobbySockets.Values, new
                {
                    type = "room_updated",
                    serverTime = ServerTime.NowUnixNanos(),
                    room,
                }, CancellationToken.None);
            }
        }
        await BroadcastAsync(lobbySockets.Values, new
        {
            type = "presence_updated",
            serverTime = ServerTime.NowUnixNanos(),
            onlineUsers = lobby.GetSnapshot().OnlineUsers,
        }, CancellationToken.None);
        if (ws.State == WebSocketState.Open)
            await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
    }
});

app.Map("/ws/rooms/{roomId}", async (HttpContext ctx, string roomId) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
    var connId = Guid.NewGuid().ToString("N")[..12];
    var members = roomSockets.GetOrAdd(roomId, _ => new ConcurrentDictionary<string, WebSocket>());
    members[connId] = ws;

    await SendJsonAsync(ws, new
    {
        type = "welcome",
        protocolVersion = "0.1.0",
        userId = connId,
        serverTime = ServerTime.NowUnixNanos(),
    }, ctx.RequestAborted);

    var buffer = new byte[8192];
    using var socketCts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, app.Lifetime.ApplicationStopping);
    try
    {
        while (ws.State == WebSocketState.Open && !socketCts.IsCancellationRequested)
        {
            var result = await ws.ReceiveAsync(buffer, socketCts.Token);
            if (result.MessageType == WebSocketMessageType.Close)
                break;

            using var doc = JsonDocument.Parse(buffer.AsMemory(0, result.Count));
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var typeProp))
                continue;

            var msgType = typeProp.GetString();
            switch (msgType)
            {
                case "send_room_chat":
                {
                    var text = root.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
                    await BroadcastAsync(members.Values, new
                    {
                        type = "room_chat_message",
                        serverTime = ServerTime.NowUnixNanos(),
                        from = connId,
                        text,
                        timestamp = DateTimeOffset.UtcNow,
                    }, ctx.RequestAborted);
                    break;
                }
                case "action_activity":
                {
                    var requestId = root.TryGetProperty("requestId", out var r) ? r.GetString() ?? "" : "";
                    var activity = root.TryGetProperty("activity", out var a) ? a.GetString() : null;
                    await BroadcastAsync(members.Values, new
                    {
                        type = "action_deadline_updated",
                        serverTime = ServerTime.NowUnixNanos(),
                        requestId,
                        accountId = connId,
                        expiresAt = ServerTime.NowUnixNanos() + 60_000_000_000L,
                        activity,
                    }, ctx.RequestAborted);
                    break;
                }
            }
        }
    }
    finally
    {
        members.TryRemove(connId, out _);
        if (members.IsEmpty)
            roomSockets.TryRemove(roomId, out _);
        if (ws.State == WebSocketState.Open)
            await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
    }
});

app.Lifetime.ApplicationStopping.Register(() =>
{
    var allSockets = lobbySockets.Values
        .Concat(roomSockets.Values.SelectMany(m => m.Values))
        .Where(s => s.State == WebSocketState.Open)
        .ToList();

    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
    var tasks = allSockets.Select(async s =>
    {
        try
        {
            await s.CloseAsync(WebSocketCloseStatus.EndpointUnavailable, "Server shutting down", cts.Token);
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
            // Client already disconnected or timed out during shutdown.
        }
    });
    Task.WaitAll(tasks.ToArray(), TimeSpan.FromSeconds(2));
});

app.Run();

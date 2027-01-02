using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Monopoly.Client;

/// <summary>
/// Thin WebSocket client speaking specs/asyncapi.yaml.
/// </summary>
public sealed class MonopolyWebSocketClient : IAsyncDisposable
{
    private readonly ClientWebSocket _ws = new();

    public WebSocketState State => _ws.State;

    public Task ConnectAsync(Uri endpoint, CancellationToken ct = default) =>
        _ws.ConnectAsync(endpoint, ct);

    public Task SendAsync<T>(T message, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(message);
        var bytes = Encoding.UTF8.GetBytes(json);
        return _ws.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
    }

    public Task IdentifyAsync(string displayName, string? preferredToken = null, CancellationToken ct = default) =>
        SendAsync(new { type = "identify", displayName, preferredToken }, ct);

    public Task CreateRoomAsync(
        string name,
        int maxPlayers,
        int botCount = 0,
        int minRank = 0,
        bool auctionOnDecline = false,
        bool doubleGoOnLanding = false,
        bool freeParkingPot = true,
        int minHumansForTimeout = 2,
        CancellationToken ct = default) =>
        SendAsync(new { type = "create_room", name, maxPlayers, botCount, minRank, auctionOnDecline, doubleGoOnLanding, freeParkingPot, minHumansForTimeout }, ct);

    public Task JoinRoomAsync(string roomId, string? preferredToken = null, CancellationToken ct = default) =>
        SendAsync(new { type = "join_room", roomId, preferredToken }, ct);

    public Task SpectateRoomAsync(string roomId, CancellationToken ct = default) =>
        SendAsync(new { type = "spectate_room", roomId }, ct);

    public Task LeaveRoomAsync(string roomId, CancellationToken ct = default) =>
        SendAsync(new { type = "leave_room", roomId }, ct);

    public Task SendLobbyChatAsync(string text, CancellationToken ct = default) =>
        SendAsync(new { type = "send_lobby_chat", text }, ct);

    public Task SendRoomChatAsync(string text, CancellationToken ct = default) =>
        SendAsync(new { type = "send_room_chat", text }, ct);

    public Task StartGameAsync(CancellationToken ct = default) =>
        SendAsync(new { type = "start_game" }, ct);

    public Task PlaceAuctionBidAsync(int position, int amount, CancellationToken ct = default) =>
        SendAsync(new { type = "place_auction_bid", position, amount }, ct);

    public Task SendTradeResponseAsync(string requestId, string decision, CancellationToken ct = default) =>
        SendAsync(new { type = "trade_response", requestId, decision }, ct);

    public Task SendActionActivityAsync(string requestId, string? activity = null, CancellationToken ct = default) =>
        SendAsync(new { type = "action_activity", requestId, activity }, ct);

    public async IAsyncEnumerable<JsonDocument> ReceiveAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        var buffer = new byte[8192];
        while (_ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            using var ms = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await _ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                    yield break;
                ms.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            ms.Position = 0;
            yield return await JsonDocument.ParseAsync(ms, cancellationToken: ct);
        }
    }

    public async Task CloseAsync(CancellationToken ct = default)
    {
        if (_ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            try
            {
                await _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", ct);
            }
            catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
            {
                // Server already disconnected or timed out during close handshake.
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await CloseAsync(CancellationToken.None);
        _ws.Dispose();
    }
}

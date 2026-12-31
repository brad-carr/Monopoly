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

    public async ValueTask DisposeAsync()
    {
        if (_ws.State == WebSocketState.Open)
        {
            await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
        }
        _ws.Dispose();
    }
}

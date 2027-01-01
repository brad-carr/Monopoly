using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.UseWebSockets();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Map("/ws/lobby", async (HttpContext ctx) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
    var welcome = JsonSerializer.Serialize(new
    {
        type = "welcome",
        protocolVersion = "0.1.0",
        serverTime = (DateTime.UtcNow.Ticks - DateTime.UnixEpoch.Ticks) * 100L,
    });
    await ws.SendAsync(Encoding.UTF8.GetBytes(welcome), WebSocketMessageType.Text, true, ctx.RequestAborted);
    var snapshot = JsonSerializer.Serialize(new
    {
        type = "lobby_snapshot",
        serverTime = (DateTime.UtcNow.Ticks - DateTime.UnixEpoch.Ticks) * 100L,
        onlineUsers = Array.Empty<object>(),
        rooms = Array.Empty<object>(),
    });
    await ws.SendAsync(Encoding.UTF8.GetBytes(snapshot), WebSocketMessageType.Text, true, ctx.RequestAborted);

    var buffer = new byte[4096];
    while (ws.State == WebSocketState.Open && !ctx.RequestAborted.IsCancellationRequested)
    {
        var result = await ws.ReceiveAsync(buffer, ctx.RequestAborted);
        if (result.MessageType == WebSocketMessageType.Close)
            break;
    }
    if (ws.State == WebSocketState.Open)
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", ctx.RequestAborted);
});

app.Map("/ws/rooms/{roomId}", async (HttpContext ctx, string roomId) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
    var welcome = JsonSerializer.Serialize(new
    {
        type = "welcome",
        protocolVersion = "0.1.0",
        serverTime = (DateTime.UtcNow.Ticks - DateTime.UnixEpoch.Ticks) * 100L,
    });
    await ws.SendAsync(Encoding.UTF8.GetBytes(welcome), WebSocketMessageType.Text, true, ctx.RequestAborted);
    var buffer = new byte[4096];
    while (ws.State == WebSocketState.Open && !ctx.RequestAborted.IsCancellationRequested)
    {
        var result = await ws.ReceiveAsync(buffer, ctx.RequestAborted);
        if (result.MessageType == WebSocketMessageType.Close)
            break;
    }
    if (ws.State == WebSocketState.Open)
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", ctx.RequestAborted);
});

app.Run();

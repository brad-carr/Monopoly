using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Monopoly.Core.Abstractions;
using Monopoly.Core.Players;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;

namespace Monopoly.Server;

/// <summary>
/// Hosts an authoritative <see cref="GameEngine"/> instance on the server for a started room.
/// Broadcasts every <see cref="GameEvent"/> to all room sockets and prompts individual human
/// players over their own WebSocket connection.
/// </summary>
public sealed class GameSession
{
    private readonly string _roomId;
    private readonly string _roomName;
    private readonly Func<string, WebSocket?> _getSocket;
    private readonly IReadOnlyList<RoomSeat> _seats;
    private readonly GameRules _rules;
    private readonly Func<string, string, string, Task>? _onGameEnded;
    private readonly ConcurrentDictionary<string, (TaskCompletionSource<GameAction> Tcs, IReadOnlyList<GameAction> ValidActions)> _pendingActions = new();
    private readonly ConcurrentDictionary<string, bool> _replacedUsers = new();
    private int _seq;

    public GameSession(
        string roomId,
        string roomName,
        IReadOnlyList<RoomSeat> seats,
        GameRules rules,
        Func<string, WebSocket?> getSocket,
        Func<string, string, string, Task>? onGameEnded = null)
    {
        _roomId = roomId;
        _roomName = roomName;
        _seats = seats;
        _rules = rules;
        _getSocket = getSocket;
        _onGameEnded = onGameEnded;
    }

    public string RoomId => _roomId;

    public bool TrySubmitAction(string requestId, int actionIndex)
    {
        if (_pendingActions.TryRemove(requestId, out var pending))
        {
            if (actionIndex >= 0 && actionIndex < pending.ValidActions.Count)
                return pending.Tcs.TrySetResult(pending.ValidActions[actionIndex]);
            return pending.Tcs.TrySetResult(pending.ValidActions[0]);
        }
        return false;
    }

    public async Task RunAsync(CancellationToken ct = default)
    {
        var edition = EditionLoader.Load(EditionLoader.DefaultEdition);
        var chance = new Deck(DeckType.Chance, edition.ChanceCards);
        var chest = new Deck(DeckType.CommunityChest, edition.CommunityChestCards);

        var personas = _seats.Select<RoomSeat, IPlayerPersona>(seat =>
            !seat.IsBot && seat.UserId is not null
                ? new RemotePlayerPersona(this, seat.UserId, seat.DisplayName, seat.Token)
                : new SmartBot(seat.DisplayName, seat.Token)).ToArray();

        var renderer = new WebSocketGameRenderer(this);
        var engine = new GameEngine(
            edition.Board,
            chance,
            chest,
            personas,
            new RandomDiceRoller(),
            renderer,
            rules: _rules);

        var winnerId = await engine.RunAsync(ct: ct);
        if (_onGameEnded is not null)
        {
            await _onGameEnded(_roomId, _roomName, winnerId.Value.ToString());
        }
    }

    private IEnumerable<WebSocket> GetRoomSockets()
    {
        foreach (var seat in _seats)
        {
            if (seat.UserId is null) continue;
            var ws = _getSocket(seat.UserId);
            if (ws is { State: WebSocketState.Open })
                yield return ws;
        }
    }

    private async Task BroadcastAsync(object payload, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(payload);
        var bytes = Encoding.UTF8.GetBytes(json);
        foreach (var ws in GetRoomSockets())
        {
            try
            {
                await ws.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
            }
            catch
            {
                // Ignore disconnected sockets during broadcast.
            }
        }
    }

    private static async Task SendAsync(WebSocket ws, object payload, CancellationToken ct)
    {
        if (ws.State != WebSocketState.Open) return;
        var json = JsonSerializer.Serialize(payload);
        var bytes = Encoding.UTF8.GetBytes(json);
        await ws.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
    }

    private sealed class WebSocketGameRenderer(GameSession session) : IGameRenderer
    {
        public async Task OnEventAsync(GameEvent gameEvent, GameView view, CancellationToken ct = default)
        {
            var seq = Interlocked.Increment(ref session._seq);
            object? dice = gameEvent is GameEvent.DiceRolled rolled
                ? new
                {
                    die1 = rolled.Die1,
                    die2 = rolled.Die2,
                    isDouble = rolled.IsDouble,
                    playerName = view.Players.FirstOrDefault(p => p.Id == rolled.AccountId)?.Name ?? "?",
                }
                : null;

            var summary = gameEvent switch
            {
                GameEvent.DiceRolled r => $"{view.Players.FirstOrDefault(p => p.Id == r.AccountId)?.Name ?? "?"} rolled {r.Die1}+{r.Die2}",
                GameEvent.TurnStarted t => $"Turn {t.TurnNumber}: {view.Players.FirstOrDefault(p => p.Id == t.AccountId)?.Name ?? "?"}",
                _ => gameEvent.GetType().Name,
            };

            await session.BroadcastAsync(new
            {
                type = "game_event",
                serverTime = ServerTime.NowUnixNanos(),
                roomId = session._roomId,
                seq,
                eventType = gameEvent.GetType().Name,
                summary,
                dice,
                turnNumber = view.TurnNumber,
                currentPlayerId = view.CurrentPlayerId.Value.ToString(),
                freeParkingPot = view.FreeParkingPot,
                players = view.Players.Select(p => new
                {
                    id = p.Id.Value.ToString(),
                    name = p.Name,
                    token = p.Token,
                    cash = p.Cash,
                    position = p.Position,
                    inJail = p.InJail,
                    jailTurns = p.JailTurns,
                    isBankrupt = p.IsBankrupt,
                    isBot = session._seats.Any(s => s.DisplayName == p.Name && (s.IsBot || (s.UserId is not null && session._replacedUsers.ContainsKey(s.UserId)))),
                    type = p.Type.ToString(),
                }).ToList(),
            }, ct);
        }
    }

    private sealed class RemotePlayerPersona(
        GameSession session,
        string userId,
        string name,
        string token) : IPlayerPersona
    {
        private readonly SmartBot _fallbackBot = new(name, token);
        private bool _replacedByBot;

        public string Name { get; } = name;
        public string Token { get; } = token;

        private async Task ReplaceWithBotAsync(GameView view, CancellationToken ct)
        {
            if (_replacedByBot) return;
            _replacedByBot = true;
            session._replacedUsers[userId] = true;
            var seq = Interlocked.Increment(ref session._seq);
            await session.BroadcastAsync(new
            {
                type = "game_event",
                serverTime = ServerTime.NowUnixNanos(),
                roomId = session._roomId,
                seq,
                eventType = "PlayerReplacedByBot",
                summary = $"{Name} left — replaced by bot",
                dice = (object?)null,
                turnNumber = view.TurnNumber,
                currentPlayerId = view.CurrentPlayerId.Value.ToString(),
                freeParkingPot = view.FreeParkingPot,
                players = view.Players.Select(p => new
                {
                    id = p.Id.Value.ToString(),
                    name = p.Name,
                    token = p.Token,
                    cash = p.Cash,
                    position = p.Position,
                    inJail = p.InJail,
                    jailTurns = p.JailTurns,
                    isBankrupt = p.IsBankrupt,
                    isBot = session._seats.Any(s => s.DisplayName == p.Name && (s.IsBot || (s.UserId is not null && session._replacedUsers.ContainsKey(s.UserId)))),
                    type = p.Type.ToString(),
                }).ToList(),
            }, ct);
        }

        public async Task<GameAction> ChooseActionAsync(
            GameView view,
            IReadOnlyList<GameAction> validActions,
            CancellationToken ct = default)
        {
            if (_replacedByBot)
                return await _fallbackBot.ChooseActionAsync(view, validActions, ct);

            var ws = session._getSocket(userId);
            if (ws is null || ws.State != WebSocketState.Open)
            {
                await ReplaceWithBotAsync(view, ct);
                return await _fallbackBot.ChooseActionAsync(view, validActions, ct);
            }

            var requestId = Guid.NewGuid().ToString("N");
            var tcs = new TaskCompletionSource<GameAction>(TaskCreationOptions.RunContinuationsAsynchronously);
            session._pendingActions[requestId] = (tcs, validActions);
            using var reg = ct.Register(() => tcs.TrySetCanceled(ct));

            await SendAsync(ws, new
            {
                type = "player_action_required",
                serverTime = ServerTime.NowUnixNanos(),
                roomId = session._roomId,
                requestId,
                validActions = validActions.Select(a => new
                {
                    kind = a.GetType().Name,
                    position = a switch
                    {
                        GameAction.BuyProperty x => (int?)x.Position,
                        GameAction.DeclineProperty x => x.Position,
                        GameAction.BuildHouse x => x.Position,
                        GameAction.SellHouse x => x.Position,
                        GameAction.MortgageProperty x => x.Position,
                        GameAction.UnmortgageProperty x => x.Position,
                        GameAction.PlaceBid x => x.Position,
                        GameAction.PassAuction x => x.Position,
                        _ => null,
                    },
                    amount = a switch
                    {
                        GameAction.PlaceBid x => (int?)x.Amount,
                        GameAction.PayIncomeTaxFlat x => x.Amount,
                        GameAction.PayIncomeTaxPercent x => x.Amount,
                        _ => null,
                    },
                }).ToList(),
            }, ct);

            try
            {
                return await tcs.Task;
            }
            catch
            {
                session._pendingActions.TryRemove(requestId, out _);
                await ReplaceWithBotAsync(view, ct);
                return await _fallbackBot.ChooseActionAsync(view, validActions, ct);
            }
        }
    }
}

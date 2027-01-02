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
    private readonly int _minHumansForTimeout;
    private readonly GameRules _rules;
    private readonly Func<string, string, string, Task>? _onGameEnded;
    private readonly ConcurrentDictionary<string, (TaskCompletionSource<GameAction> Tcs, IReadOnlyList<GameAction> ValidActions)> _pendingActions = new();
    private readonly ConcurrentDictionary<string, bool> _replacedUsers = new();
    private readonly ConcurrentDictionary<string, bool> _spectators = new();
    private readonly CancellationTokenSource _sessionCts = new();
    private int _seq;

    public GameSession(
        string roomId,
        string roomName,
        IReadOnlyList<RoomSeat> seats,
        GameRules rules,
        Func<string, WebSocket?> getSocket,
        Func<string, string, string, Task>? onGameEnded = null,
        int? minHumansForTimeout = null)
    {
        _roomId = roomId;
        _roomName = roomName;
        _seats = seats;
        _rules = rules;
        _getSocket = getSocket;
        _onGameEnded = onGameEnded;
        _minHumansForTimeout = minHumansForTimeout ?? MinHumansForTimeout;
    }

    public string RoomId => _roomId;

    public bool TrySubmitAction(string requestId, int actionIndex, GameAction? explicitAction = null)
    {
        if (_pendingActions.TryRemove(requestId, out var pending))
        {
            if (explicitAction is not null)
                return pending.Tcs.TrySetResult(explicitAction);
            if (actionIndex >= 0 && actionIndex < pending.ValidActions.Count)
                return pending.Tcs.TrySetResult(pending.ValidActions[actionIndex]);
            return pending.Tcs.TrySetResult(pending.ValidActions[0]);
        }
        return false;
    }

    public int SpectatorCount => _spectators.Count;

    public void AddSpectator(string userId) => _spectators[userId] = true;

    public void RemoveSpectator(string userId)
    {
        _spectators.TryRemove(userId, out _);
        if (!HasHumanInterest())
            _sessionCts.Cancel();
    }

    public bool HasHumanInterest() => HasRemainingHumans() || !_spectators.IsEmpty;

    public void MarkUserLeft(string userId)
    {
        _replacedUsers[userId] = true;
        if (!HasHumanInterest())
            _sessionCts.Cancel();
    }

    public bool HasRemainingHumans() =>
        _seats.Any(s => !s.IsBot && s.UserId is not null && !_replacedUsers.ContainsKey(s.UserId));

    public async Task RunAsync(CancellationToken ct = default)
    {
        var edition = EditionLoader.Load(EditionLoader.DefaultEdition);
        var chance = new Deck(DeckType.Chance, edition.ChanceCards, Random.Shared);
        var chest = new Deck(DeckType.CommunityChest, edition.CommunityChestCards, Random.Shared);

        var personas = _seats.Select<RoomSeat, IPlayerPersona>(seat =>
            !seat.IsBot && seat.UserId is not null
                ? new RemotePlayerPersona(this, seat.UserId, seat.DisplayName, seat.Token)
                : new SmartBot(seat.DisplayName, seat.Token)).ToArray();

        var renderer = new WebSocketGameRenderer(this, edition.CurrencySymbol);
        var engine = new GameEngine(
            edition.Board,
            chance,
            chest,
            personas,
            new RandomDiceRoller(),
            renderer,
            rules: _rules);

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _sessionCts.Token);
        AccountId winnerId;
        try
        {
            winnerId = await engine.RunAsync(ct: linkedCts.Token);
        }
        catch (OperationCanceledException) when (_sessionCts.IsCancellationRequested)
        {
            if (_onGameEnded is not null)
                await _onGameEnded(_roomId, _roomName, "No humans remaining");
            return;
        }
        if (_onGameEnded is not null)
        {
            await _onGameEnded(_roomId, _roomName, winnerId.Value.ToString());
        }
    }

    private IEnumerable<WebSocket> GetRoomSockets()
    {
        foreach (var seat in _seats)
        {
            if (seat.UserId is null || _replacedUsers.ContainsKey(seat.UserId)) continue;
            var ws = _getSocket(seat.UserId);
            if (ws is { State: WebSocketState.Open })
                yield return ws;
        }
        foreach (var specId in _spectators.Keys)
        {
            var ws = _getSocket(specId);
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

    private sealed class WebSocketGameRenderer(GameSession session, string currencySymbol) : IGameRenderer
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

            var summary = FormatEvent(gameEvent, view, currencySymbol);
            await session.BroadcastAsync(session.CreateGameEventPayload(seq, gameEvent.GetType().Name, summary, dice, view), ct);
            await Task.Delay(250, ct);
        }

        private static string FormatEvent(GameEvent gameEvent, GameView view, string ccy)
        {
            static string Name(AccountId id) => $"{{player:{id.Value}}}";
            return gameEvent switch
            {
                GameEvent.TurnStarted t => $"Turn {t.TurnNumber}: {Name(t.AccountId)}",
                GameEvent.DiceRolled r => $"{Name(r.AccountId)} rolled {r.Die1}+{r.Die2}",
                GameEvent.PlayerMoved m => $"{Name(m.AccountId)} moved to {view.Tiles[m.ToPosition].Name}" + (m.PassedGo ? " (passed Go)" : ""),
                GameEvent.PropertyPurchased pp => $"{Name(pp.AccountId)} bought {pp.TileName} ({ccy}{pp.Price})",
                GameEvent.PropertyDeclined pd => $"{Name(pd.AccountId)} declined {pd.TileName}",
                GameEvent.RentPaid rp => $"{Name(rp.FromPlayerId)} paid {ccy}{rp.Amount} rent to {Name(rp.ToPlayerId)}",
                GameEvent.TaxPaid tp => $"{Name(tp.AccountId)} paid {ccy}{tp.Amount} tax",
                GameEvent.CardDrawn cd => $"{Name(cd.AccountId)} drew {cd.Deck}: {cd.Text}",
                GameEvent.SentToJail sj => $"{Name(sj.AccountId)} sent to Jail",
                GameEvent.ReleasedFromJail rj => $"{Name(rj.AccountId)} released from Jail ({rj.Reason})",
                GameEvent.HouseBuilt hb => $"{Name(hb.AccountId)} built on {hb.TileName} ({hb.NewHouseCount})",
                GameEvent.HouseSold hs => $"{Name(hs.AccountId)} sold house on {hs.TileName}",
                GameEvent.PropertyMortgaged pm => $"{Name(pm.AccountId)} mortgaged {pm.TileName}",
                GameEvent.PropertyUnmortgaged pu => $"{Name(pu.AccountId)} unmortgaged {pu.TileName}",
                GameEvent.AuctionStarted a => $"Auction started on {a.TileName}",
                GameEvent.BidPlaced b => $"{Name(b.AccountId)} bid {ccy}{b.Amount} on {view.Tiles[b.Position].Name}",
                GameEvent.AuctionWon aw => $"{Name(aw.WinnerId)} won {aw.TileName} for {ccy}{aw.Amount}",
                GameEvent.AuctionNoSale an => $"No sale for {an.TileName}",
                GameEvent.FreeParkingCollected fp => $"{Name(fp.AccountId)} collected {ccy}{fp.Amount} from Free Parking",
                GameEvent.TradeAccepted ta => FormatTradeAccepted(ta, view, ccy, Name),
                GameEvent.TradeRejected tr => $"{Name(tr.ToPlayerId)} rejected trade from {Name(tr.FromPlayerId)}",
                _ => gameEvent.GetType().Name,
            };
        }

        private static string FormatTradeAccepted(
            GameEvent.TradeAccepted ta,
            GameView view,
            string ccy,
            Func<AccountId, string> name)
        {
            var offered = new List<string>();
            if (ta.OfferedCash > 0) offered.Add($"{ccy}{ta.OfferedCash}");
            if (ta.OfferedPositions is { Count: > 0 })
                offered.AddRange(ta.OfferedPositions.Select(p => view.Tiles[p].Name));

            var requested = new List<string>();
            if (ta.RequestedCash > 0) requested.Add($"{ccy}{ta.RequestedCash}");
            if (ta.RequestedPositions is { Count: > 0 })
                requested.AddRange(ta.RequestedPositions.Select(p => view.Tiles[p].Name));

            var offeredText = offered.Count > 0 ? string.Join(", ", offered) : "nothing";
            var requestedText = requested.Count > 0 ? string.Join(", ", requested) : "nothing";
            return $"{name(ta.ToPlayerId)} accepted trade from {name(ta.FromPlayerId)} ({offeredText} for {requestedText})";
        }
    }

    private object CreateGameEventPayload(int seq, string eventType, string summary, object? dice, GameView view)
    {
        var playerSeats = view.Players.Where(p => p.Type == AccountType.Player).ToList();
        return new
        {
            type = "game_event",
            serverTime = ServerTime.NowUnixNanos(),
            roomId = _roomId,
            seq,
            eventType,
            summary,
            dice,
            turnNumber = view.TurnNumber,
            currentPlayerId = view.CurrentPlayerId.Value.ToString(),
            freeParkingPot = view.FreeParkingPot,
            players = view.Players.Select(p =>
            {
                var seatIdx = playerSeats.IndexOf(p);
                var seat = seatIdx >= 0 && seatIdx < _seats.Count ? _seats[seatIdx] : null;
                return new
                {
                    id = p.Id.Value.ToString(),
                    userId = seat?.UserId,
                    name = p.Name,
                    token = p.Token,
                    cash = p.Cash,
                    position = p.Position,
                    inJail = p.InJail,
                    jailTurns = p.JailTurns,
                    isBankrupt = p.IsBankrupt,
                    isBot = seat is not null && (seat.IsBot || (seat.UserId is not null && _replacedUsers.ContainsKey(seat.UserId))),
                    type = p.Type.ToString(),
                };
            }).ToList(),
            properties = view.Properties.Select(pr => new
            {
                position = pr.Position,
                ownerId = pr.OwnerId?.Value.ToString(),
                houses = pr.Houses,
                isMortgaged = pr.IsMortgaged,
            }).ToList(),
        };
    }

    public static TimeSpan ActionTimeout { get; set; } = TimeSpan.FromSeconds(60);
    public static int MinHumansForTimeout { get; set; } = 2;

    public bool ShouldEnforceTimeout() =>
        _seats.Count(s => !s.IsBot && s.UserId is not null && !_replacedUsers.ContainsKey(s.UserId)) >= _minHumansForTimeout;

    public static string DescribePendingAction(IReadOnlyList<GameAction> validActions)
    {
        if (validActions.Any(a => a is GameAction.AcceptTrade or GameAction.RejectTrade))
            return "responding to trade";
        if (validActions.Any(a => a is GameAction.PlaceBid or GameAction.PassAuction))
            return "bidding in auction";
        if (validActions.Any(a => a is GameAction.BuyProperty))
            return "deciding to buy";
        if (validActions.Any(a => a is GameAction.RollForJailDouble or GameAction.PayJailFine or GameAction.UseGetOutOfJailFreeCard))
            return "deciding jail move";
        if (validActions.Any(a => a is GameAction.PayIncomeTaxFlat or GameAction.PayIncomeTaxPercent))
            return "choosing income tax";
        if (validActions.Any(a => a is GameAction.DeclareBankruptcy { Shortfall: > 0 }))
            return "raising funds";
        if (validActions.Any(a => a is GameAction.EndTurnManagement))
            return "taking turn";
        return "thinking";
    }

    public static IPlayerPersona CreateRandomBot(string name, string token) => Random.Shared.Next(3) switch
    {
        0 => new SmartBot(name, token),
        1 => new AlwaysBuyBot(name, token),
        _ => new CautiousBot(name, token),
    };

    private sealed class RemotePlayerPersona(
        GameSession session,
        string userId,
        string name,
        string token) : IPlayerPersona
    {
        private readonly IPlayerPersona _fallbackBot = CreateRandomBot(name, token);
        private bool _replacedByBot;

        public string Name { get; } = name;
        public string Token { get; } = token;

        private async Task ReplaceWithBotAsync(GameView view, CancellationToken ct, bool timedOut = false)
        {
            if (_replacedByBot) return;
            _replacedByBot = true;
            if (timedOut)
                session.AddSpectator(userId);
            session._replacedUsers[userId] = true;
            var seq = Interlocked.Increment(ref session._seq);
            var msg = timedOut
                ? $"{Name} timed out — evicted & replaced by 🤖"
                : $"{Name} left — replaced by 🤖";
            await session.BroadcastAsync(
                session.CreateGameEventPayload(seq, "PlayerReplacedByBot", msg, null, view),
                ct);
        }

        public async Task<GameAction> ChooseActionAsync(
            GameView view,
            IReadOnlyList<GameAction> validActions,
            CancellationToken ct = default)
        {
            if (_replacedByBot || session._replacedUsers.ContainsKey(userId))
            {
                await ReplaceWithBotAsync(view, ct);
                return await _fallbackBot.ChooseActionAsync(view, validActions, ct);
            }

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

            var enforceTimeout = session.ShouldEnforceTimeout();
            long? expiresAt = enforceTimeout
                ? ServerTime.NowUnixNanos() + (long)(ActionTimeout.TotalMilliseconds * 1_000_000)
                : null;
            var activity = DescribePendingAction(validActions);
            var waitSeq = Interlocked.Increment(ref session._seq);
            var actingAccountId = view.Players.FirstOrDefault(p => p.Name == Name)?.Id ?? view.CurrentPlayerId;
            await session.BroadcastAsync(
                new
                {
                    type = "game_event",
                    serverTime = ServerTime.NowUnixNanos(),
                    seq = waitSeq,
                    roomId = session._roomId,
                    eventType = "WaitingForPlayer",
                    summary = $"Waiting for {{player:{actingAccountId.Value}}} — {activity}",
                    expiresAt,
                },
                ct);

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
                    fromPlayerId = a switch
                    {
                        GameAction.AcceptTrade x => x.FromPlayerId?.Value.ToString(),
                        GameAction.RejectTrade x => x.FromPlayerId?.Value.ToString(),
                        _ => null,
                    },
                    offeredCash = a switch
                    {
                        GameAction.AcceptTrade x => (int?)x.OfferedCash,
                        GameAction.RejectTrade x => x.OfferedCash,
                        _ => null,
                    },
                    requestedCash = a switch
                    {
                        GameAction.AcceptTrade x => (int?)x.RequestedCash,
                        GameAction.RejectTrade x => x.RequestedCash,
                        _ => null,
                    },
                    offeredPositions = a switch
                    {
                        GameAction.AcceptTrade x => x.OfferedPositions,
                        GameAction.RejectTrade x => x.OfferedPositions,
                        _ => null,
                    },
                    requestedPositions = a switch
                    {
                        GameAction.AcceptTrade x => x.RequestedPositions,
                        GameAction.RejectTrade x => x.RequestedPositions,
                        _ => null,
                    },
                }).ToList(),
            }, ct);

            try
            {
                return enforceTimeout
                    ? await tcs.Task.WaitAsync(ActionTimeout, ct)
                    : await tcs.Task.WaitAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                session._pendingActions.TryRemove(requestId, out _);
                throw;
            }
            catch
            {
                session._pendingActions.TryRemove(requestId, out _);
                await ReplaceWithBotAsync(view, ct, timedOut: true);
                return await _fallbackBot.ChooseActionAsync(view, validActions, ct);
            }
        }
    }
}

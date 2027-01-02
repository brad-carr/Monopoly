using System.Text.Json;
using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Model;

namespace Monopoly.Tui;

/// <summary>
/// Translates server WebSocket game messages (<c>initialise_game</c>, <c>game_event</c>,
/// <c>player_action_required</c>, <c>game_ended</c>) into the core <see cref="GameView"/> /
/// <see cref="GameAction"/> contracts used by the TUI.
/// </summary>
public sealed class OnlineGameAdapter
{
    private readonly Func<EditionData> _loadEdition;
    private readonly Action<GameView, string?, (int Die1, int Die2, bool IsDouble, string PlayerName)?> _updateBoard;
    private readonly Action<string, string, int> _sendActionResponse;
    private readonly Action<string, string, int, GameAction>? _sendExplicitAction;
    private readonly Action<GameView, IReadOnlyList<GameAction>, Action<GameAction>> _showActionPrompt;
    private readonly Action? _onGameStarted;
    private readonly Action? _onGameEnded;
    private readonly Action<string>? _onTradeRejected;
    private readonly Action<string>? _onTradeAccepted;
    private readonly Action<string, DateTimeOffset?>? _onPendingActivity;
    private readonly Func<string?>? _getLocalUserId;

    public OnlineGameAdapter(
        Func<EditionData> loadEdition,
        Action<GameView, string?, (int Die1, int Die2, bool IsDouble, string PlayerName)?> updateBoard,
        Action<string, string, int> sendActionResponse,
        Action<GameView, IReadOnlyList<GameAction>, Action<GameAction>> showActionPrompt,
        Action? onGameStarted = null,
        Action? onGameEnded = null,
        Action<string, string, int, GameAction>? sendExplicitAction = null,
        Action<string>? onTradeRejected = null,
        Func<string?>? getLocalUserId = null,
        Action<string>? onTradeAccepted = null,
        Action<string, DateTimeOffset?>? onPendingActivity = null)
    {
        _loadEdition = loadEdition;
        _updateBoard = updateBoard;
        _sendActionResponse = sendActionResponse;
        _showActionPrompt = showActionPrompt;
        _onGameStarted = onGameStarted;
        _onGameEnded = onGameEnded;
        _sendExplicitAction = sendExplicitAction;
        _onTradeRejected = onTradeRejected;
        _getLocalUserId = getLocalUserId;
        _onTradeAccepted = onTradeAccepted;
        _onPendingActivity = onPendingActivity;
    }

    public GameView? LastView { get; private set; }
    public string? ActiveRequestId { get; private set; }
    public (int Die1, int Die2, bool IsDouble, string PlayerName)? LastDice { get; private set; }
    private string? _lastPendingActivity;
    private Dictionary<string, string>? _cachedPlayerNames;

    public void HandleInitialiseGame()
    {
        LastDice = null;
        _cachedPlayerNames = null;
        var ed = _loadEdition();
        var props = ed.Board.Tiles
            .Select(tl => new PropertySnapshot(tl.Position, null, 0, false))
            .ToList();
        var view = new GameView(0, AccountId.Bank, ed.Board.Tiles, [], props, 32, 12);
        LastView = view;
        _onGameStarted?.Invoke();
        _updateBoard(view, "Starting online game...", null);
    }

    public void HandleGameEvent(JsonElement root)
    {
        var turnNumber = root.TryGetProperty("turnNumber", out var tn) ? tn.GetInt32() : 0;
        var summary = root.TryGetProperty("summary", out var sm) ? sm.GetString() : null;
        var currentIdStr = root.TryGetProperty("currentPlayerId", out var cid) ? cid.GetString() : null;
        var currentPlayerId = Guid.TryParse(currentIdStr, out var cGuid) ? new AccountId(cGuid) : AccountId.Bank;

        var eventType = root.TryGetProperty("eventType", out var et) ? et.GetString() : null;
        if (eventType == "TurnStarted")
            LastDice = null;

        if (root.TryGetProperty("dice", out var diceEl) && diceEl.ValueKind == JsonValueKind.Object)
        {
            LastDice = (
                diceEl.GetProperty("die1").GetInt32(),
                diceEl.GetProperty("die2").GetInt32(),
                diceEl.GetProperty("isDouble").GetBoolean(),
                diceEl.GetProperty("playerName").GetString() ?? "?");
        }

        var onlinePlayers = new List<AccountSnapshot>();
        if (root.TryGetProperty("players", out var pls) && pls.ValueKind == JsonValueKind.Array)
        {
            foreach (var pEl in pls.EnumerateArray())
            {
                var pid = Guid.TryParse(pEl.GetProperty("id").GetString(), out var pGuid)
                    ? new AccountId(pGuid)
                    : new AccountId(Guid.NewGuid());
                var pType = Enum.TryParse<AccountType>(pEl.GetProperty("type").GetString(), out var pt)
                    ? pt
                    : AccountType.Player;
                var isBot = pEl.TryGetProperty("isBot", out var ib) && ib.GetBoolean();
                var seatUserId = pEl.TryGetProperty("userId", out var suid) ? suid.GetString() : null;
                var localUserId = _getLocalUserId?.Invoke();
                if (localUserId is not null && seatUserId == localUserId)
                    BoardView.LocalPlayerId = pid;
                var pName = pEl.GetProperty("name").GetString() ?? "?";
                if (isBot) pName = $"{pName} 🤖";

                onlinePlayers.Add(new AccountSnapshot(
                    pid,
                    pName,
                    pEl.GetProperty("token").GetString() ?? "",
                    pEl.GetProperty("cash").GetInt32(),
                    pEl.GetProperty("position").GetInt32(),
                    pEl.GetProperty("inJail").GetBoolean(),
                    pEl.GetProperty("jailTurns").GetInt32(),
                    0,
                    pEl.GetProperty("isBankrupt").GetBoolean(),
                    [],
                    Type: pType));
            }
        }

        var onlineProps = new List<PropertySnapshot>();
        if (root.TryGetProperty("properties", out var prEl) && prEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var propEl in prEl.EnumerateArray())
            {
                var ownerStr = propEl.TryGetProperty("ownerId", out var oEl) && oEl.ValueKind == JsonValueKind.String
                    ? oEl.GetString()
                    : null;
                AccountId? ownerId = Guid.TryParse(ownerStr, out var oGuid) ? new AccountId(oGuid) : null;
                onlineProps.Add(new PropertySnapshot(
                    propEl.GetProperty("position").GetInt32(),
                    ownerId,
                    propEl.GetProperty("houses").GetInt32(),
                    propEl.GetProperty("isMortgaged").GetBoolean()));
            }
        }

        var ed = _loadEdition();
        var props = onlineProps.Count > 0
            ? onlineProps
            : ed.Board.Tiles.Select(tl => new PropertySnapshot(tl.Position, null, 0, false)).ToList();
        var playersWithOwned = onlinePlayers
            .Select(p => p with { OwnedPositions = props.Where(pr => pr.OwnerId == p.Id).Select(pr => pr.Position).ToList() })
            .ToList();

        if (summary is not null)
        {
            if (_cachedPlayerNames is null && playersWithOwned.Count > 0)
            {
                var nameCounts = playersWithOwned
                    .Select(p => p.Name.EndsWith(" 🤖", StringComparison.Ordinal) ? p.Name[..^" 🤖".Length] : p.Name)
                    .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

                _cachedPlayerNames = playersWithOwned.ToDictionary(
                    p => p.Id.Value.ToString(),
                    p =>
                    {
                        var cleanName = p.Name.EndsWith(" 🤖", StringComparison.Ordinal)
                            ? p.Name[..^" 🤖".Length]
                            : p.Name;
                        var isDuplicate = nameCounts.GetValueOrDefault(cleanName, 0) > 1;
                        return isDuplicate && BoardView.LocalPlayerId.HasValue && p.Id == BoardView.LocalPlayerId.Value
                            ? $"{cleanName} (me)"
                            : cleanName;
                    },
                    StringComparer.OrdinalIgnoreCase);
            }
            summary = MessageRenderer.Render(summary, ed.CurrencySymbol, playerNames: _cachedPlayerNames);
            if (eventType == "WaitingForPlayer")
            {
                DateTimeOffset? expiresAt = root.TryGetProperty("expiresAt", out var expEl)
                    && expEl.ValueKind == JsonValueKind.Number
                    && expEl.TryGetInt64(out var unixNanos)
                    ? DateTimeOffset.FromUnixTimeMilliseconds(unixNanos / 1_000_000)
                    : null;
                _lastPendingActivity = summary;
                _onPendingActivity?.Invoke(summary, expiresAt);
                return;
            }
            if (eventType == "TradeRejected")
                _onTradeRejected?.Invoke(summary);
            else if (eventType == "TradeAccepted")
                _onTradeAccepted?.Invoke(summary);
        }

        var view = new GameView(turnNumber, currentPlayerId, ed.Board.Tiles, playersWithOwned, props, 32, 12);
        LastView = view;
        _updateBoard(view, summary, LastDice);
    }

    public void HandleActionDeadlineUpdated(JsonElement root)
    {
        DateTimeOffset? expiresAt = root.TryGetProperty("expiresAt", out var expEl)
            && expEl.ValueKind == JsonValueKind.Number
            && expEl.TryGetInt64(out var unixNanos)
            ? DateTimeOffset.FromUnixTimeMilliseconds(unixNanos / 1_000_000)
            : null;
        var activity = root.TryGetProperty("activity", out var actEl) && actEl.ValueKind == JsonValueKind.String
            ? actEl.GetString()
            : null;
        var label = !string.IsNullOrWhiteSpace(activity)
            ? activity
            : _lastPendingActivity;
        if (!string.IsNullOrWhiteSpace(label))
        {
            _lastPendingActivity = label;
            _onPendingActivity?.Invoke(label, expiresAt);
        }
    }

    public void HandleActionRequired(JsonElement root)
    {
        var viewForPrompt = LastView;
        if (viewForPrompt is null) return;

        var roomId = root.TryGetProperty("roomId", out var arid) ? arid.GetString() ?? "" : "";
        var requestId = root.TryGetProperty("requestId", out var reqId) ? reqId.GetString() ?? "" : "";

        var parsedActions = new List<GameAction>();
        if (root.TryGetProperty("validActions", out var vaEl) && vaEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var aEl in vaEl.EnumerateArray())
            {
                var kind = aEl.TryGetProperty("kind", out var k) ? k.GetString() ?? "EndTurn" : "EndTurn";
                var pos = aEl.TryGetProperty("position", out var pEl) && pEl.ValueKind == JsonValueKind.Number
                    ? pEl.GetInt32()
                    : (int?)null;
                var amt = aEl.TryGetProperty("amount", out var amEl) && amEl.ValueKind == JsonValueKind.Number
                    ? amEl.GetInt32()
                    : (int?)null;
                var fromIdStr = aEl.TryGetProperty("fromPlayerId", out var fpEl) && fpEl.ValueKind == JsonValueKind.String
                    ? fpEl.GetString()
                    : null;
                AccountId? fromPlayerId = Guid.TryParse(fromIdStr, out var fGuid) ? new AccountId(fGuid) : null;
                var offeredCash = aEl.TryGetProperty("offeredCash", out var ocEl) && ocEl.ValueKind == JsonValueKind.Number
                    ? ocEl.GetInt32()
                    : 0;
                var requestedCash = aEl.TryGetProperty("requestedCash", out var rcEl) && rcEl.ValueKind == JsonValueKind.Number
                    ? rcEl.GetInt32()
                    : 0;
                IReadOnlyList<int>? offeredPositions = aEl.TryGetProperty("offeredPositions", out var opEl) && opEl.ValueKind == JsonValueKind.Array
                    ? opEl.EnumerateArray().Select(x => x.GetInt32()).ToList()
                    : null;
                IReadOnlyList<int>? requestedPositions = aEl.TryGetProperty("requestedPositions", out var rpEl) && rpEl.ValueKind == JsonValueKind.Array
                    ? rpEl.EnumerateArray().Select(x => x.GetInt32()).ToList()
                    : null;
                parsedActions.Add(OnlineActionFormatter.ParseAction(
                    kind, pos, amt, fromPlayerId, offeredCash, requestedCash, offeredPositions, requestedPositions));
            }
        }

        if (parsedActions.Count == 0) return;

        ActiveRequestId = requestId;
        _showActionPrompt(viewForPrompt, parsedActions, action =>
        {
            if (ActiveRequestId == requestId)
                ActiveRequestId = null;
            var idx = parsedActions.IndexOf(action);
            var safeIdx = idx >= 0 ? idx : 0;
            if (_sendExplicitAction is not null)
                _sendExplicitAction(roomId, requestId, safeIdx, action);
            else
                _sendActionResponse(roomId, requestId, safeIdx);
        });
    }

    public void HandleGameEnded() => _onGameEnded?.Invoke();
}

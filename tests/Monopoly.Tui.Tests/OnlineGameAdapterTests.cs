using System.Text.Json;
using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Model;
using Monopoly.Tui;

namespace Monopoly.Tui.Tests;

public sealed class OnlineGameAdapterTests
{
    private static readonly EditionData Uk = EditionLoader.Load("uk");

    private static JsonElement ParseJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    [Fact]
    public void HandleInitialiseGame_ResetsDiceInitialisesViewAndFiresCallbacks()
    {
        GameView? seenView = null;
        string? seenSummary = null;
        (int, int, bool, string)? seenDice = (1, 2, false, "old");
        var started = false;

        var adapter = new OnlineGameAdapter(
            () => Uk,
            (v, s, d) => { seenView = v; seenSummary = s; seenDice = d; },
            (_, _, _) => { },
            (_, _, _) => { },
            onGameStarted: () => started = true);

        adapter.HandleInitialiseGame();

        Assert.True(started);
        Assert.NotNull(seenView);
        Assert.Equal(40, seenView!.Tiles.Count);
        Assert.Equal(40, seenView.Properties.Count);
        Assert.Equal(0, seenView.TurnNumber);
        Assert.Equal("Starting online game...", seenSummary);
        Assert.Null(seenDice);
        Assert.Null(adapter.LastDice);
    }

    [Fact]
    public void HandleGameEvent_UpdatesDicePlayersBotIconAndOwnership()
    {
        var pId = Guid.NewGuid();
        GameView? seenView = null;
        string? seenSummary = null;
        (int Die1, int Die2, bool IsDouble, string PlayerName)? seenDice = null;

        var adapter = new OnlineGameAdapter(
            () => Uk,
            (v, s, d) => { seenView = v; seenSummary = s; seenDice = d; },
            (_, _, _) => { },
            (_, _, _) => { });

        var payload = ParseJson($$"""
        {
          "turnNumber": 3,
          "currentPlayerId": "{{pId}}",
          "eventType": "DiceRolled",
          "summary": "Arthur rolled 3+3",
          "dice": { "die1": 3, "die2": 3, "isDouble": true, "playerName": "Arthur" },
          "players": [
            {
              "id": "{{pId}}",
              "name": "Arthur",
              "token": "Car",
              "cash": 1400,
              "position": 6,
              "inJail": false,
              "jailTurns": 0,
              "isBankrupt": false,
              "isBot": true,
              "type": "Player"
            }
          ],
          "properties": [
            { "position": 6, "ownerId": "{{pId}}", "houses": 1, "isMortgaged": false }
          ]
        }
        """);

        adapter.HandleGameEvent(payload);

        Assert.NotNull(seenView);
        Assert.Equal(3, seenView!.TurnNumber);
        Assert.Equal(new AccountId(pId), seenView.CurrentPlayerId);
        Assert.Equal("Arthur rolled 3+3", seenSummary);
        Assert.Equal((3, 3, true, "Arthur"), seenDice);

        var player = Assert.Single(seenView.Players);
        Assert.Equal("Arthur 🤖", player.Name);
        Assert.Equal(1400, player.Cash);
        Assert.Equal([6], player.OwnedPositions);
        Assert.Equal(1, Assert.Single(seenView.Properties).Houses);
    }

    [Fact]
    public void HandleGameEvent_TurnStarted_ClearsPreviousDice()
    {
        var adapter = new OnlineGameAdapter(
            () => Uk,
            (_, _, _) => { },
            (_, _, _) => { },
            (_, _, _) => { });

        adapter.HandleGameEvent(ParseJson("""
        {
          "eventType": "DiceRolled",
          "dice": { "die1": 4, "die2": 2, "isDouble": false, "playerName": "Brad" }
        }
        """));
        Assert.NotNull(adapter.LastDice);

        adapter.HandleGameEvent(ParseJson("""{ "eventType": "TurnStarted" }"""));
        Assert.Null(adapter.LastDice);
    }

    [Fact]
    public void HandleActionRequired_DispatchesChosenActionIndex()
    {
        string? sentRoom = null;
        string? sentReq = null;
        int? sentIndex = null;

        var adapter = new OnlineGameAdapter(
            () => Uk,
            (_, _, _) => { },
            (rid, req, idx) => { sentRoom = rid; sentReq = req; sentIndex = idx; },
            (_, actions, choose) => choose(actions[1]));

        adapter.HandleInitialiseGame();
        adapter.HandleActionRequired(ParseJson("""
        {
          "roomId": "r1",
          "requestId": "req1",
          "validActions": [
            { "kind": "BuyProperty", "position": 6 },
            { "kind": "DeclineProperty", "position": 6 }
          ]
        }
        """));

        Assert.Equal("r1", sentRoom);
        Assert.Equal("req1", sentReq);
        Assert.Equal(1, sentIndex);
    }

    [Fact]
    public void HandleActionRequired_WithoutViewOrActions_DoesNotSend()
    {
        var sent = false;
        var adapter = new OnlineGameAdapter(
            () => Uk,
            (_, _, _) => { },
            (_, _, _) => sent = true,
            (_, _, _) => { });

        adapter.HandleActionRequired(ParseJson("""{ "roomId": "r1", "requestId": "req1", "validActions": [{ "kind": "BuyProperty", "position": 6 }] }"""));
        Assert.False(sent);

        adapter.HandleInitialiseGame();
        adapter.HandleActionRequired(ParseJson("""{ "roomId": "r1", "requestId": "req1", "validActions": [] }"""));
        Assert.False(sent);
    }

    [Fact]
    public void HandleGameEnded_InvokesCallback()
    {
        var ended = false;
        var adapter = new OnlineGameAdapter(
            () => Uk,
            (_, _, _) => { },
            (_, _, _) => { },
            (_, _, _) => { },
            onGameEnded: () => ended = true);

        adapter.HandleGameEnded();
        Assert.True(ended);
    }

    [Fact]
    public void HandleGameEvent_FallbackBranches_HandleMissingAndInvalidFields()
    {
        GameView? seenView = null;
        string? seenSummary = null;
        (int Die1, int Die2, bool IsDouble, string PlayerName)? seenDice = null;

        var adapter = new OnlineGameAdapter(
            () => Uk,
            (v, s, d) => { seenView = v; seenSummary = s; seenDice = d; },
            (_, _, _) => { },
            (_, _, _) => { });

        adapter.HandleGameEvent(ParseJson("""
        {
          "turnNumber": 2,
          "currentPlayerId": "not-a-guid",
          "dice": { "die1": 2, "die2": 5, "isDouble": false, "playerName": null },
          "players": [
            {
              "id": "bad-guid",
              "name": null,
              "token": null,
              "cash": 1000,
              "position": 1,
              "inJail": true,
              "jailTurns": 2,
              "isBankrupt": true,
              "isBot": false,
              "type": "NotAType"
            }
          ],
          "properties": [
            { "position": 1, "ownerId": null, "houses": 0, "isMortgaged": true },
            { "position": 2, "ownerId": "bad-guid", "houses": 2, "isMortgaged": false }
          ]
        }
        """));

        Assert.NotNull(seenView);
        Assert.Equal(2, seenView!.TurnNumber);
        Assert.Equal(AccountId.Bank, seenView.CurrentPlayerId);
        Assert.Null(seenSummary);
        Assert.Equal((2, 5, false, "?"), seenDice);

        var p = Assert.Single(seenView.Players);
        Assert.Equal("?", p.Name);
        Assert.Equal("", p.Token);
        Assert.Equal(AccountType.Player, p.Type);
        Assert.True(p.InJail);
        Assert.Equal(2, p.JailTurns);
        Assert.True(p.IsBankrupt);
        Assert.Empty(p.OwnedPositions);

        Assert.Equal(2, seenView.Properties.Count);
        Assert.Null(seenView.Properties[0].OwnerId);
        Assert.True(seenView.Properties[0].IsMortgaged);
        Assert.Null(seenView.Properties[1].OwnerId);
        Assert.Equal(2, seenView.Properties[1].Houses);
    }

    [Fact]
    public void HandleActionRequired_HandlesMissingFieldsAndAmountAndOutOfRangeIndex()
    {
        string? sentRoom = null;
        string? sentReq = null;
        int? sentIndex = null;
        IReadOnlyList<GameAction>? seenActions = null;

        var adapter = new OnlineGameAdapter(
            () => Uk,
            (_, _, _) => { },
            (rid, req, idx) => { sentRoom = rid; sentReq = req; sentIndex = idx; },
            (_, actions, choose) =>
            {
                seenActions = actions;
                choose(new GameAction.PassAuction(99)); // not in list -> fallback to 0
            });

        adapter.HandleInitialiseGame();
        adapter.HandleActionRequired(ParseJson("""
        {
          "validActions": [
            { "kind": "PlaceBid", "position": 6, "amount": 150 },
            { }
          ]
        }
        """));

        Assert.Equal("", sentRoom);
        Assert.Equal("", sentReq);
        Assert.Equal(0, sentIndex);
        Assert.NotNull(seenActions);
        Assert.Equal(new GameAction.PlaceBid(6, 150), seenActions![0]);
        Assert.Equal(new GameAction.EndTurnManagement(), seenActions[1]);
    }

    [Fact]
    public void HandleGameEvent_ResolvesPlayerPlaceholders_DistinguishingDuplicateNamesWithMe()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        string? seenSummary = null;

        var adapter = new OnlineGameAdapter(
            () => Uk,
            (_, s, _) => seenSummary = s,
            (_, _, _) => { },
            (_, _, _) => { },
            getLocalUserId: () => "u2");

        adapter.HandleGameEvent(ParseJson($$"""
        {
          "turnNumber": 5,
          "currentPlayerId": "{{p2}}",
          "eventType": "RentPaid",
          "summary": "{player:{{p2}}} paid £6 rent to {player:{{p1}}}",
          "players": [
            { "id": "{{p1}}", "userId": "u1", "name": "Brad", "token": "Hat", "cash": 1500, "position": 0, "inJail": false, "jailTurns": 0, "isBankrupt": false, "isBot": false, "type": "Player" },
            { "id": "{{p2}}", "userId": "u2", "name": "Brad", "token": "Car", "cash": 1494, "position": 6, "inJail": false, "jailTurns": 0, "isBankrupt": false, "isBot": false, "type": "Player" }
          ]
        }
        """));

        Assert.Equal("Brad (me) paid £6 rent to Brad", seenSummary);
    }

    [Fact]
    public void HandleGameEvent_TradeRejected_InvokesCallbackWithRenderedSummary()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        string? rejectedSummary = null;

        var adapter = new OnlineGameAdapter(
            () => Uk,
            (_, _, _) => { },
            (_, _, _) => { },
            (_, _, _) => { },
            onTradeRejected: s => rejectedSummary = s,
            getLocalUserId: () => "u2");

        adapter.HandleGameEvent(ParseJson($$"""
        {
          "eventType": "TradeRejected",
          "summary": "{player:{{p1}}} rejected trade from {player:{{p2}}}",
          "players": [
            { "id": "{{p1}}", "userId": "u1", "name": "Arthur", "token": "Hat", "cash": 1500, "position": 0, "inJail": false, "jailTurns": 0, "isBankrupt": false, "isBot": true, "type": "Player" },
            { "id": "{{p2}}", "userId": "u2", "name": "Brad", "token": "Car", "cash": 1500, "position": 0, "inJail": false, "jailTurns": 0, "isBankrupt": false, "isBot": false, "type": "Player" }
          ]
        }
        """));

        Assert.Equal("Arthur rejected trade from Brad (me)", rejectedSummary);
    }

    [Fact]
    public void HandleActionRequired_ParsesAcceptAndRejectTradeAndCallsExplicitSender()
    {
        var fromId = Guid.NewGuid();
        IReadOnlyList<GameAction>? seenActions = null;
        GameAction? sentAction = null;
        int? sentIdx = null;

        var adapter = new OnlineGameAdapter(
            () => Uk,
            (_, _, _) => { },
            (_, _, _) => { },
            (_, actions, choose) =>
            {
                seenActions = actions;
                choose(actions[0]);
            },
            sendExplicitAction: (_, _, idx, action) =>
            {
                sentIdx = idx;
                sentAction = action;
            });

        adapter.HandleInitialiseGame();
        adapter.HandleActionRequired(ParseJson($$"""
        {
          "roomId": "r1",
          "requestId": "req2",
          "validActions": [
            {
              "kind": "AcceptTrade",
              "fromPlayerId": "{{fromId}}",
              "offeredCash": 120,
              "requestedCash": 0,
              "offeredPositions": [1],
              "requestedPositions": [6]
            },
            {
              "kind": "RejectTrade",
              "fromPlayerId": "{{fromId}}"
            }
          ]
        }
        """));

        Assert.NotNull(seenActions);
        var accept = Assert.IsType<GameAction.AcceptTrade>(seenActions![0]);
        Assert.Equal(new AccountId(fromId), accept.FromPlayerId);
        Assert.Equal(120, accept.OfferedCash);
        Assert.Equal([1], accept.OfferedPositions);
        Assert.Equal([6], accept.RequestedPositions);
        Assert.IsType<GameAction.RejectTrade>(seenActions[1]);
        Assert.Equal(0, sentIdx);
        Assert.Equal(accept, sentAction);
    }
}

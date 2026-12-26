using System.Text.Json;
using System.Text.RegularExpressions;
using Monopoly.ConsoleApp;
using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public class BoardConsoleRendererTests
{
    private static readonly Regex AnsiRegex = new(@"\x1b\[[0-9;]*[A-Za-z]", RegexOptions.Compiled);

    private static string StripAnsi(string text) => AnsiRegex.Replace(text, string.Empty);

    private static string LoadScenarioFile(string gameFolder, string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "RenderScenarios", gameFolder, fileName);
        return File.ReadAllText(path).Replace("\r\n", "\n").TrimEnd('\n');
    }

    public static IEnumerable<object[]> Game1Checkpoints =>
    [
        ["game-1", "turn05-line019.txt", 19],
        ["game-1", "turn13-line057.txt", 57],
        ["game-1", "turn17-line075.txt", 75],
        ["game-1", "turn21-line096.txt", 96],
        ["game-1", "turn25-line131.txt", 131],
        ["game-1", "turn57-line303.txt", 303],
        ["game-1", "turn61-line340.txt", 340],
        ["game-1", "turn280-line1586.txt", 1586],
        ["game-1", "turn294-line1726.txt", 1726],
        ["game-1", "turn298-line1752.txt", 1752],
        ["game-1", "turn299-line1787.txt", 1787],
    ];

    [Theory]
    [MemberData(nameof(Game1Checkpoints))]
    public async Task InGameRenderScenario_ReplaysJsonlAndMatchesFullBoardDump(
        string gameFolder,
        string expectedFile,
        int jsonlLineCount)
    {
        var board = UkEditionLoader.LoadBoard();
        var jsonlLines = LoadScenarioFile(gameFolder, $"{gameFolder}.jsonl").Split('\n');
        Assert.True(jsonlLines.Length >= jsonlLineCount,
            $"Expected {gameFolder}.jsonl to have at least {jsonlLineCount} lines.");

        var entries = jsonlLines.Take(jsonlLineCount).Select(GameEventLog.Deserialize).ToArray();
        var expectedBoard = LoadScenarioFile(gameFolder, expectedFile);
        var actualBoard = await ReplayJsonlAndRenderLastFrameAsync(board, entries);

        Assert.Equal(expectedBoard, actualBoard);
    }

    private static PlayerId ReadId(JsonElement el, string prop) =>
        new(el.GetProperty(prop).GetProperty("Value").GetGuid());

    private static int[] ReadIntArray(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var arr) && arr.ValueKind == JsonValueKind.Array
            ? arr.EnumerateArray().Select(x => x.GetInt32()).ToArray()
            : [];

    private static async Task<string> ReplayJsonlAndRenderLastFrameAsync(
        Board board,
        IReadOnlyList<GameLogEntry> entries)
    {
        var players = new Dictionary<PlayerId, (string Name, string Token, int Cash, int Position, bool InJail, int JailTurns, bool Bankrupt, List<int> Owned)>();
        var order = new List<PlayerId>();
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .ToDictionary(t => t.Position, _ => (OwnerId: (PlayerId?)null, Houses: 0, Mortgaged: false));

        var turn = 0;
        var currentId = PlayerId.Bank;
        var freeParkingPot = 0;

        GameView Snapshot() => new(
            turn,
            currentId,
            board.Tiles,
            order.Select(id =>
            {
                var p = players[id];
                return new PlayerSnapshot(id, p.Name, p.Token, p.Cash, p.Position, p.InJail, p.JailTurns, 0, p.Bankrupt, p.Owned.ToArray());
            }).ToArray(),
            props.OrderBy(kv => kv.Key).Select(kv => new PropertySnapshot(kv.Key, kv.Value.OwnerId, kv.Value.Houses, kv.Value.Mortgaged)).ToArray(),
            32,
            12,
            freeParkingPot);

        var tempLog = Path.Combine(Path.GetTempPath(), $"monopoly-render-test-{Guid.NewGuid():N}.log");
        var originalOut = Console.Out;
        using var sw = new StringWriter();
        try
        {
            Console.SetOut(sw);
            var renderer = new BoardConsoleRenderer(delayMs: 0, logFilePath: tempLog);

            foreach (var entry in entries)
            {
                if (entry.Kind == "ledger")
                {
                    turn = entry.Turn;
                    var ld = entry.Data;
                    switch (entry.Type)
                    {
                        case nameof(LedgerCommand.TransferCash):
                        {
                            var fromId = ReadId(ld, "FromPlayerId");
                            var amt = ld.GetProperty("Amount").GetInt32();
                            if (!fromId.IsBank && players.TryGetValue(fromId, out var fp))
                            {
                                fp.Cash -= amt;
                                players[fromId] = fp;
                            }
                            if (ld.GetProperty("ToPlayerId").ValueKind == JsonValueKind.Object)
                            {
                                var toId = ReadId(ld, "ToPlayerId");
                                if (!toId.IsBank && players.TryGetValue(toId, out var tp))
                                {
                                    tp.Cash += amt;
                                    players[toId] = tp;
                                }
                            }
                            break;
                        }
                        case nameof(LedgerCommand.MortgageProperty):
                        {
                            var pid = ReadId(ld, "PlayerId");
                            var pos = ld.GetProperty("Position").GetInt32();
                            var p = players[pid]; p.Cash += board.GetTile(pos).MortgageValue; players[pid] = p;
                            break;
                        }
                        case nameof(LedgerCommand.UnmortgageProperty):
                        {
                            var pid = ReadId(ld, "PlayerId");
                            var pos = ld.GetProperty("Position").GetInt32();
                            var cost = (int)Math.Ceiling(board.GetTile(pos).MortgageValue * 1.1);
                            var p = players[pid]; p.Cash -= cost; players[pid] = p;
                            break;
                        }
                        case nameof(LedgerCommand.SellHouse):
                        {
                            var pid = ReadId(ld, "PlayerId");
                            var pos = ld.GetProperty("Position").GetInt32();
                            var p = players[pid]; p.Cash += board.GetTile(pos).HouseCost / 2; players[pid] = p;
                            break;
                        }
                        case nameof(LedgerCommand.DeclareBankruptcy):
                        {
                            var did = ReadId(ld, "DebtorId");
                            if (ld.GetProperty("CreditorId").ValueKind == JsonValueKind.Object)
                            {
                                var cid = ReadId(ld, "CreditorId");
                                var dp = players[did];
                                var cp = players[cid];
                                cp.Cash += Math.Max(0, dp.Cash);
                                dp.Cash = 0;
                                players[cid] = cp;
                                players[did] = dp;
                            }
                            break;
                        }
                        default:
                            throw new NotSupportedException($"Unhandled ledger command in replay: '{entry.Type}' (turn {entry.Turn}).");
                    }
                    continue;
                }
                if (entry.Kind != "event")
                {
                    throw new NotSupportedException($"Unhandled log entry kind: '{entry.Kind}' (type: '{entry.Type}').");
                }

                turn = entry.Turn;
                var d = entry.Data;
                GameEvent? gameEvent = null;

                switch (entry.Type)
                {
                    case nameof(GameEvent.GameStarted):
                        foreach (var pEl in d.GetProperty("Players").EnumerateArray())
                        {
                            var id = ReadId(pEl, "Id");
                            players[id] = (
                                pEl.GetProperty("Name").GetString()!,
                                pEl.GetProperty("Token").GetString()!,
                                pEl.GetProperty("Cash").GetInt32(),
                                pEl.GetProperty("Position").GetInt32(),
                                pEl.GetProperty("InJail").GetBoolean(),
                                pEl.GetProperty("JailTurns").GetInt32(),
                                pEl.GetProperty("IsBankrupt").GetBoolean(),
                                []);
                            order.Add(id);
                        }
                        currentId = order[0];
                        gameEvent = new GameEvent.GameStarted(Snapshot().Players);
                        break;

                    case nameof(GameEvent.TurnStarted):
                        currentId = ReadId(d, "PlayerId");
                        gameEvent = new GameEvent.TurnStarted(d.GetProperty("TurnNumber").GetInt32(), currentId);
                        break;

                    case nameof(GameEvent.DiceRolled):
                        gameEvent = new GameEvent.DiceRolled(
                            ReadId(d, "PlayerId"),
                            d.GetProperty("Die1").GetInt32(),
                            d.GetProperty("Die2").GetInt32(),
                            d.GetProperty("IsDouble").GetBoolean());
                        break;

                    case nameof(GameEvent.PlayerMoved):
                    {
                        var pid = ReadId(d, "PlayerId");
                        var to = d.GetProperty("ToPosition").GetInt32();
                        var passedGo = d.GetProperty("PassedGo").GetBoolean();
                        var p = players[pid];
                        p.Position = to;
                        players[pid] = p;
                        gameEvent = new GameEvent.PlayerMoved(pid, d.GetProperty("FromPosition").GetInt32(), to, passedGo);
                        break;
                    }

                    case nameof(GameEvent.PropertyPurchased):
                    {
                        var pid = ReadId(d, "PlayerId");
                        var pos = d.GetProperty("Position").GetInt32();
                        var price = d.GetProperty("Price").GetInt32();
                        var p = players[pid];
                        p.Owned.Add(pos);
                        players[pid] = p;
                        props[pos] = (pid, props[pos].Houses, props[pos].Mortgaged);
                        gameEvent = new GameEvent.PropertyPurchased(pid, pos, d.GetProperty("TileName").GetString()!, price);
                        break;
                    }

                    case nameof(GameEvent.PropertyDeclined):
                        gameEvent = new GameEvent.PropertyDeclined(
                            ReadId(d, "PlayerId"),
                            d.GetProperty("Position").GetInt32(),
                            d.GetProperty("TileName").GetString()!);
                        break;

                    case nameof(GameEvent.AuctionWon):
                    {
                        var wid = ReadId(d, "WinnerId");
                        var pos = d.GetProperty("Position").GetInt32();
                        var amt = d.GetProperty("Amount").GetInt32();
                        var p = players[wid];
                        p.Owned.Add(pos);
                        players[wid] = p;
                        props[pos] = (wid, props[pos].Houses, props[pos].Mortgaged);
                        gameEvent = new GameEvent.AuctionWon(wid, pos, d.GetProperty("TileName").GetString()!, amt);
                        break;
                    }

                    case nameof(GameEvent.RentPaid):
                    {
                        var fromId = ReadId(d, "FromPlayerId");
                        var toId = ReadId(d, "ToPlayerId");
                        var amt = d.GetProperty("Amount").GetInt32();
                        gameEvent = new GameEvent.RentPaid(fromId, toId, d.GetProperty("Position").GetInt32(), d.GetProperty("TileName").GetString()!, amt);
                        break;
                    }

                    case nameof(GameEvent.TaxPaid):
                    {
                        var pid = ReadId(d, "PlayerId");
                        var amt = d.GetProperty("Amount").GetInt32();
                        freeParkingPot += amt;
                        gameEvent = new GameEvent.TaxPaid(pid, d.GetProperty("Position").GetInt32(), d.GetProperty("TileName").GetString()!, amt);
                        break;
                    }

                    case nameof(GameEvent.FreeParkingCollected):
                    {
                        var pid = ReadId(d, "PlayerId");
                        var amt = d.GetProperty("Amount").GetInt32();
                        freeParkingPot = 0;
                        gameEvent = new GameEvent.FreeParkingCollected(pid, amt);
                        break;
                    }

                    case nameof(GameEvent.CardDrawn):
                    {
                        var pid = ReadId(d, "PlayerId");
                        var deck = Enum.Parse<DeckType>(d.GetProperty("Deck").GetString()!);
                        var text = d.GetProperty("Text").GetString()!;
                        gameEvent = new GameEvent.CardDrawn(pid, deck, text);
                        break;
                    }

                    case nameof(GameEvent.HouseBuilt):
                    {
                        var pid = ReadId(d, "PlayerId");
                        var pos = d.GetProperty("Position").GetInt32();
                        var count = d.GetProperty("NewHouseCount").GetInt32();
                        var cost = d.GetProperty("Cost").GetInt32();
                        props[pos] = (props[pos].OwnerId, count, props[pos].Mortgaged);
                        gameEvent = new GameEvent.HouseBuilt(pid, pos, d.GetProperty("TileName").GetString()!, count, cost);
                        break;
                    }

                    case nameof(GameEvent.HouseSold):
                    {
                        var pid = ReadId(d, "PlayerId");
                        var pos = d.GetProperty("Position").GetInt32();
                        var count = d.GetProperty("NewHouseCount").GetInt32();
                        var refund = d.GetProperty("Refund").GetInt32();
                        props[pos] = (props[pos].OwnerId, count, props[pos].Mortgaged);
                        gameEvent = new GameEvent.HouseSold(pid, pos, d.GetProperty("TileName").GetString()!, count, refund);
                        break;
                    }

                    case nameof(GameEvent.PropertyMortgaged):
                    {
                        var pid = ReadId(d, "PlayerId");
                        var pos = d.GetProperty("Position").GetInt32();
                        var amt = d.GetProperty("AmountReceived").GetInt32();
                        props[pos] = (props[pos].OwnerId, props[pos].Houses, true);
                        gameEvent = new GameEvent.PropertyMortgaged(pid, pos, d.GetProperty("TileName").GetString()!, amt);
                        break;
                    }

                    case nameof(GameEvent.PropertyUnmortgaged):
                    {
                        var pid = ReadId(d, "PlayerId");
                        var pos = d.GetProperty("Position").GetInt32();
                        var cost = d.GetProperty("Cost").GetInt32();
                        props[pos] = (props[pos].OwnerId, props[pos].Houses, false);
                        gameEvent = new GameEvent.PropertyUnmortgaged(pid, pos, d.GetProperty("TileName").GetString()!, cost);
                        break;
                    }

                    case nameof(GameEvent.TradeAccepted):
                    {
                        var fromId = ReadId(d, "FromPlayerId");
                        var toId = ReadId(d, "ToPlayerId");
                        var oc = d.GetProperty("OfferedCash").GetInt32();
                        var rc = d.GetProperty("RequestedCash").GetInt32();
                        var op = ReadIntArray(d, "OfferedPositions");
                        var rp = ReadIntArray(d, "RequestedPositions");
                        var fp = players[fromId]; fp.Cash = fp.Cash - oc + rc;
                        var tp = players[toId]; tp.Cash = tp.Cash - rc + oc;
                        foreach (var pos in op) { fp.Owned.Remove(pos); tp.Owned.Add(pos); props[pos] = (toId, props[pos].Houses, props[pos].Mortgaged); }
                        foreach (var pos in rp) { tp.Owned.Remove(pos); fp.Owned.Add(pos); props[pos] = (fromId, props[pos].Houses, props[pos].Mortgaged); }
                        players[fromId] = fp; players[toId] = tp;
                        gameEvent = new GameEvent.TradeAccepted(fromId, toId, oc, rc, op, rp);
                        break;
                    }

                    case nameof(GameEvent.SentToJail):
                    {
                        var pid = ReadId(d, "PlayerId");
                        var p = players[pid]; p.Position = Board.JailPosition; p.InJail = true; p.JailTurns = 0; players[pid] = p;
                        gameEvent = new GameEvent.SentToJail(pid);
                        break;
                    }

                    case nameof(GameEvent.ReleasedFromJail):
                    {
                        var pid = ReadId(d, "PlayerId");
                        var p = players[pid]; p.InJail = false; p.JailTurns = 0; players[pid] = p;
                        gameEvent = new GameEvent.ReleasedFromJail(pid, d.GetProperty("Reason").GetString()!);
                        break;
                    }

                    case nameof(GameEvent.PlayerBankrupt):
                    {
                        var did = ReadId(d, "PlayerId");
                        PlayerId? cid = d.GetProperty("CreditorId").ValueKind == JsonValueKind.Object ? ReadId(d, "CreditorId") : null;
                        var dp = players[did];
                        if (cid is PlayerId creditorId)
                        {
                            var cp = players[creditorId];
                            foreach (var pos in dp.Owned) { props[pos] = (creditorId, props[pos].Houses, props[pos].Mortgaged); cp.Owned.Add(pos); }
                            players[creditorId] = cp;
                        }
                        else
                        {
                            foreach (var pos in dp.Owned) { props[pos] = (null, 0, false); }
                        }
                        dp.Owned.Clear(); dp.Cash = 0; dp.Bankrupt = true; players[did] = dp;
                        gameEvent = new GameEvent.PlayerBankrupt(did, cid);
                        break;
                    }

                    case nameof(GameEvent.TradeRejected):
                    case nameof(GameEvent.AuctionStarted):
                    case nameof(GameEvent.BidPlaced):
                    case nameof(GameEvent.AuctionNoSale):
                        // Informational events that do not alter board state
                        break;

                    case nameof(GameEvent.GameEnded):
                    {
                        var winnerId = ReadId(d, "WinnerId");
                        gameEvent = new GameEvent.GameEnded(winnerId, d.GetProperty("TotalTurns").GetInt32());
                        break;
                    }

                    default:
                        throw new NotSupportedException($"Unhandled event type in replay: '{entry.Type}' (turn {entry.Turn}).");
                }

                if (gameEvent is not null)
                {
                    await renderer.OnEventAsync(gameEvent, Snapshot());
                }
            }
        }
        finally
        {
            Console.SetOut(originalOut);
            if (File.Exists(tempLog)) File.Delete(tempLog);
            var tempJsonl = Path.ChangeExtension(tempLog, ".jsonl");
            if (File.Exists(tempJsonl)) File.Delete(tempJsonl);
        }

        var rawOutput = sw.ToString();
        var lastFrameStart = rawOutput.LastIndexOf("\x1b[H", StringComparison.Ordinal);
        var frame = StripAnsi(lastFrameStart >= 0 ? rawOutput[(lastFrameStart + 3)..] : rawOutput)
            .Replace("\r\n", "\n");
        var historyStart = frame.IndexOf("\n\n=== Move History ===", StringComparison.Ordinal);
        if (historyStart >= 0)
            frame = frame[..historyStart];
        return frame.TrimEnd('\n');
    }
}

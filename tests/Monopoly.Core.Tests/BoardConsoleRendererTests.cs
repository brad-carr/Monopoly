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

    [Fact]
    public async Task Game2CompactScenario_ReplaysJsonlAndMatchesCompactBoardDump()
    {
        var board = UkEditionLoader.LoadBoard();
        var jsonlLines = LoadScenarioFile("game-2", "game-2.jsonl").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var entries = jsonlLines.Take(53).Select(GameEventLog.Deserialize).ToArray();
        var expectedBoard = LoadScenarioFile("game-2", "turn05-compact.txt").TrimEnd('\n');
        var actualBoard = await ReplayJsonlAndRenderLastFrameAsync(board, entries, extraCardLinesOverride: 0);

        Assert.Equal(expectedBoard, actualBoard);
    }

    private static AccountId ReadId(JsonElement el, string prop) =>
        new(el.GetProperty(prop).GetProperty("Value").GetGuid());

    private static int[] ReadIntArray(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var arr) && arr.ValueKind == JsonValueKind.Array
            ? arr.EnumerateArray().Select(x => x.GetInt32()).ToArray()
            : [];

    private static AccountId? ReadOptionalId(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var idEl) && idEl.ValueKind == JsonValueKind.Object
            ? new AccountId(idEl.GetProperty("Value").GetGuid())
            : null;

    private static GameView UpdatePlayer(GameView state, AccountId id, Func<AccountSnapshot, AccountSnapshot> update) =>
        state with
        {
            Players = state.Players.Select(p => p.Id == id ? update(p) : p).ToArray()
        };

    private static GameView UpdateProperty(GameView state, int position, Func<PropertySnapshot, PropertySnapshot> update) =>
        state with
        {
            Properties = state.Properties.Select(p => p.Position == position ? update(p) : p).ToArray()
        };

    private static GameView AddOwnership(GameView state, AccountId ownerId, int position)
    {
        state = UpdateProperty(state, position, p => p with { OwnerId = ownerId });
        return UpdatePlayer(state, ownerId, p =>
            p.OwnedPositions.Contains(position) ? p : p with { OwnedPositions = [.. p.OwnedPositions, position] });
    }

    private static LedgerCommand DeserializeLedgerCommand(GameLogEntry entry)
    {
        var ld = entry.Data;
        return entry.Type switch
        {
            nameof(LedgerCommand.TransferCash) => new LedgerCommand.TransferCash(
                ReadId(ld, "FromPlayerId"),
                ReadOptionalId(ld, "ToPlayerId"),
                ld.GetProperty("Amount").GetInt32(),
                ld.TryGetProperty("Reason", out var reason) ? reason.GetString() ?? "" : ""),

            nameof(LedgerCommand.MortgageProperty) => new LedgerCommand.MortgageProperty(
                ReadId(ld, "AccountId"),
                ld.GetProperty("Position").GetInt32()),

            nameof(LedgerCommand.UnmortgageProperty) => new LedgerCommand.UnmortgageProperty(
                ReadId(ld, "AccountId"),
                ld.GetProperty("Position").GetInt32()),

            nameof(LedgerCommand.BuildHouse) => new LedgerCommand.BuildHouse(
                ReadId(ld, "AccountId"),
                ld.GetProperty("Position").GetInt32()),

            nameof(LedgerCommand.SellHouse) => new LedgerCommand.SellHouse(
                ReadId(ld, "AccountId"),
                ld.GetProperty("Position").GetInt32()),

            nameof(LedgerCommand.TransferProperty) => new LedgerCommand.TransferProperty(
                ld.GetProperty("Position").GetInt32(),
                ReadId(ld, "SellerId"),
                ReadId(ld, "BuyerId"),
                ld.GetProperty("Price").GetInt32()),

            nameof(LedgerCommand.TransferCard) => new LedgerCommand.TransferCard(
                ReadId(ld, "FromPlayerId"),
                ReadId(ld, "ToPlayerId"),
                JsonSerializer.Deserialize<Card>(ld.GetProperty("Card").GetRawText())!),

            nameof(LedgerCommand.DeclareBankruptcy) => new LedgerCommand.DeclareBankruptcy(
                ReadId(ld, "DebtorId"),
                ReadOptionalId(ld, "CreditorId")),

            _ => throw new NotSupportedException($"Unhandled ledger command in replay: '{entry.Type}' (turn {entry.Turn}).")
        };
    }

    private static async Task<string> ReplayJsonlAndRenderLastFrameAsync(
        Board board,
        IReadOnlyList<GameLogEntry> entries,
        int? extraCardLinesOverride = null)
    {
        var initialProps = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .Select(t => new PropertySnapshot(t.Position, null, 0, false))
            .ToArray();

        var state = new GameView(0, AccountId.Bank, board.Tiles, [], initialProps, 32, 12);

        var tempLog = Path.Combine(Path.GetTempPath(), $"monopoly-render-test-{Guid.NewGuid():N}.log");
        var originalOut = Console.Out;
        using var sw = new StringWriter();
        try
        {
            Console.SetOut(sw);
            var hasFreeParkingLedger = entries.Any(e => e.Kind == "ledger" && e.Data.GetRawText().Contains("\"IsFreeParking\":true", StringComparison.Ordinal));
        var renderer = new BoardConsoleRenderer(delayMs: 0, logFilePath: tempLog)
        {
            ExtraCardLinesOverride = extraCardLinesOverride
        };

            foreach (var entry in entries)
            {
                if (entry.Kind == "ledger")
                {
                    var command = DeserializeLedgerCommand(entry);
                    var applied = GameLedger.TryApply(state with { TurnNumber = entry.Turn }, command);
                    Assert.True(applied.Succeeded, $"Ledger command '{entry.Type}' failed on turn {entry.Turn} with shortfall {applied.Shortfall}.");
                    state = applied.State;
                    continue;
                }
                if (entry.Kind != "event")
                {
                    throw new NotSupportedException($"Unhandled log entry kind: '{entry.Kind}' (type: '{entry.Type}').");
                }

                state = state with { TurnNumber = entry.Turn };
                var d = entry.Data;
                GameEvent? gameEvent = null;

                switch (entry.Type)
                {
                    case nameof(GameEvent.GameStarted):
                    {
                        var initialPlayers = d.GetProperty("Players").EnumerateArray()
                            .Select(pEl => new AccountSnapshot(
                                ReadId(pEl, "Id"),
                                pEl.GetProperty("Name").GetString()!,
                                pEl.GetProperty("Token").GetString()!,
                                pEl.GetProperty("Cash").GetInt32(),
                                pEl.GetProperty("Position").GetInt32(),
                                pEl.GetProperty("InJail").GetBoolean(),
                                pEl.GetProperty("JailTurns").GetInt32(),
                                0,
                                pEl.GetProperty("IsBankrupt").GetBoolean(),
                                []))
                            .ToArray();
                        initialPlayers = [.. initialPlayers, new AccountSnapshot(AccountId.FreeParking, "Free Parking", "Pot", 0, -1, false, 0, 0, false, [], [], AccountType.FreeParking)];
                        state = state with { Players = initialPlayers, CurrentPlayerId = initialPlayers[0].Id };
                        gameEvent = new GameEvent.GameStarted(state.Players);
                        break;
                    }

                    case nameof(GameEvent.TurnStarted):
                        state = state with { CurrentPlayerId = ReadId(d, "AccountId") };
                        gameEvent = new GameEvent.TurnStarted(d.GetProperty("TurnNumber").GetInt32(), state.CurrentPlayerId);
                        break;

                    case nameof(GameEvent.DiceRolled):
                        gameEvent = new GameEvent.DiceRolled(
                            ReadId(d, "AccountId"),
                            d.GetProperty("Die1").GetInt32(),
                            d.GetProperty("Die2").GetInt32(),
                            d.GetProperty("IsDouble").GetBoolean());
                        break;

                    case nameof(GameEvent.PlayerMoved):
                    {
                        var pid = ReadId(d, "AccountId");
                        var to = d.GetProperty("ToPosition").GetInt32();
                        var passedGo = d.GetProperty("PassedGo").GetBoolean();
                        state = UpdatePlayer(state, pid, p => p with { Position = to });
                        gameEvent = new GameEvent.PlayerMoved(pid, d.GetProperty("FromPosition").GetInt32(), to, passedGo);
                        break;
                    }

                    case nameof(GameEvent.PropertyPurchased):
                    {
                        var pid = ReadId(d, "AccountId");
                        var pos = d.GetProperty("Position").GetInt32();
                        var price = d.GetProperty("Price").GetInt32();
                        state = AddOwnership(state, pid, pos);
                        gameEvent = new GameEvent.PropertyPurchased(pid, pos, d.GetProperty("TileName").GetString()!, price);
                        break;
                    }

                    case nameof(GameEvent.PropertyDeclined):
                        gameEvent = new GameEvent.PropertyDeclined(
                            ReadId(d, "AccountId"),
                            d.GetProperty("Position").GetInt32(),
                            d.GetProperty("TileName").GetString()!);
                        break;

                    case nameof(GameEvent.AuctionWon):
                    {
                        var wid = ReadId(d, "WinnerId");
                        var pos = d.GetProperty("Position").GetInt32();
                        var amt = d.GetProperty("Amount").GetInt32();
                        state = AddOwnership(state, wid, pos);
                        gameEvent = new GameEvent.AuctionWon(wid, pos, d.GetProperty("TileName").GetString()!, amt);
                        break;
                    }

                    case nameof(GameEvent.RentPaid):
                        gameEvent = new GameEvent.RentPaid(
                            ReadId(d, "FromPlayerId"),
                            ReadId(d, "ToPlayerId"),
                            d.GetProperty("Position").GetInt32(),
                            d.GetProperty("TileName").GetString()!,
                            d.GetProperty("Amount").GetInt32());
                        break;

                    case nameof(GameEvent.TaxPaid):
                    {
                        var pid = ReadId(d, "AccountId");
                        var amt = d.GetProperty("Amount").GetInt32();
                        if (!hasFreeParkingLedger)
                            state = UpdatePlayer(state, AccountId.FreeParking, p => p with { Cash = p.Cash + amt });
                        gameEvent = new GameEvent.TaxPaid(pid, d.GetProperty("Position").GetInt32(), d.GetProperty("TileName").GetString()!, amt);
                        break;
                    }

                    case nameof(GameEvent.FreeParkingCollected):
                    {
                        var pid = ReadId(d, "AccountId");
                        var amt = d.GetProperty("Amount").GetInt32();
                        state = UpdatePlayer(state, AccountId.FreeParking, p => p with { Cash = 0 });
                        gameEvent = new GameEvent.FreeParkingCollected(pid, amt);
                        break;
                    }

                    case nameof(GameEvent.CardDrawn):
                        gameEvent = new GameEvent.CardDrawn(
                            ReadId(d, "AccountId"),
                            Enum.Parse<DeckType>(d.GetProperty("Deck").GetString()!),
                            d.GetProperty("Text").GetString()!);
                        break;

                    case nameof(GameEvent.HouseBuilt):
                    {
                        var pid = ReadId(d, "AccountId");
                        var pos = d.GetProperty("Position").GetInt32();
                        var count = d.GetProperty("NewHouseCount").GetInt32();
                        var cost = d.GetProperty("Cost").GetInt32();
                        state = UpdateProperty(state, pos, p => p with { Houses = count });
                        gameEvent = new GameEvent.HouseBuilt(pid, pos, d.GetProperty("TileName").GetString()!, count, cost);
                        break;
                    }

                    case nameof(GameEvent.HouseSold):
                        // Applied via LedgerCommand.SellHouse
                        gameEvent = new GameEvent.HouseSold(
                            ReadId(d, "AccountId"),
                            d.GetProperty("Position").GetInt32(),
                            d.GetProperty("TileName").GetString()!,
                            d.GetProperty("NewHouseCount").GetInt32(),
                            d.GetProperty("Refund").GetInt32());
                        break;

                    case nameof(GameEvent.PropertyMortgaged):
                        // Applied via LedgerCommand.MortgageProperty
                        gameEvent = new GameEvent.PropertyMortgaged(
                            ReadId(d, "AccountId"),
                            d.GetProperty("Position").GetInt32(),
                            d.GetProperty("TileName").GetString()!,
                            d.GetProperty("AmountReceived").GetInt32());
                        break;

                    case nameof(GameEvent.PropertyUnmortgaged):
                        // Applied via LedgerCommand.UnmortgageProperty
                        gameEvent = new GameEvent.PropertyUnmortgaged(
                            ReadId(d, "AccountId"),
                            d.GetProperty("Position").GetInt32(),
                            d.GetProperty("TileName").GetString()!,
                            d.GetProperty("Cost").GetInt32());
                        break;

                    case nameof(GameEvent.TradeAccepted):
                    {
                        var fromId = ReadId(d, "FromPlayerId");
                        var toId = ReadId(d, "ToPlayerId");
                        var oc = d.GetProperty("OfferedCash").GetInt32();
                        var rc = d.GetProperty("RequestedCash").GetInt32();
                        var op = ReadIntArray(d, "OfferedPositions");
                        var rp = ReadIntArray(d, "RequestedPositions");
                        state = UpdatePlayer(state, fromId, p => p with
                        {
                            Cash = p.Cash - oc + rc,
                            OwnedPositions = p.OwnedPositions.Except(op).Concat(rp).ToArray()
                        });
                        state = UpdatePlayer(state, toId, p => p with
                        {
                            Cash = p.Cash - rc + oc,
                            OwnedPositions = p.OwnedPositions.Except(rp).Concat(op).ToArray()
                        });
                        foreach (var pos in op) state = UpdateProperty(state, pos, p => p with { OwnerId = toId });
                        foreach (var pos in rp) state = UpdateProperty(state, pos, p => p with { OwnerId = fromId });
                        gameEvent = new GameEvent.TradeAccepted(fromId, toId, oc, rc, op, rp);
                        break;
                    }

                    case nameof(GameEvent.SentToJail):
                    {
                        var pid = ReadId(d, "AccountId");
                        state = UpdatePlayer(state, pid, p => p with { Position = Board.JailPosition, InJail = true, JailTurns = 0 });
                        gameEvent = new GameEvent.SentToJail(pid);
                        break;
                    }

                    case nameof(GameEvent.ReleasedFromJail):
                    {
                        var pid = ReadId(d, "AccountId");
                        state = UpdatePlayer(state, pid, p => p with { InJail = false, JailTurns = 0 });
                        gameEvent = new GameEvent.ReleasedFromJail(pid, d.GetProperty("Reason").GetString()!);
                        break;
                    }

                    case nameof(GameEvent.PlayerBankrupt):
                        // Applied via LedgerCommand.DeclareBankruptcy
                        gameEvent = new GameEvent.PlayerBankrupt(ReadId(d, "AccountId"), ReadOptionalId(d, "CreditorId"));
                        break;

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
                    await renderer.OnEventAsync(gameEvent, state);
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

using System.Text.RegularExpressions;
using Monopoly.ConsoleApp;
using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Model;

namespace Monopoly.Core.Tests;

public class BoardConsoleRendererTests
{
    private static readonly Regex AnsiRegex = new(@"\x1b\[[0-9;]*[A-Za-z]", RegexOptions.Compiled);
    private static readonly Regex LinePrefixRegex = new(@"^\[T\s*(\d+)\]\s+(.*)$", RegexOptions.Compiled);

    private static string StripAnsi(string text) => AnsiRegex.Replace(text, string.Empty);

    private static string LoadScenarioFile(string gameFolder, string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "RenderScenarios", gameFolder, fileName);
        return File.ReadAllText(path).Replace("\r\n", "\n").TrimEnd('\n');
    }

    public static IEnumerable<object[]> Game1Checkpoints =>
    [
        ["game-1", "turn04-line015.txt", 15],
        ["game-1", "turn30-line155.txt", 155],
    ];

    [Theory]
    [MemberData(nameof(Game1Checkpoints))]
    public async Task InGameRenderScenario_ReplaysLogAndMatchesFullBoardDump(
        string gameFolder,
        string expectedFile,
        int logLineCount)
    {
        var board = UkEditionLoader.LoadBoard();
        var logLines = LoadScenarioFile(gameFolder, $"{gameFolder}.log").Split('\n');
        Assert.True(logLines.Length >= logLineCount,
            $"Expected {gameFolder}.log to have at least {logLineCount} lines.");

        var expectedBoard = LoadScenarioFile(gameFolder, expectedFile);
        var actualBoard = await ReplayLogAndRenderLastFrameAsync(board, logLines.Take(logLineCount));

        Assert.Equal(expectedBoard, actualBoard);
    }

    private static async Task<string> ReplayLogAndRenderLastFrameAsync(Board board, IEnumerable<string> lines)
    {
        var players = new Dictionary<string, (PlayerId Id, string Name, int Cash, int Position, bool InJail, int JailTurns, bool Bankrupt, List<int> Owned)>();
        var playerOrder = new List<string>();
        var props = board.Tiles
            .Where(t => t.Type is TileType.Property or TileType.Station or TileType.Utility)
            .ToDictionary(t => t.Position, t => (OwnerId: (PlayerId?)null, Houses: 0, Mortgaged: false));

        var tilesByName = board.Tiles
            .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Position, StringComparer.OrdinalIgnoreCase);

        var turn = 0;
        var currentPlayer = "";
        var lastRollTotal = 0;
        var freeParkingPot = 0;

        GameView Snapshot() => new(
            turn,
            players[currentPlayer].Id,
            board.Tiles,
            playerOrder.Select(n =>
            {
                var p = players[n];
                return new PlayerSnapshot(p.Id, p.Name, "", p.Cash, p.Position, p.InJail, p.JailTurns, 0, p.Bankrupt, p.Owned.ToArray());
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

            foreach (var raw in lines)
            {
                var m = LinePrefixRegex.Match(raw);
                if (!m.Success) continue;

                turn = int.Parse(m.Groups[1].Value);
                var body = m.Groups[2].Value;

                if (body.StartsWith("Started: ", StringComparison.Ordinal))
                {
                    foreach (var name in body["Started: ".Length..].Split(", ", StringSplitOptions.TrimEntries))
                    {
                        players[name] = (PlayerId.New(), name, 1500, 0, false, 0, false, []);
                        playerOrder.Add(name);
                    }
                    currentPlayer = playerOrder[0];
                    await renderer.OnEventAsync(new GameEvent.GameStarted(Snapshot().Players), Snapshot());
                    continue;
                }

                // Dice rolled: "<Name> rolled d1+d2"
                var diceMatch = Regex.Match(body, @"^(.+?) rolled (\d+)\+(\d+)");
                if (diceMatch.Success)
                {
                    var name = diceMatch.Groups[1].Value;
                    var d1 = int.Parse(diceMatch.Groups[2].Value);
                    var d2 = int.Parse(diceMatch.Groups[3].Value);
                    lastRollTotal = d1 + d2;
                    currentPlayer = name;
                    await renderer.OnEventAsync(new GameEvent.DiceRolled(players[name].Id, d1, d2, d1 == d2), Snapshot());
                    continue;
                }

                // Move: "<Name> -> <TileName> (+£200)?"
                var moveMatch = Regex.Match(body, @"^(.+?) -> (.+?)(?: \(\+£200\))?$");
                if (moveMatch.Success)
                {
                    var name = moveMatch.Groups[1].Value;
                    var tileName = moveMatch.Groups[2].Value;
                    var passedGo = body.Contains("(+£200)", StringComparison.Ordinal);
                    var p = players[name];
                    var from = p.Position;
                    var to = tileName switch
                    {
                        "Chance" or "Community Chest" => (from + lastRollTotal) % Board.TileCount,
                        _ when tilesByName.TryGetValue(tileName, out var pos) => pos,
                        _ => from
                    };
                    p.Position = to;
                    if (passedGo) p.Cash += 200;
                    players[name] = p;
                    currentPlayer = name;
                    await renderer.OnEventAsync(new GameEvent.PlayerMoved(p.Id, from, to, passedGo), Snapshot());
                    continue;
                }

                // Buy: "<Name> bought <TileName> (£<price>)"
                var buyMatch = Regex.Match(body, @"^(.+?) bought (.+?) \(£(\d+)\)$");
                if (buyMatch.Success)
                {
                    var name = buyMatch.Groups[1].Value;
                    var tileName = buyMatch.Groups[2].Value;
                    var price = int.Parse(buyMatch.Groups[3].Value);
                    var pos = tilesByName[tileName];
                    var p = players[name];
                    p.Cash -= price;
                    p.Owned.Add(pos);
                    players[name] = p;
                    props[pos] = (p.Id, props[pos].Houses, props[pos].Mortgaged);
                    currentPlayer = name;
                    await renderer.OnEventAsync(new GameEvent.PropertyPurchased(p.Id, pos, tileName, price), Snapshot());
                    continue;
                }

                // Auction won: "<Name> won <TileName> auction for £<amt>"
                var auctionMatch = Regex.Match(body, @"^(.+?) won (.+?) auction for £(\d+)$");
                if (auctionMatch.Success)
                {
                    var name = auctionMatch.Groups[1].Value;
                    var tileName = auctionMatch.Groups[2].Value;
                    var amt = int.Parse(auctionMatch.Groups[3].Value);
                    var pos = tilesByName[tileName];
                    var p = players[name];
                    p.Cash -= amt;
                    p.Owned.Add(pos);
                    players[name] = p;
                    props[pos] = (p.Id, props[pos].Houses, props[pos].Mortgaged);
                    currentPlayer = name;
                    await renderer.OnEventAsync(new GameEvent.AuctionWon(p.Id, pos, tileName, amt), Snapshot());
                    continue;
                }

                // Rent: "<From> paid £<amt> rent to <To>"
                var rentMatch = Regex.Match(body, @"^(.+?) paid £(\d+) rent to (.+)$");
                if (rentMatch.Success)
                {
                    var fromName = rentMatch.Groups[1].Value;
                    var amt = int.Parse(rentMatch.Groups[2].Value);
                    var toName = rentMatch.Groups[3].Value;
                    var fp = players[fromName]; fp.Cash -= amt; players[fromName] = fp;
                    var tp = players[toName]; tp.Cash += amt; players[toName] = tp;
                    currentPlayer = fromName;
                    await renderer.OnEventAsync(new GameEvent.RentPaid(fp.Id, tp.Id, fp.Position, board.GetTile(fp.Position).Name, amt), Snapshot());
                    continue;
                }

                // Tax: "<Name> paid £<amt> (<TileName>)"
                var taxMatch = Regex.Match(body, @"^(.+?) paid £(\d+) \((.+)\)$");
                if (taxMatch.Success)
                {
                    var name = taxMatch.Groups[1].Value;
                    var amt = int.Parse(taxMatch.Groups[2].Value);
                    var p = players[name]; p.Cash -= amt; players[name] = p;
                    freeParkingPot += amt;
                    currentPlayer = name;
                    await renderer.OnEventAsync(new GameEvent.TaxPaid(p.Id, p.Position, taxMatch.Groups[3].Value, amt), Snapshot());
                    continue;
                }

                // Cards: "<Name> Chance: <text>" / "<Name> CommunityChest: <text>"
                var cardMatch = Regex.Match(body, @"^(.+?) (Chance|CommunityChest): (.+)$");
                if (cardMatch.Success)
                {
                    var name = cardMatch.Groups[1].Value;
                    var deck = cardMatch.Groups[2].Value == "Chance" ? DeckType.Chance : DeckType.CommunityChest;
                    var text = cardMatch.Groups[3].Value;
                    var p = players[name];
                    if (!text.StartsWith("Advance to ", StringComparison.OrdinalIgnoreCase))
                    {
                        var collect = Regex.Match(text, @"(?:Collect|Receive|get|inherit|refund\.)[^£]*£(\d+)", RegexOptions.IgnoreCase);
                        var pay = Regex.Match(text, @"(?:Pay|fine)[^£]*£(\d+)", RegexOptions.IgnoreCase);
                        if (collect.Success) p.Cash += int.Parse(collect.Groups[1].Value);
                        else if (pay.Success) p.Cash -= int.Parse(pay.Groups[1].Value);
                    }
                    players[name] = p;
                    currentPlayer = name;
                    await renderer.OnEventAsync(new GameEvent.CardDrawn(p.Id, deck, text), Snapshot());
                    continue;
                }
            }
        }
        finally
        {
            Console.SetOut(originalOut);
            if (File.Exists(tempLog)) File.Delete(tempLog);
        }

        var rawOutput = sw.ToString();
        var lastFrameStart = rawOutput.LastIndexOf("\x1b[H", StringComparison.Ordinal);
        return StripAnsi(lastFrameStart >= 0 ? rawOutput[(lastFrameStart + 3)..] : rawOutput)
            .Replace("\r\n", "\n")
            .TrimEnd('\n');
    }
}

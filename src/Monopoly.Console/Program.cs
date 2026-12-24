using Monopoly.ConsoleApp;
using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;
using Monopoly.Core.Players;

if (args.Contains("--train", StringComparer.OrdinalIgnoreCase))
{
    await Trainer.RunAsync();
    return;
}

if (args.Contains("--rsi", StringComparer.OrdinalIgnoreCase))
{
    await Trainer.RunSelfPlayRsiAsync();
    return;
}

Console.Write("Enter your name (default: You): ");
var playerName = Console.ReadLine()?.Trim();
if (string.IsNullOrEmpty(playerName))
{
    playerName = "You";
}

var humanInitial = char.ToUpperInvariant(playerName[0]);
var candidateBotNames = new[] { "Alice", "Bob", "Charlie", "Diana", "Edward", "Fiona" }
    .Where(n => char.ToUpperInvariant(n[0]) != humanInitial)
    .Take(2)
    .ToArray();

var rng = Random.Shared;
var engine = new GameEngine(
    UkEditionLoader.LoadBoard(),
    new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), rng),
    new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), rng),
    [
        new HumanConsolePersona(playerName, "Battleship"),
        new AlwaysBuyBot(candidateBotNames[0], "Top Hat"),
        new CautiousBot(candidateBotNames[1], "Car", minCashReserve: 250)
    ],
    new RandomDiceRoller(rng),
    new BoardConsoleRenderer(delayMs: 0));

await engine.RunAsync(maxTurns: 1000);

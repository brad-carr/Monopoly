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

var rsiWeightsPath = Path.Combine(AppContext.BaseDirectory, "personas", "smartbot.rsi.json");
var fallbackRsiPath = Path.Combine(Directory.GetCurrentDirectory(), "src", "Monopoly.Core", "Data", "personas", "smartbot.rsi.json");
var smartWeights = File.Exists(rsiWeightsPath)
    ? SmartBotWeights.FromJson(File.ReadAllText(rsiWeightsPath))
    : File.Exists(fallbackRsiPath)
        ? SmartBotWeights.FromJson(File.ReadAllText(fallbackRsiPath))
        : new SmartBotWeights();

var rng = Random.Shared;
var engine = new GameEngine(
    UkEditionLoader.LoadBoard(),
    new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), rng),
    new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), rng),
    [
        new HumanConsolePersona(playerName, "Battleship"),
        new SmartBot(candidateBotNames[0], "Top Hat", smartWeights),
        new SmartBot(candidateBotNames[1], "Car", smartWeights)
    ],
    new RandomDiceRoller(rng),
    new BoardConsoleRenderer(delayMs: 0),
    new GameRules(FreeParkingPot: true));

await engine.RunAsync(maxTurns: 1000);

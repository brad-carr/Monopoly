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

if (args.Contains("--bench", StringComparer.OrdinalIgnoreCase))
{
    Trainer.RunTableBenchmark(100);
    return;
}

if (args.Contains("--train-dealmaker", StringComparer.OrdinalIgnoreCase))
{
    await Trainer.RunVsDealmakersAsync();
    return;
}

var configPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    ".config", "monopoly", "config.toml");
var configExists = File.Exists(configPath);
var config = GameConfig.FromToml(configPath);

var playerName = config.PlayerName;
if (!configExists || string.IsNullOrWhiteSpace(playerName))
{
    Console.Write("Enter your name (default: You): ");
    playerName = Console.ReadLine()?.Trim();
    if (string.IsNullOrEmpty(playerName))
    {
        playerName = "You";
    }
    config = config with { PlayerName = playerName };
    config.SaveToml(configPath);
}

var humanInitial = char.ToUpperInvariant(playerName[0]);
var rng = Random.Shared;

var candidateBotNames = new[] { "Alice", "Bob", "Charlie", "Diana", "Edward", "Fiona" }
    .Where(n => char.ToUpperInvariant(n[0]) != humanInitial)
    .Take(3)
    .ToArray();

var rsiWeightsPath = Path.Combine(AppContext.BaseDirectory, "personas", "smartbot.rsi.json");
var fallbackRsiPath = Path.Combine(Directory.GetCurrentDirectory(), "src", "Monopoly.Core", "Data", "personas", "smartbot.rsi.json");
var sharkWeights = File.Exists(rsiWeightsPath)
    ? SmartBotWeights.FromJson(File.ReadAllText(rsiWeightsPath))
    : File.Exists(fallbackRsiPath)
        ? SmartBotWeights.FromJson(File.ReadAllText(fallbackRsiPath))
        : new SmartBotWeights();

var dealmakerWeights = new SmartBotWeights(
    MinCashReserve: 120,
    BuyValueMultiplier: 1.1,
    CompleteMonopolyBonus: 2.2,
    BlockMonopolyBonus: 1.3,
    MaxAuctionBidRatio: 1.0,
    BuildCashBuffer: 150,
    JailExitCashThreshold: 350,
    TradeFairnessRatio: 0.85,
    TradeCashFlexibility: 1.2,
    TradeMonopolyMultiplier: 2.0,
    RiskAppetite: 0.45);

var delBoyPath = Path.Combine(AppContext.BaseDirectory, "personas", "smartbot.anti-dealmaker.json");
var fallbackDelBoyPath = Path.Combine(Directory.GetCurrentDirectory(), "src", "Monopoly.Core", "Data", "personas", "smartbot.anti-dealmaker.json");
var delBoyWeights = File.Exists(delBoyPath)
    ? SmartBotWeights.FromJson(File.ReadAllText(delBoyPath))
    : File.Exists(fallbackDelBoyPath)
        ? SmartBotWeights.FromJson(File.ReadAllText(fallbackDelBoyPath))
        : dealmakerWeights;

var suggsWeights = new SmartBotWeights(
    MinCashReserve: 60,
    BuyValueMultiplier: 1.2,
    CompleteMonopolyBonus: 3.0,
    BlockMonopolyBonus: 1.4,
    MaxAuctionBidRatio: 0.95,
    BuildCashBuffer: 30,
    JailExitCashThreshold: 300,
    TradeFairnessRatio: 0.95,
    TradeCashFlexibility: 0.85,
    TradeMonopolyMultiplier: 2.5,
    RiskAppetite: 0.25);

var botFactories = new Func<string, string, IPlayerPersona>[]
{
    (name, token) => new SmartBot(
        name, token, sharkWeights,
        description: "The Shark (Ebenezer Scrooge) — ruthless RSI monopoly hunter",
        victoryCatchPhrases:
        [
            "Bah, humbug! Now pay up.",
            "Every penny accounted for!",
            "No charity on my board."
        ]),
    (name, token) => new SmartBot(
        name, token, dealmakerWeights,
        description: "The Dealmaker (Fantastic Mr Fox) — clever, high-tempo negotiator",
        victoryCatchPhrases:
        [
            "Cuss yeah—what a deal!",
            "You're not dealing with an ordinary fox.",
            "Pleasure doing business with you!"
        ]),
    (name, token) => new SmartBot(
        name, token, delBoyWeights,
        description: "The Broker (Del-boy) — self-proclaimed ultimate wheeler and dealer",
        victoryCatchPhrases:
        [
            "I told you Rodney, this time next year we'll be millionaires!",
            "Lovely jubbly!",
            "He who dares, wins!"
        ]),
    (name, token) => new SmartBot(
        name, token, suggsWeights,
        description: "The Builder (Suggs) — slaps houses in the middle of every street",
        victoryCatchPhrases:
        [
            "Our house, in the middle of our street!",
            "That's madness—and I've got the whole street!",
            "It must be love... or just the rent on Mayfair."
        ]),
    (name, token) => new AlwaysBuyBot(name, token),
    (name, token) => new CautiousBot(name, token, minCashReserve: 350)
}
.OrderBy(_ => rng.Next())
.Take(3)
.ToArray();

var tokens = new[] { "Top Hat", "Car", "Boot", "Dog", "Thimble", "Battleship", "Iron", "Wheelbarrow" }
    .Where(t => !t.Equals(config.Token, StringComparison.OrdinalIgnoreCase))
    .OrderBy(_ => rng.Next())
    .Take(3)
    .ToArray();
var players = new List<IPlayerPersona>
{
    new HumanConsolePersona(string.IsNullOrWhiteSpace(playerName) ? config.PlayerName : playerName, config.Token),
    botFactories[0](candidateBotNames[0], tokens[0]),
    botFactories[1](candidateBotNames[1], tokens[1]),
    botFactories[2](candidateBotNames[2], tokens[2])
};

var jsonlPath = Path.Combine(Directory.GetCurrentDirectory(), "data", "training", "last_game.jsonl");
var jsonlWriter = new FileJsonlLogWriter(jsonlPath, truncate: true);

var engine = new GameEngine(
    UkEditionLoader.LoadBoard(),
    new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards(), rng),
    new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards(), rng),
    players,
    new RandomDiceRoller(rng),
    new BoardConsoleRenderer(delayMs: config.RenderDelayMs),
    new GameRules(
        FreeParkingPot: config.FreeParkingPot,
        DoubleGoOnLanding: config.DoubleGoOnLanding,
        AuctionOnDecline: config.AuctionOnDecline,
        ClassicTenPercentIncomeTax: config.ClassicTenPercentIncomeTax),
    jsonlWriter);

var winnerId = await engine.RunAsync();
var winnerName = engine.CreateView().GetPlayer(winnerId).Name;
var winnerPersona = players.FirstOrDefault(p => p.Name == winnerName);
if (winnerPersona is { VictoryCatchPhrases.Count: > 0 })
{
    var phrase = winnerPersona.VictoryCatchPhrases[rng.Next(winnerPersona.VictoryCatchPhrases.Count)];
    Console.WriteLine($"\nWinner: {winnerPersona.Name} ({winnerPersona.Description})");
    Console.WriteLine($"  \"{phrase}\"");
}

Console.WriteLine("\n=== Player Identities Revealed ===");
var identityLines = new List<string> { "=== Player Identities Revealed ===" };
for (var i = 0; i < players.Count; i++)
{
    var line = $"  [{i + 1}] {players[i].Name,-10} -> {players[i].Description}";
    Console.WriteLine(line);
    identityLines.Add(line);
}

var lastLogPath = Path.Combine(Directory.GetCurrentDirectory(), "data", "training", "last_game.log");
if (File.Exists(lastLogPath))
{
    await File.AppendAllLinesAsync(lastLogPath, identityLines);
}

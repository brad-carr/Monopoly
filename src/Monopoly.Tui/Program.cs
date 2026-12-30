using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;
using Monopoly.Core.Players;
using Monopoly.Tui;
using Terminal.Gui.App;

var scenarioIdx = Array.IndexOf(args, "--scenario");
if (scenarioIdx >= 0)
{
    var scenarioName = scenarioIdx + 1 < args.Length ? args[scenarioIdx + 1] : null;
    if (string.IsNullOrWhiteSpace(scenarioName) || scenarioName.StartsWith('-'))
    {
        Console.Error.WriteLine($"Error: --scenario requires a scenario name. Available: {string.Join(", ", TuiScenarios.AllNames)}");
        return 1;
    }

    var scenario = TuiScenarios.TryCreate(scenarioName);
    if (scenario is null)
    {
        Console.Error.WriteLine($"Error: Unknown scenario '{scenarioName}'. Available: {string.Join(", ", TuiScenarios.AllNames)}");
        return 1;
    }

    using var scenarioUiApp = Application.Create().Init();
    var scenarioApp = new MonopolyTuiApp();
    var persona = new HumanTuiPersona(scenarioUiApp, "Brad", "🎩", scenarioApp);
    scenarioApp.UpdateState(scenario.View, scenario.EventLine, scenario.Dice);

    _ = Task.Run(async () =>
    {
        await Task.Delay(50);
        if (scenarioName.Equals("auction", StringComparison.OrdinalIgnoreCase))
        {
            var aliceId = scenario.View.Players.First(p => p.Name == "Alice").Id;
            int[] aliceBids = [280, 340, 410];
            foreach (var highBid in aliceBids)
            {
                var suggested = highBid + 30;
                IReadOnlyList<GameAction> roundActions =
                [
                    new GameAction.PlaceBid(39, suggested, HighBid: highBid, HighBidderId: aliceId),
                    new GameAction.PassAuction(39),
                ];
                var chosen = await persona.ChooseActionAsync(scenario.View, roundActions);
                if (chosen is GameAction.PassAuction)
                    break;
                await Task.Delay(600);
            }
            scenarioUiApp.Invoke(() => persona.CloseActiveAuction());
        }
        else if (scenarioName.Equals("propose-trade", StringComparison.OrdinalIgnoreCase))
        {
            while (true)
            {
                var chosen = await persona.ChooseActionAsync(scenario.View, scenario.Actions);
                if (chosen is not GameAction.ProposeTrade trade)
                    break;

                var offerVal = trade.OfferedPositions.Sum(p => scenario.View.Tiles[p].Price) + trade.OfferedCash;
                var reqVal = trade.RequestedPositions.Sum(p => scenario.View.Tiles[p].Price) + trade.RequestedCash;
                var gainToOpponent = offerVal - reqVal;
                if (gainToOpponent >= 50)
                    break;

                var targetName = scenario.View.Players.FirstOrDefault(p => p.Id == trade.TargetPlayerId)?.Name ?? "Opponent";
                persona.NotifyTradeRejected(trade, targetName);
            }
        }
        else
        {
            await persona.ChooseActionAsync(scenario.View, scenario.Actions);
        }
        scenarioUiApp.Invoke(() => scenarioUiApp.RequestStop());
    });

    scenarioUiApp.Run(scenarioApp);
    return 0;
}

using var uiApp = Application.Create().Init();
var app = new MonopolyTuiApp();

var auctionOnDecline = false;
var doubleGoOnLanding = false;
var freeParkingPot = true;
var renderDelayMs = 150;
var configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "monopoly", "config.toml");
if (File.Exists(configPath))
{
    foreach (var raw in File.ReadAllLines(configPath))
    {
        var line = raw.Trim();
        if (line.Length == 0 || line.StartsWith('#'))
            continue;
        var eq = line.IndexOf('=');
        if (eq <= 0)
            continue;
        var key = line[..eq].Trim();
        var val = line[(eq + 1)..].Trim().Trim('"');
        switch (key)
        {
            case "auction_on_decline" when bool.TryParse(val, out var b): auctionOnDecline = b; break;
            case "double_go_on_landing" when bool.TryParse(val, out var b): doubleGoOnLanding = b; break;
            case "free_parking_pot" when bool.TryParse(val, out var b): freeParkingPot = b; break;
            case "render_delay_ms" when int.TryParse(val, out var ms) && ms >= 0: renderDelayMs = ms; break;
        }
    }
}

var humanPersona = new HumanTuiPersona(uiApp, "Brad", "🎩", app);
var renderer = new TuiGameRenderer(
    uiApp,
    app,
    TimeSpan.FromMilliseconds(renderDelayMs),
    onTradeRejected: (rejected, v) =>
    {
        var myId = v.Players.FirstOrDefault(p => p.Name == "Brad")?.Id;
        if (myId is not null && rejected.FromPlayerId == myId)
        {
            var targetName = v.Players.FirstOrDefault(p => p.Id == rejected.ToPlayerId)?.Name ?? "Opponent";
            humanPersona.NotifyTradeRejected(
                new GameAction.ProposeTrade(
                    rejected.ToPlayerId,
                    rejected.OfferedCash,
                    rejected.RequestedCash,
                    rejected.OfferedPositions ?? [],
                    rejected.RequestedPositions ?? []),
                targetName);
        }
    },
    doubleGoOnLanding: doubleGoOnLanding);

Func<string, string, IPlayerPersona>[] botFactories =
[
    (n, t) => new SmartBot(n, t, new SmartBotWeights { RiskAppetite = 0.45, TradeCashFlexibility = 1.20 }),
    (n, t) => new SmartBot(n, t),
    (n, t) => new AlwaysBuyBot(n, t),
    (n, t) => new CautiousBot(n, t),
];
Random.Shared.Shuffle(botFactories);

IPlayerPersona[] personas =
[
    humanPersona,
    botFactories[0]("Alice", "🚗"),
    botFactories[1]("Charlie", "🐕"),
    botFactories[2]("Diana", "🚢"),
];

var board = UkEditionLoader.LoadBoard();
var chanceCards = UkEditionLoader.LoadChanceCards().ToArray();
var chestCards = UkEditionLoader.LoadCommunityChestCards().ToArray();
Random.Shared.Shuffle(chanceCards);
Random.Shared.Shuffle(chestCards);
var chance = new Deck(DeckType.Chance, chanceCards);
var communityChest = new Deck(DeckType.CommunityChest, chestCards);
var rules = new GameRules(
    AuctionOnDecline: auctionOnDecline,
    FreeParkingPot: freeParkingPot,
    DoubleGoOnLanding: doubleGoOnLanding);
var engine = new GameEngine(board, chance, communityChest, personas, rules: rules, renderer: renderer);
using var cts = new CancellationTokenSource();

_ = Task.Run(async () =>
{
    try
    {
        await engine.RunAsync(ct: cts.Token);
    }
    catch (OperationCanceledException)
    {
    }
});

uiApp.Run(app);
cts.Cancel();
return 0;

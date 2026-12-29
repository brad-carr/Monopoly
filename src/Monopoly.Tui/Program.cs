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
        await persona.ChooseActionAsync(scenario.View, scenario.Actions);
        scenarioUiApp.Invoke(() => scenarioUiApp.RequestStop());
    });

    scenarioUiApp.Run(scenarioApp);
    return 0;
}

using var uiApp = Application.Create().Init();
var app = new MonopolyTuiApp();

var renderer = new TuiGameRenderer(uiApp, app, TimeSpan.FromMilliseconds(150));

IPlayerPersona[] personas =
[
    new HumanTuiPersona(uiApp, "Brad", "🎩", app),
    new AlwaysBuyBot("Alice", "🚗"),
    new CautiousBot("Charlie", "🐕"),
    new AlwaysBuyBot("Diana", "🚢"),
];

var board = UkEditionLoader.LoadBoard();
var chance = new Deck(DeckType.Chance, UkEditionLoader.LoadChanceCards());
var communityChest = new Deck(DeckType.CommunityChest, UkEditionLoader.LoadCommunityChestCards());
var engine = new GameEngine(board, chance, communityChest, personas, renderer: renderer);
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

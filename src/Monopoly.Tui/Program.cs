using Monopoly.Core.Abstractions;
using Monopoly.Core.Data;
using Monopoly.Core.Engine;
using Monopoly.Core.Model;
using Monopoly.Core.Players;
using Monopoly.Tui;
using Terminal.Gui.App;

using var uiApp = Application.Create().Init();
var app = new MonopolyTuiApp();
var renderer = new TuiGameRenderer(uiApp, app, TimeSpan.FromMilliseconds(150));

IPlayerPersona[] personas =
[
    new AlwaysBuyBot("Alice", "🎩"),
    new CautiousBot("Bob", "🚗"),
    new AlwaysBuyBot("Charlie", "🐕"),
    new CautiousBot("Diana", "🚢"),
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

using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.App;

namespace Monopoly.Tui;

public sealed class HumanTuiPersona(IApplication uiApp, string name, string token = "🎩", MonopolyTuiApp? hostApp = null) : IPlayerPersona
{
    public string Name { get; } = name;
    public string Token { get; } = token;

    public Task<GameAction> ChooseActionAsync(
        GameView view,
        IReadOnlyList<GameAction> validActions,
        CancellationToken ct = default)
    {
        if (validActions.Count == 0)
            return Task.FromResult<GameAction>(new GameAction.EndTurnManagement());

        if (validActions.Count == 1)
            return Task.FromResult(validActions[0]);

        var tcs = new TaskCompletionSource<GameAction>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var reg = ct.Register(() => tcs.TrySetCanceled(ct));

        uiApp.Invoke(() =>
        {
            var (title, prompt) = TuiDialogs.GetPromptForActions(view, validActions);
            var (dialog, _) = TuiDialogs.CreateActionDialog(
                title,
                prompt,
                view,
                validActions,
                action => tcs.TrySetResult(action),
                hostApp?.GetScheme(),
                hostApp?.StatsTableBottomY ?? 0,
                onHighlightChanged: map => hostApp?.SetDimmed(true, map));

            Dictionary<int, Terminal.Gui.Drawing.Color>? highlighted = null;
            if (validActions.OfType<GameAction.AcceptTrade>().FirstOrDefault() is { } trade)
            {
                highlighted = [];
                if (trade.OfferedPositions is not null)
                    foreach (var p in trade.OfferedPositions)
                        highlighted[p] = Terminal.Gui.Drawing.Color.BrightGreen;
                if (trade.RequestedPositions is not null)
                    foreach (var p in trade.RequestedPositions)
                        highlighted[p] = Terminal.Gui.Drawing.Color.BrightRed;
            }
            else if (validActions.OfType<GameAction.PlaceBid>().FirstOrDefault() is { } bid)
            {
                highlighted = new Dictionary<int, Terminal.Gui.Drawing.Color>
                {
                    [bid.Position] = Terminal.Gui.Drawing.Color.BrightCyan,
                };
            }

            hostApp?.SetDimmed(true, highlighted);
            try
            {
                uiApp.Run(dialog);
            }
            finally
            {
                dialog.Dispose();
                hostApp?.SetDimmed(false, null);
            }

            if (!tcs.Task.IsCompleted)
            {
                tcs.TrySetResult(validActions[^1]);
            }
        });

        return tcs.Task;
    }
}

using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.App;

namespace Monopoly.Tui;

public sealed class HumanTuiPersona(IApplication uiApp, string name, string token = "🎩") : IPlayerPersona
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
            var (dialog, _) = TuiDialogs.CreateActionDialog(title, prompt, view, validActions, action =>
            {
                tcs.TrySetResult(action);
            });

            uiApp.Run(dialog);
            dialog.Dispose();

            if (!tcs.Task.IsCompleted)
            {
                tcs.TrySetResult(validActions[^1]);
            }
        });

        return tcs.Task;
    }
}

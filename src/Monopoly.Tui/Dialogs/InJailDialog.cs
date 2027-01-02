using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    private static (Dialog Dialog, ListView List) CreateInJailDialog(
        GameView view,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        var me = (BoardView.LocalPlayerId.HasValue
                ? view.Players.FirstOrDefault(p => p.Id == BoardView.LocalPlayerId.Value)
                : null)
            ?? view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var attempt = (me?.JailTurns ?? 0) + 1;

        var dialog = new Dialog
        {
            Title = $" In Jail — Attempt {attempt} of 3 ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 68,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 6),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var normalAttr = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal);
        var bg = normalAttr.Background;
        var recentBids = new List<string>();
        var rowY = 1;

        void AddSeg(string text, Terminal.Gui.Drawing.Color fg, int x = 1)
        {
            var lbl = new Label
            {
                X = x,
                Y = rowY,
                Width = text.Length,
                Height = 1,
                Text = text,
            };
            lbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(fg, bg)));
            dialog.Add(lbl);
        }

        AddSeg("Choose how to leave Jail this turn:", normalAttr.Foreground);
        rowY++;

        if (me is not null)
        {
            var canPayFine = actions.Any(a => a is GameAction.PayJailFine);
            var fineSuffix = canPayFine ? $" (after {BoardView.ActiveCurrencySymbol}50 fine: {BoardView.ActiveCurrencySymbol}{me.Cash - 50})" : "";
            AddSeg($"Your cash: {BoardView.ActiveCurrencySymbol}{me.Cash}{fineSuffix}", Terminal.Gui.Drawing.Color.Gray);
            rowY++;
        }

        if (actions.OfType<GameAction.UseGetOutOfJailFreeCard>().FirstOrDefault() is { } cardAction)
        {
            var cardBtn = new Button { Text = "Use Card" };
            cardBtn.Accepting += (_, e) =>
            {
                onSelected(cardAction);
                dialog.RequestStop();
                e.Handled = true;
            };
            dialog.AddButton(cardBtn);
        }

        if (actions.OfType<GameAction.PayJailFine>().FirstOrDefault() is { } payAction)
        {
            var payBtn = new Button { Text = $"Pay {BoardView.ActiveCurrencySymbol}50" };
            payBtn.Accepting += (_, e) =>
            {
                onSelected(payAction);
                dialog.RequestStop();
                e.Handled = true;
            };
            dialog.AddButton(payBtn);
        }

        if (actions.OfType<GameAction.RollForJailDouble>().FirstOrDefault() is { } rollAction)
        {
            var rollBtn = new Button { Text = "Roll Doubles", IsDefault = true };
            rollBtn.Accepting += (_, e) =>
            {
                onSelected(rollAction);
                dialog.RequestStop();
                e.Handled = true;
            };
            dialog.AddButton(rollBtn);
        }

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

}

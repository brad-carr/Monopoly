using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    private static (Dialog Dialog, ListView List) CreateIncomeTaxDialog(
        GameView view,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        var chosen = actions
            .Where(a => a is GameAction.PayIncomeTaxFlat or GameAction.PayIncomeTaxPercent)
            .OrderByDescending(a => a switch
            {
                GameAction.PayIncomeTaxFlat f => f.Amount,
                GameAction.PayIncomeTaxPercent p => p.Amount,
                _ => 0,
            })
            .First();

        var amount = chosen switch
        {
            GameAction.PayIncomeTaxFlat f => f.Amount,
            GameAction.PayIncomeTaxPercent p => p.Amount,
            _ => 200,
        };
        var reason = chosen is GameAction.PayIncomeTaxPercent ? "10% of cash" : $"flat {BoardView.ActiveCurrencySymbol}200";
        var me = (BoardView.LocalPlayerId.HasValue
                ? view.Players.FirstOrDefault(p => p.Id == BoardView.LocalPlayerId.Value)
                : null)
            ?? view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);

        var dialog = new Dialog
        {
            Title = " Income Tax ",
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

        var lbl1 = new Label
        {
            X = 1,
            Y = 1,
            Width = Dim.Fill(1),
            Height = 1,
            Text = $"Income Tax due: {BoardView.ActiveCurrencySymbol}{amount} ({reason} — greater of {BoardView.ActiveCurrencySymbol}200 or 10%)",
        };
        lbl1.SetScheme(new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.BrightRed, bg)));
        dialog.Add(lbl1);

        if (me is not null)
        {
            var lbl2 = new Label
            {
                X = 1,
                Y = 2,
                Width = Dim.Fill(1),
                Height = 1,
                Text = $"Your cash: {BoardView.ActiveCurrencySymbol}{me.Cash} (after tax: {BoardView.ActiveCurrencySymbol}{me.Cash - amount})",
            };
            lbl2.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));
            dialog.Add(lbl2);
        }

        var payBtn = new Button { Text = $"Pay {BoardView.ActiveCurrencySymbol}{amount}", IsDefault = true };
        payBtn.Accepting += (_, e) =>
        {
            onSelected(chosen);
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(payBtn);

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

}

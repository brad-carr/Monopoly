using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    private static (Dialog Dialog, ListView List) CreateBuyPropertyDialog(
        GameView view,
        GameAction.BuyProperty buy,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        var tile = view.Tiles[buy.Position];
        var me = (BoardView.LocalPlayerId.HasValue
                ? view.Players.FirstOrDefault(p => p.Id == BoardView.LocalPlayerId.Value)
                : null)
            ?? view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var cashAfter = (me?.Cash ?? 0) - tile.Price;

        var dialog = new Dialog
        {
            Title = $" Buy Property — {tile.Name} ",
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

        void AddSeg(string text, Terminal.Gui.Drawing.Color fg, Terminal.Gui.Drawing.Color? rowBg = null, int x = 1)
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
                new Terminal.Gui.Drawing.Attribute(fg, rowBg ?? bg)));
            dialog.Add(lbl);
        }

        AddSeg($"Face value: {BoardView.ActiveCurrencySymbol}{tile.Price}", normalAttr.Foreground);
        rowY++;

        if (me is not null)
        {
            var prefix = $"Your cash:  {BoardView.ActiveCurrencySymbol}{me.Cash} → ";
            AddSeg(prefix, Terminal.Gui.Drawing.Color.Gray, bg, 1);
            AddSeg(
                $"{BoardView.ActiveCurrencySymbol}{cashAfter}",
                cashAfter >= 200 ? Terminal.Gui.Drawing.Color.BrightGreen : Terminal.Gui.Drawing.Color.BrightYellow,
                bg,
                1 + prefix.Length);
            rowY++;
        }

        if (me is not null)
        {
            foreach (var group in view.GetNewlyCompletedMonopolies(me, [buy.Position]))
            {
                rowY++;
                var (gBg, gFg) = BoardView.GetGroupColors(group);
                var p = "★ Completes your ";
                var pill = $" {group} ";
                AddSeg(p, Terminal.Gui.Drawing.Color.BrightGreen, bg, 1);
                AddSeg(pill, gFg, gBg, 1 + p.Length);
                AddSeg(" monopoly!", Terminal.Gui.Drawing.Color.BrightGreen, bg, 1 + p.Length + pill.Length);
                rowY++;
            }
        }

        var declineAction = actions.FirstOrDefault(a => a is GameAction.DeclineProperty) ?? actions[^1];
        var declineBtn = new Button { Text = "Decline" };
        declineBtn.Accepting += (_, e) =>
        {
            onSelected(declineAction);
            dialog.RequestStop();
            e.Handled = true;
        };

        var buyBtn = new Button { Text = $"Buy {BoardView.ActiveCurrencySymbol}{tile.Price}", IsDefault = true };
        buyBtn.Accepting += (_, e) =>
        {
            onSelected(buy);
            dialog.RequestStop();
            e.Handled = true;
        };

        // Decline first, Buy last so Enter buys by default in Terminal.Gui 2.6
        dialog.AddButton(declineBtn);
        dialog.AddButton(buyBtn);
        buyBtn.SetFocus();
        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                onSelected(declineAction);
                dialog.RequestStop();
                e.Handled = true;
            }
        };

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

}

using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static partial class TuiDialogs
{

    private static (Dialog Dialog, ListView List) CreateIncomingTradeDialog(
        GameView view,
        GameAction.AcceptTrade trade,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        var me = (BoardView.LocalPlayerId.HasValue
                ? view.Players.FirstOrDefault(p => p.Id == BoardView.LocalPlayerId.Value)
                : null)
            ?? view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var from = view.Players.FirstOrDefault(p => p.Id == trade.FromPlayerId);
        var myName = me?.Name ?? "You";
        if (me is not null && BoardView.LocalPlayerId.HasValue && me.Id == BoardView.LocalPlayerId.Value)
            myName = $"{myName} (me)";
        var fromName = from?.Name ?? "Opponent";

        var receivedProps = trade.OfferedPositions ?? [];
        var givenProps = trade.RequestedPositions ?? [];

        var flowLines = new List<string>();
        if (trade.OfferedCash > 0)
            flowLines.Add($"{myName}  ◄──  {BoardView.ActiveCurrencySymbol}{trade.OfferedCash}  ◄──  {fromName}");
        foreach (var pos in receivedProps)
            flowLines.Add($"{myName}  ◄──  {view.Tiles[pos].Name} ({BoardView.ActiveCurrencySymbol}{view.Tiles[pos].Price})  ◄──  {fromName}");

        if (trade.RequestedCash > 0)
            flowLines.Add($"{myName}  ──►  {BoardView.ActiveCurrencySymbol}{trade.RequestedCash}  ──►  {fromName}");
        foreach (var pos in givenProps)
            flowLines.Add($"{myName}  ──►  {view.Tiles[pos].Name} ({BoardView.ActiveCurrencySymbol}{view.Tiles[pos].Price})  ──►  {fromName}");

        var totalPaid = trade.RequestedCash + givenProps.Sum(p => view.Tiles[p].Price);
        var totalReceived = trade.OfferedCash + receivedProps.Sum(p => view.Tiles[p].Price);
        var net = totalReceived - totalPaid;
        var pctText = totalPaid > 0 ? $" / {(net >= 0 ? "+" : "")}{(int)Math.Round(net * 100.0 / totalPaid)}%" : "";
        var totalLine = $"Total: {BoardView.ActiveCurrencySymbol}{totalPaid} paid vs {BoardView.ActiveCurrencySymbol}{totalReceived} received ({(net >= 0 ? "+" : "-")}{BoardView.ActiveCurrencySymbol}{Math.Abs(net)}{pctText} to you)";

        var warningLines = new List<string>();
        if (me is not null && receivedProps.Count > 0)
        {
            foreach (var group in view.GetNewlyCompletedMonopolies(me, receivedProps))
                warningLines.Add($"★ Completes your {group} monopoly!");
        }
        if (from is not null && givenProps.Count > 0)
        {
            foreach (var group in view.GetNewlyCompletedMonopolies(from, givenProps))
                warningLines.Add($"⚠ Gives {fromName} the {group} monopoly!");
        }

        var rowY = 1;
        var dialog = new Dialog
        {
            Title = $" Trade Proposal from {fromName} ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 68,
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var normalAttr = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal);
        var bg = normalAttr.Background;
        var recentBids = new List<string>();

        void AddRow(string text, Terminal.Gui.Drawing.Color fg, Terminal.Gui.Drawing.Color? rowBg = null, int x = 1)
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

        var structuredFlows = new List<(string Arrow, string Item, Terminal.Gui.Drawing.Color Color)>();
        if (trade.OfferedCash > 0)
            structuredFlows.Add(("◄──", $"{BoardView.ActiveCurrencySymbol}{trade.OfferedCash}", Terminal.Gui.Drawing.Color.BrightGreen));
        foreach (var pos in receivedProps)
            structuredFlows.Add(("◄──", $"{view.Tiles[pos].Name} ({BoardView.ActiveCurrencySymbol}{view.Tiles[pos].Price})", Terminal.Gui.Drawing.Color.BrightGreen));
        if (trade.RequestedCash > 0)
            structuredFlows.Add(("──►", $"{BoardView.ActiveCurrencySymbol}{trade.RequestedCash}", Terminal.Gui.Drawing.Color.BrightRed));
        foreach (var pos in givenProps)
            structuredFlows.Add(("──►", $"{view.Tiles[pos].Name} ({BoardView.ActiveCurrencySymbol}{view.Tiles[pos].Price})", Terminal.Gui.Drawing.Color.BrightRed));

        var maxItemWidth = structuredFlows.Count > 0 ? structuredFlows.Max(f => f.Item.Length) : 0;
        foreach (var (arrow, item, color) in structuredFlows)
        {
            var leftPad = (maxItemWidth - item.Length) / 2;
            var centered = new string(' ', leftPad) + item + new string(' ', maxItemWidth - item.Length - leftPad);
            AddRow($"{myName}  {arrow}  {centered}  {arrow}  {fromName}", color);
            rowY++;
        }

        rowY++;
        var totalPrefix = $"Total: {BoardView.ActiveCurrencySymbol}{totalPaid} paid vs {BoardView.ActiveCurrencySymbol}{totalReceived} received ";
        var deltaText = $"({(net >= 0 ? "+" : "-")}{BoardView.ActiveCurrencySymbol}{Math.Abs(net)}{pctText} to you)";
        AddRow(totalPrefix, normalAttr.Foreground, bg, x: 1);
        AddRow(deltaText, net > 0 ? Terminal.Gui.Drawing.Color.BrightGreen : net < 0 ? Terminal.Gui.Drawing.Color.BrightRed : Terminal.Gui.Drawing.Color.Gray, bg, x: 1 + totalPrefix.Length);
        rowY += 2;

        if (me is not null && receivedProps.Count > 0)
        {
            foreach (var group in view.GetNewlyCompletedMonopolies(me, receivedProps))
            {
                var (gBg, gFg) = BoardView.GetGroupColors(group);
                var prefix = "★ Completes your ";
                var pill = $" {group} ";
                AddRow(prefix, Terminal.Gui.Drawing.Color.BrightGreen, bg, x: 1);
                AddRow(pill, gFg, gBg, x: 1 + prefix.Length);
                AddRow(" monopoly!", Terminal.Gui.Drawing.Color.BrightGreen, bg, x: 1 + prefix.Length + pill.Length);
                rowY++;
            }
        }
        if (from is not null && givenProps.Count > 0)
        {
            foreach (var group in view.GetNewlyCompletedMonopolies(from, givenProps))
            {
                var (gBg, gFg) = BoardView.GetGroupColors(group);
                var prefix = $"⚠ Gives {fromName} the ";
                var pill = $" {group} ";
                AddRow(prefix, Terminal.Gui.Drawing.Color.BrightYellow, bg, x: 1);
                AddRow(pill, gFg, gBg, x: 1 + prefix.Length);
                AddRow(" monopoly!", Terminal.Gui.Drawing.Color.BrightYellow, bg, x: 1 + prefix.Length + pill.Length);
                rowY++;
            }
        }

        var labels = actions.Select(a => DescribeAction(a, view)).ToList();
        dialog.Height = Math.Min(24, Math.Max(11, rowY + 6));

        var acceptBtn = new Button
        {
            Text = "Accept",
            IsDefault = true,
        };
        acceptBtn.Accepting += (_, e) =>
        {
            onSelected(trade);
            dialog.RequestStop();
            e.Handled = true;
        };

        var rejectAction = actions.FirstOrDefault(a => a is GameAction.RejectTrade) ?? actions[^1];
        var rejectBtn = new Button
        {
            Text = "Reject",
        };
        rejectBtn.Accepting += (_, e) =>
        {
            onSelected(rejectAction);
            dialog.RequestStop();
            e.Handled = true;
        };

        dialog.AddButton(rejectBtn);
        dialog.AddButton(acceptBtn);

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

}

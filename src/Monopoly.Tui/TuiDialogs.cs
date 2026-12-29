using Monopoly.Core.Abstractions;
using Monopoly.Core.Model;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace Monopoly.Tui;

public static class TuiDialogs
{
    public static string DescribeAction(GameAction action, GameView view)
    {
        string TileName(int pos) => view.Tiles[pos].Name;
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);

        return action switch
        {
            GameAction.BuyProperty b =>
                $"Buy {TileName(b.Position)} (£{view.Tiles[b.Position].Price}" +
                (me is not null ? $", new balance: £{me.Cash - view.Tiles[b.Position].Price})" : ")"),
            GameAction.DeclineProperty d =>
                $"Decline {TileName(d.Position)} (send to auction)",
            GameAction.PayJailFine =>
                "Pay £50 fine to leave Jail",
            GameAction.UseGetOutOfJailFreeCard =>
                "Use Get Out of Jail Free card",
            GameAction.RollForJailDouble =>
                "Roll for doubles",
            GameAction.PayIncomeTaxFlat f =>
                $"Pay flat £{f.Amount}",
            GameAction.PayIncomeTaxPercent pct =>
                $"Pay 10% (£{pct.Amount})",
            GameAction.BuildHouse bh =>
                $"Build on {TileName(bh.Position)} (-£{view.Tiles[bh.Position].HouseCost})",
            GameAction.SellHouse sh =>
                $"Sell house on {TileName(sh.Position)} (+£{view.GetHouseSellProceeds(sh.Position)})",
            GameAction.MortgageProperty mp =>
                $"Mortgage {TileName(mp.Position)} (+£{view.Tiles[mp.Position].MortgageValue})",
            GameAction.UnmortgageProperty up =>
                $"Unmortgage {TileName(up.Position)} (-£{view.GetUnmortgageCost(up.Position)})",
            GameAction.PlaceBid bid =>
                $"Bid £{bid.Amount} on {TileName(bid.Position)}",
            GameAction.PassAuction =>
                "Pass auction",
            GameAction.AcceptTrade =>
                "Accept trade",
            GameAction.RejectTrade =>
                "Reject trade",
            GameAction.EndTurnManagement =>
                "End turn",
            GameAction.DeclareBankruptcy =>
                "Declare bankruptcy",
            _ => action.GetType().Name,
        };
    }

    public static (Dialog Dialog, ListView List) CreateActionDialog(
        string title,
        string prompt,
        GameView view,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyDictionary<int, Terminal.Gui.Drawing.Color>>? onHighlightChanged = null)
    {
        if (actions.OfType<GameAction.AcceptTrade>().FirstOrDefault() is { } accept)
            return CreateIncomingTradeDialog(view, accept, actions, onSelected, scheme, minTop);

        if (actions.OfType<GameAction.ProposeTrade>().FirstOrDefault() is { } propose)
            return CreateProposeTradeDialog(view, propose, actions, onSelected, scheme, minTop, onHighlightChanged);

        var labels = actions.Select(a => DescribeAction(a, view)).ToList();

        var dialog = new Dialog
        {
            Title = title,
            Width = 64,
            Height = Math.Min(20, Math.Max(10, labels.Count + 8)),
        };

        var label = new Label
        {
            X = 1,
            Y = 0,
            Width = Dim.Fill(1),
            Height = 1,
            Text = prompt,
        };

        var list = new ListView
        {
            X = 1,
            Y = 2,
            Width = Dim.Fill(1),
            Height = labels.Count,
            Source = new ListWrapper<string>(new System.Collections.ObjectModel.ObservableCollection<string>(labels)),
        };

        var okBtn = new Button
        {
            Text = "Confirm",
            IsDefault = true,
        };
        okBtn.Accepting += (_, e) =>
        {
            var idx = list.SelectedItem ?? 0;
            if (idx >= 0 && idx < actions.Count)
            {
                onSelected(actions[idx]);
                dialog.RequestStop();
            }
            e.Handled = true;
        };

        dialog.Add(label, list);
        dialog.AddButton(okBtn);
        return (dialog, list);
    }

    public static (string Title, string Prompt) GetPromptForActions(
        GameView view,
        IReadOnlyList<GameAction> actions)
    {
        if (actions.Any(a => a is GameAction.BuyProperty))
        {
            var buy = actions.OfType<GameAction.BuyProperty>().First();
            var tile = view.Tiles[buy.Position];
            return ("Buy Property", $"{tile.Name} — Face value: £{tile.Price}");
        }

        if (actions.Any(a => a is GameAction.RollForJailDouble or GameAction.PayJailFine))
            return ("In Jail", "Choose how to proceed this turn:");

        if (actions.Any(a => a is GameAction.PayIncomeTaxFlat or GameAction.PayIncomeTaxPercent))
            return ("Income Tax", "Choose how to pay Income Tax:");

        if (actions.Any(a => a is GameAction.PlaceBid or GameAction.PassAuction))
        {
            var bid = actions.OfType<GameAction.PlaceBid>().FirstOrDefault();
            var tile = bid is not null ? view.Tiles[bid.Position] : null;
            var high = bid is not null && bid.HighBid > 0 ? $" (Current bid: £{bid.HighBid})" : "";
            return ("Auction", tile is not null ? $"{tile.Name} — Face £{tile.Price}{high}" : "Place your bid:");
        }

        if (actions.Any(a => a is GameAction.AcceptTrade or GameAction.RejectTrade))
            return ("Trade Proposal from", "Review the trade offer:");

        if (actions.Any(a => a is GameAction.ProposeTrade))
            return ("Propose Trade with", "Build your trade offer:");

        return ("Your Turn", "Choose an action:");
    }

    private static (Dialog Dialog, ListView List) CreateIncomingTradeDialog(
        GameView view,
        GameAction.AcceptTrade trade,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var from = view.Players.FirstOrDefault(p => p.Id == trade.FromPlayerId);
        var myName = me?.Name ?? "You";
        var fromName = from?.Name ?? "Opponent";

        var receivedProps = trade.OfferedPositions ?? [];
        var givenProps = trade.RequestedPositions ?? [];

        var flowLines = new List<string>();
        if (trade.OfferedCash > 0)
            flowLines.Add($"{myName}  ◄──  £{trade.OfferedCash}  ◄──  {fromName}");
        foreach (var pos in receivedProps)
            flowLines.Add($"{myName}  ◄──  {view.Tiles[pos].Name} (£{view.Tiles[pos].Price})  ◄──  {fromName}");

        if (trade.RequestedCash > 0)
            flowLines.Add($"{myName}  ──►  £{trade.RequestedCash}  ──►  {fromName}");
        foreach (var pos in givenProps)
            flowLines.Add($"{myName}  ──►  {view.Tiles[pos].Name} (£{view.Tiles[pos].Price})  ──►  {fromName}");

        var totalPaid = trade.RequestedCash + givenProps.Sum(p => view.Tiles[p].Price);
        var totalReceived = trade.OfferedCash + receivedProps.Sum(p => view.Tiles[p].Price);
        var net = totalReceived - totalPaid;
        var pctText = totalPaid > 0 ? $" / {(net >= 0 ? "+" : "")}{(int)Math.Round(net * 100.0 / totalPaid)}%" : "";
        var totalLine = $"Total: £{totalPaid} paid vs £{totalReceived} received ({(net >= 0 ? "+" : "-")}£{Math.Abs(net)}{pctText} to you)";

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
            X = minTop > 0 ? 27 : Pos.Center(),
            Y = minTop > 0 ? minTop + 1 : Pos.Center(),
            Width = 68,
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var normalAttr = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal);
        var bg = normalAttr.Background;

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
            structuredFlows.Add(("◄──", $"£{trade.OfferedCash}", Terminal.Gui.Drawing.Color.BrightGreen));
        foreach (var pos in receivedProps)
            structuredFlows.Add(("◄──", $"{view.Tiles[pos].Name} (£{view.Tiles[pos].Price})", Terminal.Gui.Drawing.Color.BrightGreen));
        if (trade.RequestedCash > 0)
            structuredFlows.Add(("──►", $"£{trade.RequestedCash}", Terminal.Gui.Drawing.Color.BrightRed));
        foreach (var pos in givenProps)
            structuredFlows.Add(("──►", $"{view.Tiles[pos].Name} (£{view.Tiles[pos].Price})", Terminal.Gui.Drawing.Color.BrightRed));

        var maxItemWidth = structuredFlows.Count > 0 ? structuredFlows.Max(f => f.Item.Length) : 0;
        foreach (var (arrow, item, color) in structuredFlows)
        {
            var leftPad = (maxItemWidth - item.Length) / 2;
            var centered = new string(' ', leftPad) + item + new string(' ', maxItemWidth - item.Length - leftPad);
            AddRow($"{myName}  {arrow}  {centered}  {arrow}  {fromName}", color);
            rowY++;
        }

        rowY++;
        var totalPrefix = $"Total: £{totalPaid} paid vs £{totalReceived} received ";
        var deltaText = $"({(net >= 0 ? "+" : "-")}£{Math.Abs(net)}{pctText} to you)";
        AddRow(totalPrefix, normalAttr.Foreground, bg, x: 1);
        AddRow(deltaText, net >= 0 ? Terminal.Gui.Drawing.Color.BrightGreen : Terminal.Gui.Drawing.Color.BrightRed, bg, x: 1 + totalPrefix.Length);
        rowY++;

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

        dialog.AddButton(acceptBtn);
        dialog.AddButton(rejectBtn);

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

    private static (Dialog Dialog, ListView List) CreateProposeTradeDialog(
        GameView view,
        GameAction.ProposeTrade seed,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyDictionary<int, Terminal.Gui.Drawing.Color>>? onHighlightChanged = null)
    {
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var target = view.Players.FirstOrDefault(p => p.Id == seed.TargetPlayerId);
        var targetName = target?.Name ?? "Opponent";

        var myProps = me?.OwnedPositions.Where(view.IsTradeable).ToList() ?? [];
        var theirProps = target?.OwnedPositions.Where(view.IsTradeable).ToList() ?? [];

        var selectedOffer = new HashSet<int>();
        var selectedRequest = new HashSet<int>();

        var dialog = new Dialog
        {
            Title = $" Propose Trade with {targetName} ",
            X = minTop > 0 ? 27 : Pos.Center(),
            Y = minTop > 0 ? minTop + 1 : Pos.Center(),
            Width = 68,
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var rowY = 1;
        var summaryLbl = new Label
        {
            X = 1,
            Width = Dim.Fill(1),
            Height = 1,
            Text = "Total: £0 paid vs £0 received (+£0 to you)",
        };

        void RefreshHighlightsAndSummary()
        {
            var map = new Dictionary<int, Terminal.Gui.Drawing.Color>();
            foreach (var p in selectedOffer)
                map[p] = Terminal.Gui.Drawing.Color.BrightRed;
            foreach (var p in selectedRequest)
                map[p] = Terminal.Gui.Drawing.Color.BrightGreen;
            onHighlightChanged?.Invoke(map);

            var paid = selectedOffer.Sum(p => view.Tiles[p].Price);
            var received = selectedRequest.Sum(p => view.Tiles[p].Price);
            var net = received - paid;
            var pct = paid > 0 ? $" / {(net >= 0 ? "+" : "")}{(int)Math.Round(net * 100.0 / paid)}%" : "";
            summaryLbl.Text = $"Total: £{paid} paid vs £{received} received ({(net >= 0 ? "+" : "-")}£{Math.Abs(net)}{pct} to you)";
        }

        var allTradePos = myProps.Concat(theirProps).ToList();
        var maxNameWidth = allTradePos.Count > 0 ? allTradePos.Max(p => view.Tiles[p].Name.Length) : 0;
        var maxPriceWidth = allTradePos.Count > 0 ? allTradePos.Max(p => view.Tiles[p].Price.ToString().Length) : 0;

        string FormatPropLabel(int pos)
        {
            var tile = view.Tiles[pos];
            return $" {tile.Name.PadRight(maxNameWidth)} (£{tile.Price.ToString().PadLeft(maxPriceWidth)})";
        }

        void AddToggleRow(int pos, HashSet<int> selectedSet)
        {
            var suffix = FormatPropLabel(pos);
            var lbl = new Label
            {
                X = 2,
                Y = rowY++,
                Width = 3 + suffix.Length,
                Height = 1,
                CanFocus = true,
                Text = $"[ ]{suffix}",
            };

            void Toggle()
            {
                if (selectedSet.Add(pos))
                    lbl.Text = $"[x]{suffix}";
                else
                {
                    selectedSet.Remove(pos);
                    lbl.Text = $"[ ]{suffix}";
                }
                RefreshHighlightsAndSummary();
            }

            lbl.MouseEvent += (_, e) =>
            {
                if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                {
                    Toggle();
                    e.Handled = true;
                }
            };
            lbl.KeyDown += (_, e) =>
            {
                if (e.KeyCode is Terminal.Gui.Drivers.KeyCode.Space or Terminal.Gui.Drivers.KeyCode.Enter)
                {
                    Toggle();
                    e.Handled = true;
                }
            };
            dialog.Add(lbl);
        }

        dialog.Add(new Label { X = 1, Y = rowY++, Width = Dim.Fill(1), Height = 1, Text = "You offer:" });
        foreach (var pos in myProps)
            AddToggleRow(pos, selectedOffer);

        rowY++;
        dialog.Add(new Label { X = 1, Y = rowY++, Width = Dim.Fill(1), Height = 1, Text = $"You request from {targetName}:" });
        foreach (var pos in theirProps)
            AddToggleRow(pos, selectedRequest);

        rowY++;
        summaryLbl.Y = rowY++;
        dialog.Add(summaryLbl);

        dialog.Height = Math.Min(26, Math.Max(12, rowY + 5));

        var sendBtn = new Button { Text = "Send Trade", IsDefault = true };
        sendBtn.Accepting += (_, e) =>
        {
            onSelected(new GameAction.ProposeTrade(
                seed.TargetPlayerId,
                OfferedCash: 0,
                RequestedCash: 0,
                OfferedPositions: selectedOffer.ToList(),
                RequestedPositions: selectedRequest.ToList()));
            dialog.RequestStop();
            e.Handled = true;
        };

        var cancelAction = actions.FirstOrDefault(a => a is GameAction.EndTurnManagement) ?? actions[^1];
        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            onSelected(cancelAction);
            dialog.RequestStop();
            e.Handled = true;
        };

        dialog.AddButton(sendBtn);
        dialog.AddButton(cancelBtn);

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }
}

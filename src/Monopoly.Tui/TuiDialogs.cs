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
        Action<IReadOnlyDictionary<int, Terminal.Gui.Drawing.Color>>? onHighlightChanged = null,
        Action<IReadOnlyList<GameAction>>? onBatchSelected = null)
    {
        if (actions.OfType<GameAction.AcceptTrade>().FirstOrDefault() is { } accept)
            return CreateIncomingTradeDialog(view, accept, actions, onSelected, scheme, minTop);

        if (actions.OfType<GameAction.ProposeTrade>().FirstOrDefault() is { } propose)
            return CreateProposeTradeDialog(view, propose, actions, onSelected, scheme, minTop, onHighlightChanged);

        if (actions.OfType<GameAction.PlaceBid>().FirstOrDefault() is { } bid)
            return CreateAuctionDialog(view, bid, actions, onSelected, scheme, minTop);

        if (actions.Any(a => a is GameAction.DeclareBankruptcy { Shortfall: > 0 }) &&
            actions.Any(a => a is GameAction.SellHouse or GameAction.MortgageProperty))
            return CreateRaiseFundsDialog(view, actions, onSelected, scheme, minTop, onHighlightChanged, onBatchSelected);

        if (actions.OfType<GameAction.BuyProperty>().FirstOrDefault() is { } buy)
            return CreateBuyPropertyDialog(view, buy, actions, onSelected, scheme, minTop);

        if (actions.Any(a => a is GameAction.RollForJailDouble or GameAction.PayJailFine or GameAction.UseGetOutOfJailFreeCard))
            return CreateInJailDialog(view, actions, onSelected, scheme, minTop);

        if (actions.Any(a => a is GameAction.PayIncomeTaxFlat or GameAction.PayIncomeTaxPercent))
            return CreateIncomeTaxDialog(view, actions, onSelected, scheme, minTop);

        if (actions.Any(a => a is GameAction.EndTurnManagement))
            return CreateTurnDialog(view, actions, onSelected, scheme, minTop, onHighlightChanged);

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
            return ("Propose Trade", "Build your trade offer:");

        if (actions.Any(a => a is GameAction.DeclareBankruptcy { Shortfall: > 0 }) &&
            actions.Any(a => a is GameAction.SellHouse or GameAction.MortgageProperty))
            return ("Raise Funds", "Select assets to liquidate:");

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
        var neverBtn = new Button
        {
            Text = "Never",
        };
        neverBtn.Accepting += (_, e) =>
        {
            onSelected(rejectAction);
            dialog.RequestStop();
            e.Handled = true;
        };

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

        dialog.AddButton(neverBtn);
        dialog.AddButton(rejectBtn);
        dialog.AddButton(acceptBtn);

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

    public static (Dialog Dialog, ListView List) CreateProposeTradeDialog(
        GameView view,
        GameAction.ProposeTrade seed,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyDictionary<int, Terminal.Gui.Drawing.Color>>? onHighlightChanged = null,
        string? rejectionMessage = null)
    {
        var opponents = view.Players
            .Where(p => p.Id != view.CurrentPlayerId && !p.IsBankrupt && p.Type == AccountType.Player)
            .ToList();
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var target = view.Players.FirstOrDefault(p => p.Id == seed.TargetPlayerId) ?? opponents.FirstOrDefault();
        var targetId = target?.Id ?? seed.TargetPlayerId;
        var myName = me?.Name ?? "You";
        var targetName = target?.Name ?? "Opponent";

        var myProps = me?.OwnedPositions.Where(view.IsTradeable).OrderBy(p => p).ToList() ?? [];
        var theirProps = target?.OwnedPositions.Where(view.IsTradeable).OrderBy(p => p).ToList() ?? [];

        var allTradePos = myProps.Concat(theirProps).ToList();
        var maxNameWidth = allTradePos.Count > 0 ? allTradePos.Max(p => view.Tiles[p].Name.Length) : 0;
        var maxPriceWidth = allTradePos.Count > 0 ? allTradePos.Max(p => view.Tiles[p].Price.ToString().Length) : 0;

        string FormatPropLabel(int pos)
        {
            var tile = view.Tiles[pos];
            return $" {tile.Name.PadRight(maxNameWidth)} (£{tile.Price.ToString().PadLeft(maxPriceWidth)})";
        }

        var selectedOffer = rejectionMessage is not null ? new HashSet<int>(seed.OfferedPositions) : new HashSet<int>();
        var selectedRequest = rejectionMessage is not null ? new HashSet<int>(seed.RequestedPositions) : new HashSet<int>();
        var offeredCash = rejectionMessage is not null ? seed.OfferedCash : 0;
        var requestedCash = rejectionMessage is not null ? seed.RequestedCash : 0;
        var cashError = "";
        var focusRequestField = false;
        var step = rejectionMessage is not null ? 2 : opponents.Count > 1 ? -1 : 0; // -1 = Opponent, 0 = Offer, 1 = Request, 2 = Cash, 3 = Confirm

        Action<string>? dialogTitleUpdate = null;

        void SetTarget(AccountSnapshot chosen)
        {
            if (chosen.Id == targetId)
                return;
            target = chosen;
            targetId = chosen.Id;
            targetName = chosen.Name;
            theirProps = target.OwnedPositions.Where(view.IsTradeable).OrderBy(p => p).ToList();
            allTradePos = myProps.Concat(theirProps).ToList();
            maxNameWidth = allTradePos.Count > 0 ? allTradePos.Max(p => view.Tiles[p].Name.Length) : 0;
            maxPriceWidth = allTradePos.Count > 0 ? allTradePos.Max(p => view.Tiles[p].Price.ToString().Length) : 0;
            selectedRequest.Clear();
            requestedCash = 0;
            cashError = "";
            dialogTitleUpdate?.Invoke($" Propose Trade with {targetName} ");
        }

        ListView? partnerList = null;

        var dialog = new Dialog
        {
            Title = step == -1 ? " Propose Trade " : $" Propose Trade with {targetName} ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 68,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 6),
        };
        dialogTitleUpdate = t => dialog.Title = t;
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var normalAttr = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal);
        var bg = normalAttr.Background;
        var recentBids = new List<string>();

        var contentContainer = new View
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Auto(DimAutoStyle.Content),
            CanFocus = true,
        };
        dialog.Add(contentContainer);

        var cancelAction = actions.FirstOrDefault(a => a is GameAction.EndTurnManagement) ?? actions[^1];

        var backBtn = new Button { Text = "Back" };
        var nextBtn = new Button { Text = "Next", IsDefault = true };
        var cancelBtn = new Button { Text = "Cancel" };

        void UpdateHighlights()
        {
            var map = new Dictionary<int, Terminal.Gui.Drawing.Color>();
            foreach (var p in selectedOffer)
                map[p] = Terminal.Gui.Drawing.Color.BrightRed;
            foreach (var p in selectedRequest)
                map[p] = Terminal.Gui.Drawing.Color.BrightGreen;
            onHighlightChanged?.Invoke(map);
        }

        Label? deltaLbl = null;

        void UpdateDelta()
        {
            if (deltaLbl is null)
                return;
            var paid = offeredCash + selectedOffer.Sum(p => view.Tiles[p].Price);
            var received = requestedCash + selectedRequest.Sum(p => view.Tiles[p].Price);
            var net = received - paid;
            var pct = paid > 0 ? $" / {(net >= 0 ? "+" : "")}{(int)Math.Round(net * 100.0 / paid)}%" : "";
            var deltaColor = net > 0
                ? Terminal.Gui.Drawing.Color.BrightGreen
                : net < 0
                    ? Terminal.Gui.Drawing.Color.BrightRed
                    : Terminal.Gui.Drawing.Color.Gray;
            deltaLbl.Text = $"Total: £{paid} paid vs £{received} received ({(net >= 0 ? "+" : "-")}£{Math.Abs(net)}{pct} to you)";
            deltaLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(deltaColor, bg)));
            deltaLbl.SetNeedsDraw();
        }

        void RenderStep()
        {
            contentContainer.RemoveAll();
            var rowY = 0;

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
                contentContainer.Add(lbl);
            }

            // Breadcrumb row
            string[] crumbs = ["Offer", "Request", "Cash", "Confirm"];
            var bx = 1;
            var isPartnerStep = step == -1;
            AddSeg(
                " Opponent ",
                isPartnerStep ? Terminal.Gui.Drawing.Color.Black : Terminal.Gui.Drawing.Color.White,
                isPartnerStep ? Terminal.Gui.Drawing.Color.BrightCyan : new Terminal.Gui.Drawing.Color(49, 50, 68),
                bx);
            bx += "Opponent".Length + 2;
            for (var i = 0; i < crumbs.Length; i++)
            {
                AddSeg(" ▸ ", Terminal.Gui.Drawing.Color.Gray, bg, bx);
                bx += 3;
                var isCurrent = i == step;
                AddSeg(
                    $" {crumbs[i]} ",
                    isCurrent ? Terminal.Gui.Drawing.Color.Black : Terminal.Gui.Drawing.Color.Gray,
                    isCurrent ? Terminal.Gui.Drawing.Color.BrightCyan : bg,
                    bx);
                bx += crumbs[i].Length + 2;
            }
            rowY += 2;

            if (!string.IsNullOrEmpty(rejectionMessage))
            {
                var rejText = $"⚠ {rejectionMessage}";
                var rejLbl = new Label
                {
                    X = 1,
                    Y = rowY,
                    Width = rejText.Length,
                    Height = 1,
                    Text = rejText,
                };
                rejLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.BrightRed, bg, Terminal.Gui.Drawing.TextStyle.Italic)));
                contentContainer.Add(rejLbl);
                rowY += 2;
            }

            if (step == -1)
            {
                dialog.Title = " Propose Trade — Choose Partner ";
                var maxOppName = opponents.Max(o => o.Name.Length);
                var maxOppCash = opponents.Max(o => o.Cash.ToString().Length);
                var items = new System.Collections.ObjectModel.ObservableCollection<string>(
                    opponents.Select(o => $" {o.Name.PadRight(maxOppName)}  (£{o.Cash.ToString().PadLeft(maxOppCash)})"));
                var initialIdx = Math.Max(0, opponents.FindIndex(o => o.Id == targetId));
                partnerList = new ListView
                {
                    X = 2,
                    Y = rowY,
                    Width = Dim.Fill(2),
                    Height = Math.Max(1, opponents.Count),
                    Source = new ListWrapper<string>(items),
                    CanFocus = true,
                    SelectedItem = initialIdx,
                };
                partnerList.Accepting += (_, e) =>
                {
                    Advance();
                    e.Handled = true;
                };
                contentContainer.Add(partnerList);
                rowY += Math.Max(1, opponents.Count) + 1;
                partnerList.SetFocus();
                backBtn.Visible = false;
                nextBtn.Text = "Next";
                return;
            }
            else
            {
                dialog.Title = $" Propose Trade with {targetName} ";
                backBtn.Visible = true;
            }

            void AddToggleRow(int pos, HashSet<int> selectedSet)
            {
                var suffix = FormatPropLabel(pos);
                var isChecked = selectedSet.Contains(pos);
                var rowColor = view.Tiles[pos].ColorGroup;
                var checkFg = rowColor != ColorGroup.None
                    ? BoardView.GetGroupAccentColor(rowColor, bg)
                    : normalAttr.Foreground;
                var checkLbl = new Label
                {
                    X = 2,
                    Y = rowY,
                    Width = 3,
                    Height = 1,
                    CanFocus = false,
                    Text = isChecked ? "[x]" : "[ ]",
                };
                checkLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(checkFg, bg)));
                contentContainer.Add(checkLbl);

                var lbl = new Label
                {
                    X = 5,
                    Y = rowY++,
                    Width = suffix.Length,
                    Height = 1,
                    CanFocus = true,
                    Text = suffix,
                };

                void Toggle()
                {
                    if (selectedSet.Add(pos))
                        checkLbl.Text = "[x]";
                    else
                    {
                        selectedSet.Remove(pos);
                        checkLbl.Text = "[ ]";
                    }
                    checkLbl.SetNeedsDraw();
                    UpdateHighlights();
                    UpdateDelta();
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
                    if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                    {
                        Toggle();
                        e.Handled = true;
                    }
                    else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Enter)
                    {
                        Advance();
                        e.Handled = true;
                    }
                };
                lbl.HasFocusChanged += (_, _) => UpdateHighlights();
                contentContainer.Add(lbl);
            }

            if (step == 0)
            {
                AddSeg("Select properties to offer:", normalAttr.Foreground);
                rowY++;
                if (myProps.Count == 0)
                {
                    AddSeg(" (none available)", Terminal.Gui.Drawing.Color.Gray);
                    rowY++;
                    nextBtn.SetFocus();
                }
                else
                {
                    foreach (var pos in myProps)
                        AddToggleRow(pos, selectedOffer);
                }
            }
            else if (step == 1)
            {
                AddSeg($"Select properties to request from {targetName}:", normalAttr.Foreground);
                rowY++;
                if (theirProps.Count == 0)
                {
                    AddSeg(" (none available)", Terminal.Gui.Drawing.Color.Gray);
                    rowY++;
                    nextBtn.SetFocus();
                }
                else
                {
                    foreach (var pos in theirProps)
                        AddToggleRow(pos, selectedRequest);
                }
            }
            else if (step == 2)
            {
                void AttachNumericFilter(TextField field, Action<int> onValue)
                {
                    field.KeyDown += (_, e) =>
                    {
                        if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Enter)
                        {
                            Advance();
                            e.Handled = true;
                            return;
                        }
                        if (e.KeyCode is >= Terminal.Gui.Drivers.KeyCode.A and <= Terminal.Gui.Drivers.KeyCode.Z)
                        {
                            e.Handled = true;
                            return;
                        }
                    };
                    field.TextChanged += (_, _) =>
                    {
                        var digits = new string(field.Text.Where(char.IsAsciiDigit).ToArray());
                        if (digits.Length > 5)
                            digits = digits[..5];
                        if (digits != field.Text)
                        {
                            field.Text = digits;
                            return;
                        }
                        onValue(int.TryParse(digits, out var val) && val >= 0 ? val : 0);
                    };
                }

                AddSeg("Cash offer (£):", normalAttr.Foreground);
                var offerField = new TextField
                {
                    X = 20,
                    Y = rowY,
                    Width = 7,
                    Text = offeredCash > 0 ? offeredCash.ToString() : "0",
                };
                AttachNumericFilter(offerField, val =>
                {
                    offeredCash = val;
                    UpdateDelta();
                });
                contentContainer.Add(offerField);
                AddSeg($"(max £{me?.Cash ?? 0})", Terminal.Gui.Drawing.Color.Gray, bg, 29);
                rowY += 2;

                AddSeg("Cash request (£):", normalAttr.Foreground);
                var reqField = new TextField
                {
                    X = 20,
                    Y = rowY,
                    Width = 7,
                    Text = requestedCash > 0 ? requestedCash.ToString() : "0",
                };
                AttachNumericFilter(reqField, val =>
                {
                    requestedCash = val;
                    UpdateDelta();
                });
                contentContainer.Add(reqField);
                AddSeg($"(max £{target?.Cash ?? 0})", Terminal.Gui.Drawing.Color.Gray, bg, 29);
                rowY++;

                if (!string.IsNullOrEmpty(cashError))
                {
                    rowY++;
                    AddSeg(cashError, Terminal.Gui.Drawing.Color.BrightRed);
                    rowY++;
                }
            }
            else
            {
                var allConfirmProps = selectedOffer.Concat(selectedRequest).ToList();
                var confirmNameW = allConfirmProps.Count > 0
                    ? Math.Max(4, allConfirmProps.Max(p => view.Tiles[p].Name.Length))
                    : 4;
                var allAmounts = new List<int>();
                if (offeredCash > 0) allAmounts.Add(offeredCash);
                if (requestedCash > 0) allAmounts.Add(requestedCash);
                foreach (var p in allConfirmProps) allAmounts.Add(view.Tiles[p].Price);
                var confirmPriceW = allAmounts.Count > 0 ? allAmounts.Max(a => a.ToString().Length) : 0;

                string FormatCashFlow(int amount) =>
                    $"{"Cash".PadRight(confirmNameW)} (£{amount.ToString().PadLeft(confirmPriceW)})";

                string FormatPropFlow(int pos)
                {
                    var tile = view.Tiles[pos];
                    return $"{tile.Name.PadRight(confirmNameW)} (£{tile.Price.ToString().PadLeft(confirmPriceW)})";
                }

                var flows = new List<(string Arrow, string Item, Terminal.Gui.Drawing.Color Color)>();
                if (offeredCash > 0)
                    flows.Add(("──►", FormatCashFlow(offeredCash), Terminal.Gui.Drawing.Color.BrightRed));
                foreach (var pos in selectedOffer)
                    flows.Add(("──►", FormatPropFlow(pos), Terminal.Gui.Drawing.Color.BrightRed));
                if (requestedCash > 0)
                    flows.Add(("◄──", FormatCashFlow(requestedCash), Terminal.Gui.Drawing.Color.BrightGreen));
                foreach (var pos in selectedRequest)
                    flows.Add(("◄──", FormatPropFlow(pos), Terminal.Gui.Drawing.Color.BrightGreen));

                if (flows.Count == 0)
                {
                    AddSeg("(No properties or cash selected)", Terminal.Gui.Drawing.Color.Gray);
                    rowY++;
                }
                else
                {
                    var maxItemWidth = flows.Max(f => f.Item.Length);
                    foreach (var (arrow, item, color) in flows)
                    {
                        var leftPad = (maxItemWidth - item.Length) / 2;
                        var centered = new string(' ', leftPad) + item + new string(' ', maxItemWidth - item.Length - leftPad);
                        AddSeg($"{myName}  {arrow}  {centered}  {arrow}  {targetName}", color);
                        rowY++;
                    }
                }

                rowY++;
                var paid = offeredCash + selectedOffer.Sum(p => view.Tiles[p].Price);
                var received = requestedCash + selectedRequest.Sum(p => view.Tiles[p].Price);
                var net = received - paid;
                var pct = paid > 0 ? $" / {(net >= 0 ? "+" : "")}{(int)Math.Round(net * 100.0 / paid)}%" : "";
                var prefix = $"Total: £{paid} paid vs £{received} received ";
                var delta = $"({(net >= 0 ? "+" : "-")}£{Math.Abs(net)}{pct} to you)";
                AddSeg(prefix, normalAttr.Foreground, bg, 1);
                AddSeg(delta, net > 0 ? Terminal.Gui.Drawing.Color.BrightGreen : net < 0 ? Terminal.Gui.Drawing.Color.BrightRed : Terminal.Gui.Drawing.Color.Gray, bg, 1 + prefix.Length);
                rowY += 2;

                static IReadOnlyList<ColorGroup> GetPostTradeMonopolies(
                    GameView v,
                    AccountSnapshot player,
                    IReadOnlyCollection<int> gained,
                    IReadOnlyCollection<int> lost)
                {
                    var before = player.OwnedPositions.ToHashSet();
                    var after = new HashSet<int>(before);
                    after.ExceptWith(lost);
                    after.UnionWith(gained);

                    return v.Tiles
                        .Where(t => t.ColorGroup != ColorGroup.None)
                        .GroupBy(t => t.ColorGroup)
                        .Where(g => !g.All(t => before.Contains(t.Position)) && g.All(t => after.Contains(t.Position)))
                        .Select(g => g.Key)
                        .ToList();
                }

                void AddMonopolySummary(string prefix, IReadOnlyList<ColorGroup> groups, Terminal.Gui.Drawing.Color textColor)
                {
                    if (groups.Count == 0)
                        return;
                    var col = 1;
                    AddSeg(prefix, textColor, bg, col);
                    col += prefix.Length;
                    for (var gi = 0; gi < groups.Count; gi++)
                    {
                        var (gBg, gFg) = BoardView.GetGroupColors(groups[gi]);
                        var pill = $" {groups[gi]} ";
                        AddSeg(pill, gFg, gBg, col);
                        col += pill.Length;
                        if (gi < groups.Count - 1)
                        {
                            AddSeg(" ", textColor, bg, col);
                            col++;
                        }
                    }
                    AddSeg(groups.Count == 1 ? " monopoly!" : " monopolies!", textColor, bg, col);
                    rowY++;
                }

                if (me is not null && selectedRequest.Count > 0)
                    AddMonopolySummary("★ Completes your ", GetPostTradeMonopolies(view, me, selectedRequest, selectedOffer), Terminal.Gui.Drawing.Color.BrightGreen);

                if (target is not null && selectedOffer.Count > 0)
                    AddMonopolySummary($"⚠ Gives {targetName} the ", GetPostTradeMonopolies(view, target, selectedOffer, selectedRequest), Terminal.Gui.Drawing.Color.BrightYellow);
            }

            backBtn.Enabled = step > 0;
            if (step >= 0 && step <= 2)
            {
                rowY++;
                deltaLbl = new Label
                {
                    X = 1,
                    Y = rowY++,
                    Width = Dim.Fill(1),
                    Height = 1,
                };
                contentContainer.Add(deltaLbl);
                UpdateDelta();
            }
            else
            {
                deltaLbl = null;
            }

            nextBtn.Text = step == 3 ? "Send Trade" : "Next";
            if (step == 3 && minTop > 0 && dialog.App?.Screen.Height is { } screenH && screenH > 0)
            {
                var estimatedHeight = rowY + 6;
                var maxTop = Math.Max(0, screenH - estimatedHeight - 1);
                if (maxTop < minTop + 1)
                    dialog.Y = maxTop;
            }
            contentContainer.SetNeedsLayout();
            contentContainer.SetNeedsDraw();
            dialog.SetNeedsLayout();
            dialog.SetNeedsDraw();
            if (step is 0 or 1 && contentContainer.SubViews.FirstOrDefault(v => v.CanFocus) is { } firstFocusable)
                firstFocusable.SetFocus();
            else if (step == 2)
            {
                var fields = contentContainer.SubViews.OfType<TextField>().ToList();
                var targetField = focusRequestField && fields.Count > 1 ? fields[1] : fields.FirstOrDefault();
                targetField?.SetFocus();
            }
        }

        backBtn.Accepting += (_, e) =>
        {
            if (step > 0)
            {
                step--;
                RenderStep();
            }
            e.Handled = true;
        };

        void Advance()
        {
            if (step == 2)
            {
                var maxOffer = me?.Cash ?? 0;
                var maxRequest = target?.Cash ?? 0;
                if (offeredCash > maxOffer)
                {
                    cashError = $"⚠ You only have £{maxOffer} cash to offer.";
                    focusRequestField = false;
                    RenderStep();
                    return;
                }
                if (requestedCash > maxRequest)
                {
                    cashError = $"⚠ {targetName} only has £{maxRequest} cash available.";
                    focusRequestField = true;
                    RenderStep();
                    return;
                }
                if (offeredCash > 0 && requestedCash > 0)
                {
                    cashError = "⚠ Enter cash on one side only (offer OR request).";
                    focusRequestField = false;
                    RenderStep();
                    return;
                }
                if (selectedOffer.Count == 0 && offeredCash == 0)
                {
                    cashError = "⚠ Offer at least one property or some cash.";
                    focusRequestField = false;
                    RenderStep();
                    return;
                }
                if (selectedRequest.Count == 0 && requestedCash == 0)
                {
                    cashError = $"⚠ Request at least one property or some cash from {targetName}.";
                    focusRequestField = true;
                    RenderStep();
                    return;
                }
                cashError = "";
                focusRequestField = false;
            }

            if (step == -1)
            {
                if (partnerList?.SelectedItem is { } idx && idx >= 0 && idx < opponents.Count)
                    SetTarget(opponents[idx]);
                step = 0;
                RenderStep();
                return;
            }

            if (step < 3)
            {
                step++;
                RenderStep();
            }
            else
            {
                onSelected(new GameAction.ProposeTrade(
                    targetId,
                    OfferedCash: offeredCash,
                    RequestedCash: requestedCash,
                    OfferedPositions: selectedOffer.ToList(),
                    RequestedPositions: selectedRequest.ToList()));
                dialog.RequestStop();
            }
        }

        nextBtn.Accepting += (_, e) =>
        {
            Advance();
            e.Handled = true;
        };

        dialog.Accepting += (_, e) =>
        {
            Advance();
            e.Handled = true;
        };

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Enter)
            {
                Advance();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc && step > (opponents.Count > 1 ? -1 : 0))
            {
                step--;
                RenderStep();
                e.Handled = true;
            }
        };

        cancelBtn.Accepting += (_, e) =>
        {
            onSelected(cancelAction);
            dialog.RequestStop();
            e.Handled = true;
        };

        dialog.AddButton(cancelBtn);
        dialog.AddButton(backBtn);
        dialog.AddButton(nextBtn);

        RenderStep();

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

    private static (Dialog Dialog, ListView List) CreateAuctionDialog(
        GameView view,
        GameAction.PlaceBid bid,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        var (dialog, _) = CreatePersistentAuctionDialog(view, bid, actions, onSelected, scheme, minTop, closeOnBid: true);
        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

    public static (Dialog Dialog, Action<GameView, GameAction.PlaceBid, IReadOnlyList<GameAction>, Action<GameAction>> Update) CreatePersistentAuctionDialog(
        GameView view,
        GameAction.PlaceBid initialBid,
        IReadOnlyList<GameAction> initialActions,
        Action<GameAction> initialOnSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        bool closeOnBid = false,
        bool defaultToWithdraw = false)
    {
        var initialTile = view.Tiles[initialBid.Position];
        var dialog = new Dialog
        {
            Title = $" Auction — {initialTile.Name} ",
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

        var content = new View
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Auto(DimAutoStyle.Content),
        };
        dialog.Add(content);

        Action<GameAction> currentOnSelected = initialOnSelected;
        IReadOnlyList<GameAction> currentActions = initialActions;
        GameAction.PlaceBid currentBid = initialBid;

        var waitingForRound = false;
        var passBtn = new Button { Text = "Pass" };
        var bidBtn = new Button { Text = $"Bid £{initialBid.Amount}", IsDefault = true };

        passBtn.Accepting += (_, e) =>
        {
            var passAction = currentActions.FirstOrDefault(a => a is GameAction.PassAuction) ?? currentActions[^1];
            currentOnSelected(passAction);
            dialog.RequestStop();
            e.Handled = true;
        };

        bidBtn.Accepting += (_, e) =>
        {
            if (waitingForRound)
            {
                e.Handled = true;
                return;
            }
            var cb = currentOnSelected;
            var chosen = currentBid;
            if (closeOnBid)
                dialog.RequestStop();
            else
            {
                waitingForRound = true;
                bidBtn.Text = "Waiting…";
                dialog.SetNeedsDraw();
            }
            cb(chosen);
            e.Handled = true;
        };

        // Terminal.Gui 2.6 gives default arrows (► ◄) to the last button added
        if (defaultToWithdraw)
        {
            dialog.AddButton(bidBtn);
            dialog.AddButton(passBtn);
        }
        else
        {
            dialog.AddButton(passBtn);
            dialog.AddButton(bidBtn);
        }

        void Render(GameView v, GameAction.PlaceBid bid, IReadOnlyList<GameAction> actions, Action<GameAction> onSelected)
        {
            currentBid = bid;
            currentActions = actions;
            currentOnSelected = onSelected;

            content.RemoveAll();
            var tile = v.Tiles[bid.Position];
            var me = v.Players.FirstOrDefault(p => p.Id == v.CurrentPlayerId);
            var highBidder = bid.HighBidderId is { } hid
                ? v.Players.FirstOrDefault(p => p.Id == hid)?.Name ?? "Unknown"
                : null;

            dialog.Title = $" Auction — {tile.Name} ";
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
                content.Add(lbl);
            }

            AddSeg($"Face value: £{tile.Price}", normalAttr.Foreground);
            rowY++;

            if (bid.HighBid > 0)
            {
                var bidderSuffix = highBidder is not null ? $" ({highBidder})" : "";
                var bidderName = highBidder ?? "";
                var entry = $"{bidderName}\0{bid.HighBid}";
                if (recentBids.Count == 0 || recentBids[^1] != entry)
                {
                    recentBids.Add(entry);
                    if (recentBids.Count > 4)
                        recentBids.RemoveAt(0);
                }
                AddSeg($"Current bid: £{bid.HighBid}{bidderSuffix}", Terminal.Gui.Drawing.Color.BrightYellow);
                if (recentBids.Count > 1)
                {
                    var parts = new List<string>();
                    string? prevBidder = null;
                    foreach (var raw in recentBids.AsEnumerable().Reverse())
                    {
                        var sep = raw.IndexOf('\0');
                        var b = sep >= 0 ? raw[..sep] : "";
                        var amt = sep >= 0 ? raw[(sep + 1)..] : raw;
                        if (b == prevBidder && parts.Count > 0)
                            parts[^1] += $", £{amt}";
                        else
                            parts.Add(string.IsNullOrEmpty(b) ? $"£{amt}" : $"{b} £{amt}");
                        prevBidder = b;
                    }
                    rowY++;
                    AddSeg($"Recent: {string.Join(" · ", parts)}", Terminal.Gui.Drawing.Color.Gray);
                }
            }
            else
            {
                AddSeg("Current bid: (no bids yet)", Terminal.Gui.Drawing.Color.Gray);
            }
            rowY++;

            if (me is not null)
            {
                AddSeg($"Your cash: £{me.Cash} (after bid: £{me.Cash - bid.Amount})", Terminal.Gui.Drawing.Color.Gray);
                rowY++;
            }

            rowY++;
            var diff = bid.Amount - tile.Price;
            var pct = tile.Price > 0 ? (int)Math.Round(diff * 100.0 / tile.Price) : 0;
            var bidPrefix = $"Suggested bid: £{bid.Amount} ";
            var deltaText = diff == 0
                ? "(£0 / 0% vs face)"
                : diff < 0
                    ? $"(-£{Math.Abs(diff)} / {pct}% vs face)"
                    : $"(+£{diff} / +{pct}% vs face)";
            var deltaColor = diff < 0
                ? Terminal.Gui.Drawing.Color.BrightGreen
                : diff > 0
                    ? Terminal.Gui.Drawing.Color.BrightRed
                    : Terminal.Gui.Drawing.Color.Gray;
            AddSeg(bidPrefix, normalAttr.Foreground, bg, 1);
            AddSeg(deltaText, deltaColor, bg, 1 + bidPrefix.Length);
            rowY++;

            if (me is not null)
            {
                foreach (var group in v.GetNewlyCompletedMonopolies(me, [bid.Position]))
                {
                    var (gBg, gFg) = BoardView.GetGroupColors(group);
                    var p = "★ Winning completes your ";
                    var pill = $" {group} ";
                    AddSeg(p, Terminal.Gui.Drawing.Color.BrightGreen, bg, 1);
                    AddSeg(pill, gFg, gBg, 1 + p.Length);
                    AddSeg(" monopoly!", Terminal.Gui.Drawing.Color.BrightGreen, bg, 1 + p.Length + pill.Length);
                    rowY++;
                }
            }
            if (bid.HighBidderId is { } hbId && hbId != v.CurrentPlayerId)
            {
                var bidderPlayer = v.Players.FirstOrDefault(p => p.Id == hbId);
                if (bidderPlayer is not null)
                {
                    foreach (var group in v.GetNewlyCompletedMonopolies(bidderPlayer, [bid.Position]))
                    {
                        var (gBg, gFg) = BoardView.GetGroupColors(group);
                        var p = $"⚠ Gives {bidderPlayer.Name} the ";
                        var pill = $" {group} ";
                        AddSeg(p, Terminal.Gui.Drawing.Color.BrightYellow, bg, 1);
                        AddSeg(pill, gFg, gBg, 1 + p.Length);
                        AddSeg(" monopoly!", Terminal.Gui.Drawing.Color.BrightYellow, bg, 1 + p.Length + pill.Length);
                        rowY++;
                    }
                }
            }

            waitingForRound = false;
            if (bid.Amount == 0)
            {
                AddSeg("⚠ Out of funds — you can only pass.", Terminal.Gui.Drawing.Color.BrightRed);
                rowY++;
                bidBtn.Text = "Out of funds";
                bidBtn.Enabled = false;
                bidBtn.IsDefault = false;
                passBtn.IsDefault = true;
                passBtn.SetFocus();
                return;
            }

            bidBtn.Enabled = true;
            bidBtn.Text = $"Bid £{bid.Amount}";
            bidBtn.SetFocus();
            content.SetNeedsLayout();
            content.SetNeedsDraw();
            dialog.SetNeedsLayout();
            dialog.SetNeedsDraw();
        }

        var hasPlacedBid = false;

        Render(view, initialBid, initialActions, initialOnSelected);
        if (defaultToWithdraw)
        {
            bidBtn.IsDefault = false;
            passBtn.IsDefault = true;
            passBtn.SetFocus();
        }
        return (dialog, (v, bid, actions, onSelected) =>
        {
            hasPlacedBid = true;
            Render(v, bid, actions, onSelected);
            if (hasPlacedBid)
            {
                passBtn.IsDefault = false;
                bidBtn.IsDefault = true;
                bidBtn.SetFocus();
            }
        });
    }

    public static (Dialog Dialog, ListView List) CreateRaiseFundsDialog(
        GameView view,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyDictionary<int, Terminal.Gui.Drawing.Color>>? onHighlightChanged = null,
        Action<IReadOnlyList<GameAction>>? onBatchSelected = null)
    {
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var currentCash = me?.Cash ?? 0;
        var bankruptAction = actions.OfType<GameAction.DeclareBankruptcy>().FirstOrDefault();
        var shortfall = bankruptAction?.Shortfall ?? 0;

        var raiseActions = actions
            .Where(a => a is GameAction.SellHouse or GameAction.MortgageProperty)
            .ToList();

        int ActionPos(GameAction a) => a switch
        {
            GameAction.SellHouse s => s.Position,
            GameAction.MortgageProperty m => m.Position,
            _ => -1,
        };

        int ActionProceeds(GameAction a) => a switch
        {
            GameAction.SellHouse s => view.GetHouseSellProceeds(s.Position),
            GameAction.MortgageProperty m => view.Tiles[m.Position].MortgageValue,
            _ => 0,
        };

        string ActionName(GameAction a) => a switch
        {
            GameAction.SellHouse s => $"Sell ⌂ {view.Tiles[s.Position].Name}",
            GameAction.MortgageProperty m => $"Mortgage {view.Tiles[m.Position].Name}",
            _ => a.GetType().Name,
        };

        var maxNameW = raiseActions.Count > 0 ? raiseActions.Max(a => ActionName(a).Length) : 0;
        var maxAmtW = raiseActions.Count > 0 ? raiseActions.Max(a => ActionProceeds(a).ToString().Length) : 0;

        var selectedCounts = new int[raiseActions.Count];
        var houseCounts = raiseActions.Select(a => a is GameAction.SellHouse s
            ? Math.Max(1, view.Properties.FirstOrDefault(p => p.Position == s.Position)?.Houses ?? 1)
            : 0).ToArray();
        // For SellHouse rows, allow stepping 0..houses AND one extra step (houses + 1) to sell all + mortgage
        var maxCounts = raiseActions.Select((a, idx) => a is GameAction.SellHouse
            ? houseCounts[idx] + 1
            : 1).ToArray();

        int StepProceeds(int idx, int step)
        {
            var a = raiseActions[idx];
            if (a is GameAction.SellHouse s)
            {
                var h = houseCounts[idx];
                var unit = view.GetHouseSellProceeds(s.Position);
                return step <= h
                    ? step * unit
                    : (h * unit) + view.Tiles[s.Position].MortgageValue;
            }
            return step > 0 ? ActionProceeds(a) : 0;
        }

        var dialog = new Dialog
        {
            Title = shortfall > 0 ? $" Raise Funds — Shortfall £{shortfall} " : " Raise Funds ",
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

        var content = new View
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Auto(DimAutoStyle.Content),
            CanFocus = true,
        };
        dialog.Add(content);

        var rowY = 1;
        var footerLbl = new Label
        {
            X = 1,
            Width = Dim.Fill(1),
            Height = 1,
        };
        var hintContainer = new View
        {
            X = 1,
            Width = Dim.Fill(1),
            Height = 1,
        };

        void UpdateKeyHint(int focusedIdx)
        {
            hintContainer.RemoveAll();
            var hx = 0;
            void AddHint(string text, Terminal.Gui.Drawing.Color fg)
            {
                var h = new Label
                {
                    X = hx,
                    Y = 0,
                    Width = text.Length,
                    Height = 1,
                    Text = text,
                };
                h.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(fg, bg)));
                hintContainer.Add(h);
                hx += text.Length;
            }

            if (focusedIdx >= 0 && focusedIdx < raiseActions.Count && raiseActions[focusedIdx] is GameAction.SellHouse)
            {
                AddHint("←/→", Terminal.Gui.Drawing.Color.BrightCyan);
                AddHint(" adjust houses / mortgage   ", Terminal.Gui.Drawing.Color.Gray);
                AddHint("Space", MonopolyTheme.Gold);
                AddHint(" toggle", Terminal.Gui.Drawing.Color.Gray);
            }
            else
            {
                AddHint("Space", MonopolyTheme.Gold);
                AddHint(" toggle mortgage", Terminal.Gui.Drawing.Color.Gray);
            }
            hintContainer.SetNeedsLayout();
            hintContainer.SetNeedsDraw();
        }

        var rowChecks = new Label[raiseActions.Count];
        void RefreshFooterAndHighlights()
        {
            for (var i = 0; i < rowChecks.Length; i++)
            {
                if (rowChecks[i] is not null)
                {
                    rowChecks[i].Text = selectedCounts[i] > 0 ? "[x]" : "[ ]";
                    rowChecks[i].SetNeedsDraw();
                }
            }
            var proceeds = 0;
            for (var i = 0; i < raiseActions.Count; i++)
                proceeds += StepProceeds(i, selectedCounts[i]);

            var newBalance = currentCash + proceeds;
            var remaining = Math.Max(0, shortfall - proceeds);

            if (shortfall > 0)
            {
                footerLbl.Text = remaining > 0
                    ? $"Selected: +£{proceeds} (new balance: £{newBalance} — shortfall: £{remaining})"
                    : $"Selected: +£{proceeds} (new balance: £{newBalance} — covered!)";
                footerLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(
                        remaining > 0 ? Terminal.Gui.Drawing.Color.BrightRed : Terminal.Gui.Drawing.Color.BrightGreen,
                        bg)));
            }
            else
            {
                footerLbl.Text = $"Selected: +£{proceeds} (new balance: £{newBalance})";
            }

            var map = new Dictionary<int, Terminal.Gui.Drawing.Color>();
            for (var i = 0; i < raiseActions.Count; i++)
            {
                if (selectedCounts[i] > 0)
                {
                    var pos = ActionPos(raiseActions[i]);
                    if (pos >= 0)
                        map[pos] = Terminal.Gui.Drawing.Color.BrightYellow;
                }
            }
            onHighlightChanged?.Invoke(map);
        }

        string FormatRowText(int idx)
        {
            var a = raiseActions[idx];
            var count = selectedCounts[idx];
            var houses = houseCounts[idx];
            var unitProceeds = ActionProceeds(a);
            if (a is GameAction.SellHouse)
            {
                if (count > houses)
                {
                    var total = StepProceeds(idx, count);
                    return $" {ActionName(a).PadRight(maxNameW)} [M]   (+£{total.ToString().PadLeft(maxAmtW)})";
                }
                var shownAmt = count > 0 ? count * unitProceeds : unitProceeds;
                var ea = count > 0 ? "" : " ea";
                return $" {ActionName(a).PadRight(maxNameW)} [{count}/{houses}] (+£{shownAmt.ToString().PadLeft(maxAmtW)}{ea})";
            }
            return $" {ActionName(a).PadRight(maxNameW)}       (+£{unitProceeds.ToString().PadLeft(maxAmtW)})";
        }

        var rowLabels = new Label[raiseActions.Count];

        for (var i = 0; i < raiseActions.Count; i++)
        {
            var idx = i;
            var max = maxCounts[idx];
            var initialText = FormatRowText(idx);
            var posForColor = ActionPos(raiseActions[idx]);
            var grpForColor = posForColor >= 0 && posForColor < view.Tiles.Count ? view.Tiles[posForColor].ColorGroup : ColorGroup.None;
            var checkFg = grpForColor != ColorGroup.None ? BoardView.GetGroupAccentColor(grpForColor, normalAttr.Background) : normalAttr.Foreground;
            var checkLbl = new Label
            {
                X = 1,
                Y = rowY,
                Width = 3,
                Height = 1,
                CanFocus = false,
                Text = "[ ]",
            };
            checkLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(checkFg, normalAttr.Background)));
            rowChecks[idx] = checkLbl;
            content.Add(checkLbl);

            var lbl = new Label
            {
                X = 4,
                Y = rowY++,
                Width = initialText.Length,
                Height = 1,
                CanFocus = true,
                Text = initialText,
            };
            rowLabels[idx] = lbl;

            void SetCount(int next)
            {
                var clamped = Math.Clamp(next, 0, max);
                selectedCounts[idx] = clamped;

                // Enforce Monopoly's even-selling rule across same ColorGroup siblings
                if (raiseActions[idx] is GameAction.SellHouse sh)
                {
                    var group = view.Tiles[sh.Position].ColorGroup;
                    if (group != ColorGroup.None)
                    {
                        var myRem = Math.Max(0, houseCounts[idx] - selectedCounts[idx]);
                        for (var j = 0; j < raiseActions.Count; j++)
                        {
                            if (j == idx || raiseActions[j] is not GameAction.SellHouse sibling) continue;
                            if (view.Tiles[sibling.Position].ColorGroup != group) continue;

                            var sibRem = Math.Max(0, houseCounts[j] - selectedCounts[j]);
                            if (sibRem > myRem + 1)
                                selectedCounts[j] = Math.Clamp(houseCounts[j] - (myRem + 1), 0, maxCounts[j]);
                            else if (sibRem < myRem - 1)
                                selectedCounts[j] = Math.Clamp(houseCounts[j] - (myRem - 1), 0, maxCounts[j]);

                            rowLabels[j].Text = FormatRowText(j);
                        }
                    }
                }

                lbl.Text = FormatRowText(idx);
                RefreshFooterAndHighlights();
            }

            lbl.MouseEvent += (_, e) =>
            {
                if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                {
                    SetCount(selectedCounts[idx] < max ? selectedCounts[idx] + 1 : 0);
                    e.Handled = true;
                }
            };
            lbl.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight)
                {
                    if (raiseActions[idx] is GameAction.SellHouse sh && view.Tiles[sh.Position].ColorGroup != ColorGroup.None)
                    {
                        var group = view.Tiles[sh.Position].ColorGroup;
                        var lagging = -1;
                        for (var j = 0; j < raiseActions.Count; j++)
                        {
                            if (j == idx || raiseActions[j] is not GameAction.SellHouse sib) continue;
                            if (view.Tiles[sib.Position].ColorGroup != group) continue;
                            if (selectedCounts[j] < selectedCounts[idx] && selectedCounts[j] < maxCounts[j])
                            {
                                lagging = j;
                                break;
                            }
                        }

                        if (lagging >= 0)
                        {
                            selectedCounts[lagging]++;
                            rowLabels[lagging].Text = FormatRowText(lagging);
                            RefreshFooterAndHighlights();
                            e.Handled = true;
                            return;
                        }
                    }

                    SetCount(selectedCounts[idx] + 1);
                    e.Handled = true;
                }
                else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
                {
                    if (raiseActions[idx] is GameAction.SellHouse sh && view.Tiles[sh.Position].ColorGroup != ColorGroup.None)
                    {
                        var group = view.Tiles[sh.Position].ColorGroup;
                        var ahead = -1;
                        for (var j = 0; j < raiseActions.Count; j++)
                        {
                            if (j == idx || raiseActions[j] is not GameAction.SellHouse sib) continue;
                            if (view.Tiles[sib.Position].ColorGroup != group) continue;
                            if (selectedCounts[j] > selectedCounts[idx] && selectedCounts[j] > 0)
                            {
                                ahead = j;
                                break;
                            }
                        }

                        if (ahead >= 0)
                        {
                            selectedCounts[ahead]--;
                            rowLabels[ahead].Text = FormatRowText(ahead);
                            RefreshFooterAndHighlights();
                            e.Handled = true;
                            return;
                        }
                    }

                    SetCount(selectedCounts[idx] - 1);
                    e.Handled = true;
                }
                else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                {
                    SetCount(selectedCounts[idx] == 0 ? 1 : 0);
                    e.Handled = true;
                }
            };
            lbl.HasFocusChanged += (_, e) =>
            {
                if (e.NewValue)
                    UpdateKeyHint(idx);
                RefreshFooterAndHighlights();
            };
            content.Add(lbl);
            if (raiseActions[idx] is GameAction.SellHouse sh)
            {
                var updateShims = AddHouseIconWithShims(
                    dialog,
                    iconX: 11,
                    y: lbl.Y,
                    group: view.Tiles[sh.Position].ColorGroup,
                    isFocused: () => lbl.HasFocus,
                    getNormalBg: () => normalAttr.Background,
                    getFocusBg: () => normalAttr.Foreground,
                    container: content);
                lbl.HasFocusChanged += (_, _) => updateShims();
            }
        }

        rowY++;
        footerLbl.Y = rowY++;
        content.Add(footerLbl);
        hintContainer.Y = rowY++;
        content.Add(hintContainer);
        UpdateKeyHint(0);
        RefreshFooterAndHighlights();

        if (bankruptAction is not null)
        {
            var bankruptBtn = new Button { Text = "Bankrupt" };
            bankruptBtn.Accepting += (_, e) =>
            {
                onSelected(bankruptAction);
                dialog.RequestStop();
                e.Handled = true;
            };
            dialog.AddButton(bankruptBtn);
        }

        var confirmBtn = new Button { Text = "Confirm", IsDefault = true };
        confirmBtn.Accepting += (_, e) =>
        {
            var batch = new List<GameAction>();
            var maxHousesToSell = 0;
            for (var i = 0; i < raiseActions.Count; i++)
            {
                if (raiseActions[i] is GameAction.SellHouse sh)
                {
                    var housesHere = view.Properties.FirstOrDefault(p => p.Position == sh.Position)?.Houses ?? 0;
                    var sellCount = Math.Min(selectedCounts[i], housesHere);
                    if (sellCount > maxHousesToSell)
                        maxHousesToSell = sellCount;
                }
            }
            for (var r = 0; r < maxHousesToSell; r++)
            {
                for (var i = 0; i < raiseActions.Count; i++)
                {
                    if (raiseActions[i] is GameAction.SellHouse sh)
                    {
                        var housesHere = view.Properties.FirstOrDefault(p => p.Position == sh.Position)?.Houses ?? 0;
                        if (Math.Min(selectedCounts[i], housesHere) > r)
                            batch.Add(sh);
                    }
                }
            }
            for (var i = 0; i < raiseActions.Count; i++)
            {
                if (selectedCounts[i] <= 0) continue;
                if (raiseActions[i] is GameAction.MortgageProperty mp)
                    batch.Add(mp);
                else if (raiseActions[i] is GameAction.SellHouse sh)
                {
                    var housesHere = view.Properties.FirstOrDefault(p => p.Position == sh.Position)?.Houses ?? 0;
                    if (selectedCounts[i] > housesHere)
                        batch.Add(new GameAction.MortgageProperty(sh.Position));
                }
            }

            if (batch.Count == 0)
            {
                if (bankruptAction is not null)
                    onSelected(bankruptAction);
            }
            else if (onBatchSelected is not null)
            {
                onBatchSelected(batch);
            }
            else
            {
                onSelected(batch[0]);
            }
            dialog.RequestStop();
            e.Handled = true;
        };

        // Bankrupt first, Confirm last so Enter confirms by default in Terminal.Gui 2.6
        dialog.AddButton(confirmBtn);

        if (content.SubViews.FirstOrDefault(v => v.CanFocus) is { } first)
            first.SetFocus();

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

    private static (Dialog Dialog, ListView List) CreateBuyPropertyDialog(
        GameView view,
        GameAction.BuyProperty buy,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        var tile = view.Tiles[buy.Position];
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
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

        AddSeg($"Face value: £{tile.Price}", normalAttr.Foreground);
        rowY++;

        if (me is not null)
        {
            var prefix = $"Your cash:  £{me.Cash} → ";
            AddSeg(prefix, Terminal.Gui.Drawing.Color.Gray, bg, 1);
            AddSeg(
                $"£{cashAfter}",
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

        var buyBtn = new Button { Text = $"Buy £{tile.Price}", IsDefault = true };
        buyBtn.Accepting += (_, e) =>
        {
            onSelected(buy);
            dialog.RequestStop();
            e.Handled = true;
        };

        // Decline first, Buy last so Enter buys by default in Terminal.Gui 2.6
        dialog.AddButton(declineBtn);
        dialog.AddButton(buyBtn);

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

    private static (Dialog Dialog, ListView List) CreateInJailDialog(
        GameView view,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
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
            var fineSuffix = canPayFine ? $" (after £50 fine: £{me.Cash - 50})" : "";
            AddSeg($"Your cash: £{me.Cash}{fineSuffix}", Terminal.Gui.Drawing.Color.Gray);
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
            var payBtn = new Button { Text = "Pay £50" };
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
        var reason = chosen is GameAction.PayIncomeTaxPercent ? "10% of cash" : "flat £200";
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);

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
            Text = $"Income Tax due: £{amount} ({reason} — greater of £200 or 10%)",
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
                Text = $"Your cash: £{me.Cash} (after tax: £{me.Cash - amount})",
            };
            lbl2.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));
            dialog.Add(lbl2);
        }

        var payBtn = new Button { Text = $"Pay £{amount}", IsDefault = true };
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

    private static (Dialog Dialog, ListView List) CreateTurnDialog(
        GameView view,
        IReadOnlyList<GameAction> actions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyDictionary<int, Terminal.Gui.Drawing.Color>>? onHighlightChanged = null)
    {
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var myName = me?.Name ?? "Player";

        var menuActions = actions
            .Where(a => a is not GameAction.EndTurnManagement and not GameAction.DeclareBankruptcy)
            .ToList();

        var dialog = new Dialog
        {
            Title = $" Your Turn — {myName} ",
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

        var content = new View
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill(),
            Height = Dim.Auto(DimAutoStyle.Content),
            CanFocus = true,
        };
        dialog.Add(content);

        var rowY = 1;
        if (me is not null)
        {
            var cashLbl = new Label
            {
                X = 1,
                Y = rowY++,
                Width = Dim.Fill(1),
                Height = 1,
                Text = $"Cash: £{me.Cash}  |  Worth: £{view.GetNetWorth(me)}",
            };
            cashLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));
            content.Add(cashLbl);
            rowY++;
        }

        if (menuActions.Count == 0)
        {
            var noneLbl = new Label
            {
                X = 1,
                Y = rowY++,
                Width = Dim.Fill(1),
                Height = 1,
                Text = "No management actions available.",
            };
            noneLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));
            content.Add(noneLbl);
        }
        else
        {
            foreach (var action in menuActions)
            {
                var labelText = DescribeAction(action, view);
                var lbl = new Label
                {
                    X = 2,
                    Y = rowY++,
                    Width = Dim.Fill(2),
                    Height = 1,
                    CanFocus = true,
                    Text = $"▸ {labelText}",
                };

                void HighlightAction()
                {
                    int? pos = action switch
                    {
                        GameAction.BuildHouse b => b.Position,
                        GameAction.SellHouse s => s.Position,
                        GameAction.MortgageProperty m => m.Position,
                        GameAction.UnmortgageProperty u => u.Position,
                        _ => null,
                    };
                    var map = new Dictionary<int, Terminal.Gui.Drawing.Color>();
                    if (pos is { } p)
                        map[p] = Terminal.Gui.Drawing.Color.BrightCyan;
                    onHighlightChanged?.Invoke(map);
                }

                lbl.HasFocusChanged += (_, e) =>
                {
                    if (e.NewValue)
                        HighlightAction();
                };
                lbl.MouseEvent += (_, e) =>
                {
                    if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                    {
                        onSelected(action);
                        dialog.RequestStop();
                        e.Handled = true;
                    }
                };
                lbl.KeyDown += (_, e) =>
                {
                    if (e.KeyCode is Terminal.Gui.Drivers.KeyCode.Enter or Terminal.Gui.Drivers.KeyCode.Space)
                    {
                        onSelected(action);
                        dialog.RequestStop();
                        e.Handled = true;
                    }
                };
                content.Add(lbl);
            }
        }

        if (actions.OfType<GameAction.DeclareBankruptcy>().FirstOrDefault() is { } bankrupt)
        {
            var bankruptBtn = new Button { Text = "Bankrupt" };
            bankruptBtn.Accepting += (_, e) =>
            {
                onSelected(bankrupt);
                dialog.RequestStop();
                e.Handled = true;
            };
            dialog.AddButton(bankruptBtn);
        }

        var endAction = actions.OfType<GameAction.EndTurnManagement>().First();
        var endBtn = new Button { Text = "End Turn", IsDefault = true };
        endBtn.Accepting += (_, e) =>
        {
            onSelected(endAction);
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(endBtn);

        if (content.SubViews.FirstOrDefault(v => v.CanFocus) is { } first)
            first.SetFocus();

        var dummyList = new ListView { Visible = false };
        dialog.Add(dummyList);
        return (dialog, dummyList);
    }

    private static (Pos X, Pos Y) ComputeDialogPos(int minTop, int estimatedHeight = 12)
    {
        if (minTop <= 0)
            return (Pos.Center(), Pos.Center());
        var (bx, by) = BoardView.BoardOrigin;
        var y = Math.Max(by + 1, Math.Min(by + minTop + 1, by + 33 - estimatedHeight));
        return (bx + 14, y);
    }

    private static void ApplyDialogPos(Dialog dialog, int minTop, int estimatedHeight = 12)
    {
        var (x, y) = ComputeDialogPos(minTop, estimatedHeight);
        dialog.X = x;
        dialog.Y = y;
    }

    private static void AddGroupGutters(
        View target,
        Pos y,
        ColorGroup group,
        Terminal.Gui.Drawing.Color bg,
        int leftX = 1,
        Pos? rightX = null)
    {
        if (group == ColorGroup.None)
            return;
        var (gBg, _) = BoardView.GetGroupColors(group);
        var sc = new Terminal.Gui.Drawing.Scheme(new Terminal.Gui.Drawing.Attribute(gBg, bg));

        var leftLbl = new Label
        {
            X = leftX,
            Y = y,
            Width = 1,
            Height = 1,
            CanFocus = false,
            Text = "┃",
        };
        leftLbl.SetScheme(sc);

        var rightLbl = new Label
        {
            X = rightX ?? Pos.AnchorEnd(2),
            Y = y,
            Width = 1,
            Height = 1,
            CanFocus = false,
            Text = "┃",
        };
        rightLbl.SetScheme(sc);

        target.Add(leftLbl, rightLbl);
    }

    private static Action AddHouseIconWithShims(
        Dialog dialog,
        int iconX,
        Pos y,
        ColorGroup group,
        Func<bool> isFocused,
        Func<Terminal.Gui.Drawing.Color> getNormalBg,
        Func<Terminal.Gui.Drawing.Color> getFocusBg,
        View? container = null)
    {
        // Intentionally disabled: Terminal.Gui 2.6 overlay Labels cannot match the focused row's
        // resolved theme background color across terminal themes. Keeping the signature so color
        // icons can be reinstated once TUI rendering supports per-cell foreground styling.
        return () => { };
    }

    public static Dialog CreateActionPickerDialog(
        string title,
        GameView view,
        IReadOnlyList<GameAction> choices,
        Action<GameAction> onChosen,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        int PosOf(GameAction a) => a switch
        {
            GameAction.BuildHouse b => b.Position,
            GameAction.SellHouse s => s.Position,
            GameAction.MortgageProperty m => m.Position,
            GameAction.UnmortgageProperty u => u.Position,
            _ => int.MaxValue,
        };

        var ordered = choices.OrderBy(PosOf).ToList();
        var maxNameW = ordered.Max(a => PosOf(a) < view.Tiles.Count ? view.Tiles[PosOf(a)].Name.Length : 10);

        string FormatRow(GameAction a) => a switch
        {
            GameAction.BuildHouse b => $" {view.Tiles[b.Position].Name.PadRight(maxNameW)}  (-£{view.Tiles[b.Position].HouseCost})",
            GameAction.SellHouse s => $" ⌂ {view.Tiles[s.Position].Name.PadRight(maxNameW)}  (+£{view.Tiles[s.Position].HouseCost / 2})",
            GameAction.MortgageProperty m => $" {view.Tiles[m.Position].Name.PadRight(maxNameW)}  (+£{view.Tiles[m.Position].MortgageValue})",
            GameAction.UnmortgageProperty u => $" {view.Tiles[u.Position].Name.PadRight(maxNameW)}  (-£{(int)Math.Ceiling(view.Tiles[u.Position].MortgageValue * 1.1)})",
            _ => $" {a}",
        };

        var dialog = new Dialog
        {
            Title = $" {title} ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 52,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 4),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var items = new System.Collections.ObjectModel.ObservableCollection<string>(ordered.Select(FormatRow));
        var list = new ListView
        {
            X = 1,
            Y = 1,
            Width = Dim.Fill(1),
            Height = Math.Max(1, ordered.Count),
            Source = new ListWrapper<string>(items),
            CanFocus = true,
            SelectedItem = 0,
        };
        dialog.Add(list);

        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i] is GameAction.SellHouse sh)
            {
                var rowIdx = i;
                var update = AddHouseIconWithShims(
                    dialog,
                    iconX: 2,
                    y: 1 + i,
                    group: view.Tiles[sh.Position].ColorGroup,
                    isFocused: () => list.SelectedItem == rowIdx,
                    getNormalBg: () => dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background,
                    getFocusBg: () => list.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Highlight).Background);
                list.ValueChanged += (_, _) => update();
            }
        }

        void Confirm()
        {
            if (list.SelectedItem is { } idx && idx >= 0 && idx < ordered.Count)
            {
                var chosen = ordered[idx];
                dialog.RequestStop();
                onChosen(chosen);
            }
        }

        list.Accepting += (_, e) =>
        {
            Confirm();
            e.Handled = true;
        };

        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(cancelBtn);


        var selectBtn = new Button { Text = "Select", IsDefault = true };
        selectBtn.Accepting += (_, e) =>
        {
            Confirm();
            e.Handled = true;
        };
        dialog.AddButton(selectBtn);

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                dialog.RequestStop();
                e.Handled = true;
            }
        };

        list.SetFocus();
        return dialog;
    }

    public static Dialog CreateBuildHousesDialog(
        GameView view,
        IReadOnlyList<GameAction.BuildHouse> buildActions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyList<GameAction>>? onBatchSelected = null)
    {
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var cash = me?.Cash ?? 0;
        var eligibleGroups = buildActions.Select(a => view.Tiles[a.Position].ColorGroup).ToHashSet();
        var positions = view.Tiles
            .Where(t => eligibleGroups.Contains(t.ColorGroup) &&
                        (me?.OwnedPositions.Contains(t.Position) ?? false) &&
                        !(view.Properties.FirstOrDefault(p => p.Position == t.Position)?.IsMortgaged ?? false))
            .Select(t => t.Position)
            .OrderBy(p => p)
            .ToList();
        var maxNameW = positions.Count > 0 ? positions.Max(p => view.Tiles[p].Name.Length) : 10;

        var currentHouses = positions.ToDictionary(
            p => p,
            p => view.Properties.FirstOrDefault(pr => pr.Position == p)?.Houses ?? 0);
        var added = positions.ToDictionary(p => p, _ => 0);

        int TotalCost() => positions.Sum(p => added[p] * view.Tiles[p].HouseCost);

        var dialog = new Dialog
        {
            Title = " Build Houses ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 62,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 6),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var normalAttr = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal);
        var bg = normalAttr.Background;

        var rowLabels = new Dictionary<int, Label>();
        var rowChecks = new Dictionary<int, Label>();
        var rowY = 1;

        string FormatRow(int pos)
        {
            var tile = view.Tiles[pos];
            var cur = currentHouses[pos];
            var add = added[pos];
            var badge = cur + add == 5 ? " [H] " : $"[{cur + add}/5]";
            return $" Build ⌂ {tile.Name.PadRight(maxNameW)} {badge} (-£{tile.HouseCost,3} ea)";
        }

        var footerLbl = new Label
        {
            X = 1,
            Y = rowY + positions.Count + 1,
            Width = Dim.Fill(1),
            Height = 1,
        };

        var bankY = rowY + positions.Count + 2;
        var bankPrefixLbl = new Label { X = 1, Y = bankY, Width = 16, Height = 1, Text = "Bank remaining: " };
        bankPrefixLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));
        var bankHousesLbl = new Label { X = 17, Y = bankY, Width = 12, Height = 1 };
        var bankSepLbl = new Label { X = 29, Y = bankY, Width = 2, Height = 1, Text = ", " };
        bankSepLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));
        var bankHotelsLbl = new Label { X = 31, Y = bankY, Width = 14, Height = 1 };

        var hintY = rowY + positions.Count + 3;
        var hintKeyScheme = new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.BrightYellow, bg));
        var hintTextScheme = new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg));
        Label MakeHint(string text, int x, Terminal.Gui.Drawing.Scheme sc)
        {
            var l = new Label { X = x, Y = hintY, Width = text.Length, Height = 1, Text = text };
            l.SetScheme(sc);
            return l;
        }
        var hintKey1 = MakeHint("←/→", 1, hintKeyScheme);
        var hintTxt1 = MakeHint(" adjust houses   ", 4, hintTextScheme);
        var hintKey2 = MakeHint("Space", 21, hintKeyScheme);
        var hintTxt2 = MakeHint(" toggle", 26, hintTextScheme);

        void Refresh()
        {
            foreach (var p in positions)
            {
                if (rowLabels.TryGetValue(p, out var l))
                {
                    l.Text = FormatRow(p);
                    l.SetNeedsDraw();
                }
                if (rowChecks.TryGetValue(p, out var c))
                {
                    c.Text = added[p] > 0 ? "[x]" : "[ ]";
                    c.SetNeedsDraw();
                }
            }
            var cost = TotalCost();
            var sign = cost > 0 ? "-" : "";
            footerLbl.Text = $"Selected: {sign}£{cost} (new balance: £{cash - cost})";
            footerLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(cost > 0 ? Terminal.Gui.Drawing.Color.BrightCyan : Terminal.Gui.Drawing.Color.Gray, bg)));
            footerLbl.SetNeedsDraw();

            var housesDelta = 0;
            var hotelsDelta = 0;
            foreach (var p in positions)
            {
                var cur = currentHouses[p];
                var post = cur + added[p];
                if (post == 5 && cur < 5)
                {
                    hotelsDelta++;
                    housesDelta -= cur;
                }
                else if (post < 5)
                {
                    housesDelta += post - cur;
                }
            }
            var housesLeft = view.AvailableHouses - housesDelta;
            var hotelsLeft = view.AvailableHotels - hotelsDelta;
            var housesText = $"⌂{housesLeft} houses";
            var hotelsText = $"⌂{hotelsLeft} hotels";
            bankHousesLbl.Text = housesText;
            bankHousesLbl.Width = housesText.Length;
            bankHousesLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(
                    housesLeft == 0 ? Terminal.Gui.Drawing.Color.BrightYellow : Terminal.Gui.Drawing.Color.Gray,
                    bg)));
            bankSepLbl.X = 17 + housesText.Length;
            bankHotelsLbl.X = 17 + housesText.Length + 2;
            bankHotelsLbl.Text = hotelsText;
            bankHotelsLbl.Width = hotelsText.Length;
            bankHotelsLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(
                    hotelsLeft == 0 ? Terminal.Gui.Drawing.Color.BrightYellow : Terminal.Gui.Drawing.Color.Gray,
                    bg)));
            bankHousesLbl.SetNeedsDraw();
            bankSepLbl.SetNeedsDraw();
            bankHotelsLbl.SetNeedsDraw();
        }

        bool CanAffordBankInventory(int pick, int step)
        {
            var housesDelta = 0;
            var hotelsDelta = 0;
            foreach (var p in positions)
            {
                var cur = currentHouses[p];
                var post = cur + added[p] + (p == pick ? step : 0);
                if (post == 5 && cur < 5)
                {
                    hotelsDelta++;
                    housesDelta -= cur; // 4 houses returned to bank
                }
                else if (post < 5)
                {
                    housesDelta += post - cur;
                }
            }
            return housesDelta <= view.AvailableHouses && hotelsDelta <= view.AvailableHotels;
        }

        void Adjust(int pos, int delta)
        {
            var group = view.Tiles[pos].ColorGroup;
            var siblings = positions.Where(p => view.Tiles[p].ColorGroup == group).ToList();
            int PostLevel(int p) => currentHouses[p] + added[p];

            if (delta > 0)
            {
                var targetLevel = PostLevel(pos);
                // Find first sibling lagging behind current row's post-build level
                var lagging = siblings.FirstOrDefault(s => PostLevel(s) < targetLevel && PostLevel(s) < 5);
                var pick = siblings.Any(s => PostLevel(s) < targetLevel && PostLevel(s) < 5) ? lagging : pos;
                if (PostLevel(pick) < 5 &&
                    TotalCost() + view.Tiles[pick].HouseCost <= cash &&
                    CanAffordBankInventory(pick, 1))
                {
                    added[pick]++;
                }
            }
            else if (delta < 0)
            {
                var targetLevel = PostLevel(pos);
                // Find last sibling ahead of current row's post-build level
                var ahead = siblings.LastOrDefault(s => PostLevel(s) > targetLevel && added[s] > 0);
                var pick = siblings.Any(s => PostLevel(s) > targetLevel && added[s] > 0) ? ahead : pos;
                if (added[pick] > 0 && CanAffordBankInventory(pick, -1))
                    added[pick]--;
            }

            Refresh();
        }

        foreach (var pos in positions)
        {
            var captured = pos;
            var checkFg = BoardView.GetGroupAccentColor(view.Tiles[pos].ColorGroup, bg);
            var checkLbl = new Label
            {
                X = 1,
                Y = rowY,
                Width = 3,
                Height = 1,
                CanFocus = false,
                Text = "[ ]",
            };
            checkLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(checkFg, bg)));
            rowChecks[pos] = checkLbl;
            dialog.Add(checkLbl);

            var initialText = FormatRow(pos);
            var lbl = new Label
            {
                X = 4,
                Y = rowY++,
                Width = initialText.Length,
                Height = 1,
                CanFocus = true,
                Text = initialText,
            };
            lbl.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight)
                {
                    Adjust(captured, +1);
                    e.Handled = true;
                }
                else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
                {
                    Adjust(captured, -1);
                    e.Handled = true;
                }
                else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                {
                    Adjust(captured, added[captured] > 0 ? -1 : +1);
                    e.Handled = true;
                }
            };
            rowLabels[pos] = lbl;
            dialog.Add(lbl);

            var updateShims = AddHouseIconWithShims(
                dialog,
                iconX: 12,
                y: lbl.Y,
                group: view.Tiles[pos].ColorGroup,
                isFocused: () => lbl.HasFocus,
                getNormalBg: () => bg,
                getFocusBg: () => dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Focus).Background);
            lbl.HasFocusChanged += (_, _) => updateShims();
        }

        dialog.Add(footerLbl, bankPrefixLbl, bankHousesLbl, bankSepLbl, bankHotelsLbl, hintKey1, hintTxt1, hintKey2, hintTxt2);
        Refresh();

        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(cancelBtn);


        var confirmBtn = new Button { Text = "Confirm", IsDefault = true };
        confirmBtn.Accepting += (_, e) =>
        {
            var maxAdd = positions.Count > 0 ? positions.Max(p => added[p]) : 0;
            if (maxAdd > 0)
            {
                var batch = new List<GameAction>();
                for (var r = 0; r < maxAdd; r++)
                {
                    foreach (var p in positions)
                    {
                        if (added[p] > r)
                            batch.Add(new GameAction.BuildHouse(p));
                    }
                }
                dialog.RequestStop();
                if (onBatchSelected is not null)
                    onBatchSelected(batch);
                else
                    onSelected(batch[0]);
            }
            else
            {
                dialog.RequestStop();
            }
            e.Handled = true;
        };
        dialog.AddButton(confirmBtn);

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                dialog.RequestStop();
                e.Handled = true;
            }
        };

        if (positions.Count > 0 && rowLabels.TryGetValue(positions[0], out var first))
            first.SetFocus();

        return dialog;
    }

    public static Dialog CreateMortgageDialog(
        GameView view,
        IReadOnlyList<GameAction.MortgageProperty> mortgageActions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyList<GameAction>>? onBatchSelected = null)
    {
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var cash = me?.Cash ?? 0;
        var positions = mortgageActions.Select(a => a.Position).Distinct().OrderBy(p => p).ToList();
        var maxNameW = positions.Count > 0 ? positions.Max(p => view.Tiles[p].Name.Length) : 10;
        var selected = new HashSet<int>();

        int TotalRaised() => selected.Sum(p => view.Tiles[p].MortgageValue);

        var dialog = new Dialog
        {
            Title = " Mortgage Properties ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 58,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 6),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var normalAttr = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal);
        var bg = normalAttr.Background;

        var rowLabels = new Dictionary<int, Label>();
        var rowChecks = new Dictionary<int, Label>();
        var rowY = 1;

        string FormatRow(int pos)
        {
            var tile = view.Tiles[pos];
            return $" Mortgage {tile.Name.PadRight(maxNameW)} (+£{tile.MortgageValue,3})";
        }

        var footerLbl = new Label
        {
            X = 1,
            Y = rowY + positions.Count + 1,
            Width = Dim.Fill(1),
            Height = 1,
        };

        var hintLbl = new Label
        {
            X = 1,
            Y = rowY + positions.Count + 2,
            Width = Dim.Fill(1),
            Height = 1,
            Text = "Space toggle   Enter confirm",
        };
        hintLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));

        void Refresh()
        {
            foreach (var p in positions)
            {
                if (rowLabels.TryGetValue(p, out var l))
                {
                    l.Text = FormatRow(p);
                    l.SetNeedsDraw();
                }
                if (rowChecks.TryGetValue(p, out var c))
                {
                    c.Text = selected.Contains(p) ? "[x]" : "[ ]";
                    c.SetNeedsDraw();
                }
            }
            var raised = TotalRaised();
            footerLbl.Text = $"Selected: +£{raised} (new balance: £{cash + raised})";
            footerLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(raised > 0 ? Terminal.Gui.Drawing.Color.BrightGreen : Terminal.Gui.Drawing.Color.Gray, bg)));
            footerLbl.SetNeedsDraw();
        }

        foreach (var pos in positions)
        {
            var captured = pos;
            var checkFg = BoardView.GetGroupAccentColor(view.Tiles[pos].ColorGroup, bg);
            var checkLbl = new Label
            {
                X = 1,
                Y = rowY,
                Width = 3,
                Height = 1,
                CanFocus = false,
                Text = "[ ]",
            };
            checkLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(checkFg, bg)));
            rowChecks[pos] = checkLbl;
            dialog.Add(checkLbl);

            var initialText = FormatRow(pos);
            var lbl = new Label
            {
                X = 4,
                Y = rowY++,
                Width = initialText.Length,
                Height = 1,
                CanFocus = true,
                Text = initialText,
            };
            lbl.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                {
                    if (!selected.Add(captured))
                        selected.Remove(captured);
                    Refresh();
                    e.Handled = true;
                }
            };
            rowLabels[pos] = lbl;
            dialog.Add(lbl);
        }

        dialog.Add(footerLbl, hintLbl);
        Refresh();

        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(cancelBtn);


        var confirmBtn = new Button { Text = "Confirm", IsDefault = true };
        confirmBtn.Accepting += (_, e) =>
        {
            if (selected.Count > 0)
            {
                var batch = positions.Where(selected.Contains).Select(p => (GameAction)new GameAction.MortgageProperty(p)).ToList();
                dialog.RequestStop();
                if (onBatchSelected is not null)
                    onBatchSelected(batch);
                else
                    onSelected(batch[0]);
            }
            else
            {
                dialog.RequestStop();
            }
            e.Handled = true;
        };
        dialog.AddButton(confirmBtn);

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                dialog.RequestStop();
                e.Handled = true;
            }
        };

        if (positions.Count > 0 && rowLabels.TryGetValue(positions[0], out var first))
            first.SetFocus();

        return dialog;
    }

    public static Dialog CreateUnmortgageDialog(
        GameView view,
        IReadOnlyList<GameAction.UnmortgageProperty> unmortgageActions,
        Action<GameAction> onSelected,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<IReadOnlyList<GameAction>>? onBatchSelected = null)
    {
        var me = view.Players.FirstOrDefault(p => p.Id == view.CurrentPlayerId);
        var cash = me?.Cash ?? 0;
        var positions = unmortgageActions.Select(a => a.Position).Distinct().OrderBy(p => p).ToList();
        var maxNameW = positions.Count > 0 ? positions.Max(p => view.Tiles[p].Name.Length) : 10;
        var selected = new HashSet<int>();

        int UnmortgageCost(int pos) => (int)Math.Ceiling(view.Tiles[pos].MortgageValue * 1.1);
        int TotalCost() => selected.Sum(UnmortgageCost);

        var dialog = new Dialog
        {
            Title = " Unmortgage Properties ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 60,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 6),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var normalAttr = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal);
        var bg = normalAttr.Background;

        var rowLabels = new Dictionary<int, Label>();
        var rowChecks = new Dictionary<int, Label>();
        var rowY = 1;

        string FormatRow(int pos)
        {
            var tile = view.Tiles[pos];
            return $" Unmortgage {tile.Name.PadRight(maxNameW)} (-£{UnmortgageCost(pos),3})";
        }

        var footerLbl = new Label
        {
            X = 1,
            Y = rowY + positions.Count + 1,
            Width = Dim.Fill(1),
            Height = 1,
        };

        var hintLbl = new Label
        {
            X = 1,
            Y = rowY + positions.Count + 2,
            Width = Dim.Fill(1),
            Height = 1,
            Text = "Space toggle   Enter confirm",
        };
        hintLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.Gray, bg)));

        var confirmBtn = new Button { Text = "Confirm", IsDefault = true };

        void Refresh()
        {
            foreach (var p in positions)
            {
                if (rowLabels.TryGetValue(p, out var l))
                {
                    l.Text = FormatRow(p);
                    l.SetNeedsDraw();
                }
                if (rowChecks.TryGetValue(p, out var c))
                {
                    c.Text = selected.Contains(p) ? "[x]" : "[ ]";
                    c.SetNeedsDraw();
                }
            }
            var cost = TotalCost();
            var remaining = cash - cost;
            var color = cost == 0
                ? Terminal.Gui.Drawing.Color.Gray
                : remaining < 0
                    ? Terminal.Gui.Drawing.Color.BrightRed
                    : Terminal.Gui.Drawing.Color.BrightGreen;
            var sign = cost > 0 ? "-" : "";
            var remSign = remaining < 0 ? "-" : "";
            footerLbl.Text = $"Selected: {sign}£{cost} (new balance: {remSign}£{Math.Abs(remaining)})";
            footerLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(color, bg)));
            footerLbl.SetNeedsDraw();
            confirmBtn.Text = remaining < 0 ? "Can't afford" : "Confirm";
            confirmBtn.Enabled = remaining >= 0;
        }

        foreach (var pos in positions)
        {
            var captured = pos;
            var checkFg = BoardView.GetGroupAccentColor(view.Tiles[pos].ColorGroup, bg);
            var checkLbl = new Label
            {
                X = 1,
                Y = rowY,
                Width = 3,
                Height = 1,
                CanFocus = false,
                Text = "[ ]",
            };
            checkLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(checkFg, bg)));
            rowChecks[pos] = checkLbl;
            dialog.Add(checkLbl);

            var initialText = FormatRow(pos);
            var lbl = new Label
            {
                X = 4,
                Y = rowY++,
                Width = initialText.Length,
                Height = 1,
                CanFocus = true,
                Text = initialText,
            };
            lbl.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                {
                    if (!selected.Add(captured))
                        selected.Remove(captured);
                    Refresh();
                    e.Handled = true;
                }
                else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Enter && cash - TotalCost() < 0)
                {
                    e.Handled = true;
                }
            };
            rowLabels[pos] = lbl;
            dialog.Add(lbl);
        }

        dialog.Add(footerLbl, hintLbl);
        Refresh();

        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(cancelBtn);


        confirmBtn.Accepting += (_, e) =>
        {
            if (cash - TotalCost() < 0)
            {
                e.Handled = true;
                return;
            }
            if (selected.Count > 0)
            {
                var batch = positions.Where(selected.Contains).Select(p => (GameAction)new GameAction.UnmortgageProperty(p)).ToList();
                dialog.RequestStop();
                if (onBatchSelected is not null)
                    onBatchSelected(batch);
                else
                    onSelected(batch[0]);
            }
            else
            {
                dialog.RequestStop();
            }
            e.Handled = true;
        };
        dialog.AddButton(confirmBtn);

        dialog.Accepting += (_, e) =>
        {
            if (cash - TotalCost() < 0)
                e.Handled = true;
        };

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Enter && cash - TotalCost() < 0)
            {
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                dialog.RequestStop();
                e.Handled = true;
            }
        };

        if (positions.Count > 0 && rowLabels.TryGetValue(positions[0], out var first))
            first.SetFocus();

        return dialog;
    }

    public sealed record OnlineRoomSettings(
        string? RoomName = null,
        int MaxPlayers = 4,
        int BotCount = 1,
        int MinRank = 0,
        bool? AuctionOnDecline = null,
        bool? DoubleGoOnLanding = null,
        bool? FreeParkingPot = null,
        string[]? BotPersonas = null);

    public sealed record GameSettings(
        int HumanPlayers = 1,
        int BotPlayers = 3,
        bool AuctionOnDecline = false,
        bool DoubleGoOnLanding = false,
        bool FreeParkingPot = true,
        int RenderDelayMs = 150,
        string[]? HumanNames = null,
        string? Theme = null,
        string? Alignment = null,
        string[]? BotPersonas = null,
        OnlineRoomSettings? OnlineRoom = null);

    public static Dialog CreateNewGameDialog(
        GameSettings initial,
        Action<GameSettings> onStart,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action<GameSettings>? onSave = null,
        Action<string>? onThemeChanged = null,
        Action<string>? onAlignmentChanged = null,
        bool isSettingsOnly = false)
    {
        var humans = Math.Clamp(initial.HumanPlayers, 0, 1);
        var bots = Math.Clamp(initial.BotPlayers, Math.Max(0, 2 - humans), 5 - humans);
        var auction = initial.AuctionOnDecline;
        var doubleGo = initial.DoubleGoOnLanding;
        var freeParking = initial.FreeParkingPot;

        var dialog = new Dialog
        {
            Title = " New Game ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 54,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 8),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var normalAttr = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal);
        var bg = normalAttr.Background;

        var humanNames = new string[5];
        for (var i = 0; i < 5; i++)
            humanNames[i] = initial.HumanNames is not null && i < initial.HumanNames.Length && !string.IsNullOrWhiteSpace(initial.HumanNames[i])
                ? initial.HumanNames[i]
                : i == 0 && (initial.HumanNames is null || initial.HumanNames.Length == 0) ? Environment.UserName : "";

        var rowY = 1;
        var humansLbl = new Label { X = 1, Y = rowY++, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var nameContainer = new View { X = 1, Y = rowY, Width = Dim.Fill(1), Height = Dim.Auto(DimAutoStyle.Content), CanFocus = true };
        var botsLbl = new Label { X = 1, Y = rowY + humans, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        rowY = rowY + humans + 2;
        var auctionLbl = new Label { X = 1, Y = rowY++, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var doubleGoLbl = new Label { X = 1, Y = rowY++, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var freeParkingLbl = new Label { X = 1, Y = rowY++, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        rowY++;
        var hintContainer = new View
        {
            X = 1,
            Y = rowY++,
            Width = Dim.Fill(1),
            Height = 1,
        };

        void SetHint(params (string Text, Terminal.Gui.Drawing.Color Color)[] parts) =>
            SetColoredHint(
                hintContainer,
                dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background,
                parts);

        void ShowPlayerHint() => SetHint(
            isSettingsOnly
                ? [("←/→", MonopolyTheme.Gold), (" adjust players", Terminal.Gui.Drawing.Color.Gray)]
                : [("←/→", MonopolyTheme.Gold), (" adjust players   ", Terminal.Gui.Drawing.Color.Gray), ("Enter", MonopolyTheme.Gold), (" start", Terminal.Gui.Drawing.Color.Gray)]);

        void ShowToggleHint() => SetHint(
            isSettingsOnly
                ? [("Space", MonopolyTheme.Gold), (" toggle", Terminal.Gui.Drawing.Color.Gray)]
                : [("Space", MonopolyTheme.Gold), (" toggle   ", Terminal.Gui.Drawing.Color.Gray), ("Enter", MonopolyTheme.Gold), (" start", Terminal.Gui.Drawing.Color.Gray)]);

        void ShowNameHint() => SetHint(
            isSettingsOnly
                ? [("Type", MonopolyTheme.Gold), (" player name", Terminal.Gui.Drawing.Color.Gray)]
                : [("Type", MonopolyTheme.Gold), (" player name   ", Terminal.Gui.Drawing.Color.Gray), ("Enter", MonopolyTheme.Gold), (" start", Terminal.Gui.Drawing.Color.Gray)]);

        var startBtn = new Button { Text = "Start Game", IsDefault = true };

        bool NamesValid()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < humans; i++)
            {
                var trimmed = humanNames[i].Trim();
                if (trimmed.Length == 0 || !seen.Add(trimmed))
                    return false;
            }
            return true;
        }

        void UpdateStartEnabled()
        {
            var valid = NamesValid();
            startBtn.Enabled = valid;
            if (!valid)
                SetHint(("⚠ Player names must be non-empty and unique.", Terminal.Gui.Drawing.Color.BrightRed));
        }

        void RebuildNameFields()
        {
            nameContainer.RemoveAll();
            var lbl = new Label { X = 1, Y = 0, Width = 13, Height = 1, Text = "Player name:" };
            var tf = new TextField { X = 23, Y = 0, Width = 20, Text = humanNames[0] };
            tf.TextChanged += (_, _) =>
            {
                humanNames[0] = tf.Text;
                UpdateStartEnabled();
            };
            tf.HasFocusChanged += (_, e) => { if (e.NewValue && NamesValid()) ShowNameHint(); };
            nameContainer.Add(lbl, tf);
            nameContainer.Y = 1;
            var offset = 3;
            botsLbl.Visible = !isSettingsOnly;
            botsLbl.Y = offset;
            var rulesY = isSettingsOnly ? offset : offset + 2;
            auctionLbl.Y = rulesY;
            doubleGoLbl.Y = rulesY + 1;
            freeParkingLbl.Y = rulesY + 2;
            hintContainer.Y = rulesY + 7;
            nameContainer.SetNeedsLayout();
            dialog.SetNeedsLayout();
            UpdateStartEnabled();
        }

        ShowPlayerHint();
        humansLbl.HasFocusChanged += (_, e) => { if (e.NewValue) ShowPlayerHint(); };
        botsLbl.HasFocusChanged += (_, e) => { if (e.NewValue) ShowPlayerHint(); };
        auctionLbl.HasFocusChanged += (_, e) => { if (e.NewValue) ShowToggleHint(); };
        doubleGoLbl.HasFocusChanged += (_, e) => { if (e.NewValue) ShowToggleHint(); };
        freeParkingLbl.HasFocusChanged += (_, e) => { if (e.NewValue) ShowToggleHint(); };

        void Refresh()
        {
            humansLbl.Visible = false;
            botsLbl.Text = $" Bot players:          [{bots}]";
            auctionLbl.Text = $" {(auction ? "[x]" : "[ ]")} Auction on decline";
            doubleGoLbl.Text = $" {(doubleGo ? "[x]" : "[ ]")} Double GO on landing (£400)";
            freeParkingLbl.Text = $" {(freeParking ? "[x]" : "[ ]")} Free Parking pot";
            humansLbl.SetNeedsDraw();
            botsLbl.SetNeedsDraw();
            auctionLbl.SetNeedsDraw();
            doubleGoLbl.SetNeedsDraw();
            freeParkingLbl.SetNeedsDraw();
        }

        RebuildNameFields();

        humansLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight && humans < 5)
            {
                humans++;
                if (humans + bots > 5) bots = 5 - humans;
                RebuildNameFields();
                Refresh();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft && humans > 0)
            {
                humans--;
                if (humans + bots < 2) bots = 2 - humans;
                RebuildNameFields();
                Refresh();
                e.Handled = true;
            }
        };

        botsLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight && bots < 5)
            {
                bots++;
                if (humans + bots > 5)
                {
                    humans = 5 - bots;
                    RebuildNameFields();
                }
                Refresh();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft && humans + bots > 2 && bots > 0)
            {
                bots--;
                Refresh();
                e.Handled = true;
            }
        };

        void WireToggle(Label lbl, Action toggle)
        {
            lbl.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                {
                    toggle();
                    Refresh();
                    e.Handled = true;
                }
            };
        }

        WireToggle(auctionLbl, () => auction = !auction);
        WireToggle(doubleGoLbl, () => doubleGo = !doubleGo);
        WireToggle(freeParkingLbl, () => freeParking = !freeParking);

        dialog.Add(humansLbl, nameContainer, botsLbl, auctionLbl, doubleGoLbl, freeParkingLbl, hintContainer);
        Refresh();

        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(cancelBtn);


        var themeNames = MonopolyTheme.All.Select(t => t.Name).ToList();
        var themeIdx = Math.Max(0, themeNames.FindIndex(n => string.Equals(n, initial.Theme ?? MonopolyTheme.Current.Name, StringComparison.OrdinalIgnoreCase)));
        var themeLbl = new Label
        {
            X = 2,
            Y = Pos.Bottom(freeParkingLbl) + 1,
            Width = Dim.Fill(2),
            Height = 1,
            CanFocus = true,
            Text = $"Theme:                [{themeNames[themeIdx]}]",
        };
        void RotateTheme(int delta)
        {
            themeIdx = (themeIdx + delta + themeNames.Count) % themeNames.Count;
            var name = themeNames[themeIdx];
            themeLbl.Text = $"Theme:                [{name}]";
            themeLbl.SetNeedsDraw();
            MonopolyTheme.SetCurrent(name);
            var nextScheme = MonopolyTheme.CreateDialogScheme();
            if (nextScheme is not null)
                dialog.SetScheme(nextScheme);
            SetHint(("←/→", MonopolyTheme.Gold), (" rotate theme", MonopolyTheme.Muted));
            onThemeChanged?.Invoke(name);
            dialog.SetNeedsDraw();
        }
        themeLbl.HasFocusChanged += (_, e) =>
        {
            if (e.NewValue)
                SetHint(("←/→", MonopolyTheme.Gold), (" rotate theme", MonopolyTheme.Muted));
        };
        themeLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight)
            {
                RotateTheme(+1);
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
            {
                RotateTheme(-1);
                e.Handled = true;
            }
        };
        dialog.Add(themeLbl);

        string[] alignNames = ["Top Left", "Centre"];
        var alignIdx = string.Equals(initial.Alignment, "Centre", StringComparison.OrdinalIgnoreCase)
            || string.Equals(initial.Alignment, "Center", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        var alignLbl = new Label
        {
            X = 2,
            Y = Pos.Bottom(themeLbl),
            Width = Dim.Fill(2),
            Height = 1,
            CanFocus = true,
            Text = $"Alignment:            [{alignNames[alignIdx]}]",
        };
        void RotateAlignment(int delta)
        {
            alignIdx = (alignIdx + delta + alignNames.Length) % alignNames.Length;
            var name = alignNames[alignIdx];
            alignLbl.Text = $"Alignment:            [{name}]";
            alignLbl.SetNeedsDraw();
            onAlignmentChanged?.Invoke(name);
        }
        alignLbl.HasFocusChanged += (_, e) =>
        {
            if (e.NewValue)
                SetHint(("←/→", MonopolyTheme.Gold), (" rotate alignment", MonopolyTheme.Muted));
        };
        alignLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight)
            {
                RotateAlignment(+1);
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
            {
                RotateAlignment(-1);
                e.Handled = true;
            }
        };
        dialog.Add(alignLbl);

        if (onSave is not null)
        {
            var saveBtn = new Button { Text = "Save", IsDefault = isSettingsOnly };
            saveBtn.Accepting += (_, e) =>
            {
                onSave(initial with
                {
                    HumanPlayers = humans,
                    BotPlayers = bots,
                    AuctionOnDecline = auction,
                    DoubleGoOnLanding = doubleGo,
                    FreeParkingPot = freeParking,
                    HumanNames = humanNames.Where(n => !string.IsNullOrWhiteSpace(n)).ToArray(),
                    Theme = themeNames[themeIdx],
                    Alignment = alignNames[alignIdx],
                });
                SetHint(("✓ Saved to config.toml", Terminal.Gui.Drawing.Color.BrightGreen));
                if (isSettingsOnly)
                    dialog.RequestStop();
                e.Handled = true;
            };
            dialog.AddButton(saveBtn);
        }

        if (!isSettingsOnly)
        {
            startBtn.Accepting += (_, e) =>
            {
                if (!NamesValid())
                {
                    e.Handled = true;
                    return;
                }
                var next = initial with
                {
                    HumanPlayers = humans,
                    BotPlayers = bots,
                    AuctionOnDecline = auction,
                    DoubleGoOnLanding = doubleGo,
                    FreeParkingPot = freeParking,
                    HumanNames = humanNames.Where(n => !string.IsNullOrWhiteSpace(n)).ToArray(),
                    Theme = themeNames[themeIdx],
                    Alignment = alignNames[alignIdx],
                };
                dialog.RequestStop();
                onStart(next);
                e.Handled = true;
            };
            dialog.AddButton(startBtn);
        }

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                dialog.RequestStop();
                e.Handled = true;
            }
        };

        humansLbl.SetFocus();
        return dialog;
    }

    public enum MainMenuChoice { None, EnterLobby, OfflineGame, Settings, Quit }

    public static Dialog CreateMainMenuDialog(
        bool isOnlineConnected,
        Action<MainMenuChoice> onChoice,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action? onSettings = null,
        Action? onLobby = null) =>
        CreateMainMenuDialog(isOnlineConnected, onChoice, out _, scheme, minTop, onSettings, onLobby);

    public static Dialog CreateMainMenuDialog(
        bool isOnlineConnected,
        Action<MainMenuChoice> onChoice,
        out Action<bool> setOnlineStatus,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        Action? onSettings = null,
        Action? onLobby = null)
    {
        var dialog = new Dialog
        {
            Title = " Monopoly (UK Edition) ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 46,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 9),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var lobbyBtn = new Button
        {
            X = Pos.Center(),
            Y = 1,
            Width = 24,
            Text = "1. Enter Lobby",
            Enabled = isOnlineConnected,
        };
        lobbyBtn.Accepting += (_, e) =>
        {
            if (onLobby is not null)
            {
                onLobby();
            }
            else
            {
                onChoice(MainMenuChoice.EnterLobby);
                dialog.RequestStop();
            }
            e.Handled = true;
        };

        var offlineBtn = new Button
        {
            X = Pos.Center(),
            Y = 3,
            Width = 24,
            IsDefault = true,
            Text = "2. Offline Game",
        };
        offlineBtn.Accepting += (_, e) =>
        {
            onChoice(MainMenuChoice.OfflineGame);
            dialog.RequestStop();
            e.Handled = true;
        };

        var settingsBtn = new Button
        {
            X = Pos.Center(),
            Y = 5,
            Width = 24,
            Text = "3. Settings",
        };
        settingsBtn.Accepting += (_, e) =>
        {
            if (onSettings is not null)
            {
                onSettings();
            }
            else
            {
                onChoice(MainMenuChoice.Settings);
                dialog.RequestStop();
            }
            e.Handled = true;
        };

        const string ServerOnlineText = "Server status: 🔌 Online";
        const string ServerUnavailableTextA = "Server status: ⏳ Unavailable";
        const string ServerUnavailableTextB = "Server status: ⌛ Unavailable";
        var statusLbl = new Label
        {
            X = 2,
            Y = 8,
            Width = Dim.Fill(2),
            Height = 1,
            Text = isOnlineConnected ? ServerOnlineText : ServerUnavailableTextA,
        };
        if (!isOnlineConnected)
        {
            var flip = false;
            var disposed = false;
            var timer = new Timer(_ =>
            {
                if (disposed) return;
                flip = !flip;
                try
                {
                    dialog.App?.Invoke(() =>
                    {
                        if (!disposed && !isOnlineConnected)
                        {
                            statusLbl.Text = flip ? ServerUnavailableTextB : ServerUnavailableTextA;
                            statusLbl.SetNeedsDraw();
                        }
                    });
                }
                catch (Terminal.Gui.App.NotInitializedException)
                {
                    // Dialog torn down before timer tick completed.
                }
            }, null, 600, 600);
            dialog.Disposing += (_, _) => { disposed = true; timer.Dispose(); };
        }
        setOnlineStatus = online =>
        {
            isOnlineConnected = online;
            lobbyBtn.Enabled = online;
            statusLbl.Text = online ? ServerOnlineText : ServerUnavailableTextA;
            lobbyBtn.SetNeedsDraw();
            statusLbl.SetNeedsDraw();
        };
        dialog.Add(lobbyBtn, offlineBtn, settingsBtn, statusLbl);

        var quitBtn = new Button { Text = "Quit" };
        quitBtn.Accepting += (_, e) =>
        {
            onChoice(MainMenuChoice.Quit);
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(quitBtn);

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc || e.KeyCode == Terminal.Gui.Drivers.KeyCode.Q)
            {
                onChoice(MainMenuChoice.Quit);
                dialog.RequestStop();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.D1 && isOnlineConnected)
            {
                if (onLobby is not null)
                {
                    onLobby();
                }
                else
                {
                    onChoice(MainMenuChoice.EnterLobby);
                    dialog.RequestStop();
                }
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.D2)
            {
                onChoice(MainMenuChoice.OfflineGame);
                dialog.RequestStop();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.D3)
            {
                if (onSettings is not null)
                {
                    onSettings();
                }
                else
                {
                    onChoice(MainMenuChoice.Settings);
                    dialog.RequestStop();
                }
                e.Handled = true;
            }
        };

        offlineBtn.SetFocus();
        return dialog;
    }

    private static void SetColoredHint(View container, Terminal.Gui.Drawing.Color bg, params (string Text, Terminal.Gui.Drawing.Color Color)[] parts)
    {
        container.RemoveAll();
        var hx = 0;
        foreach (var (text, col) in parts)
        {
            var l = new Label
            {
                X = hx,
                Y = 0,
                Width = text.Length,
                Height = 1,
                Text = text,
            };
            l.SetScheme(new Terminal.Gui.Drawing.Scheme(
                new Terminal.Gui.Drawing.Attribute(col, bg)));
            container.Add(l);
            hx += text.Length;
        }
        container.SetNeedsDraw();
    }

    private static Label CreateBotPersonaStyleLabel(int x, int y, Terminal.Gui.Drawing.Color bg)
    {
        var styleLbl = new Label { X = x, Y = y, Width = Dim.Fill(), Height = 1 };
        styleLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Muted, bg, Terminal.Gui.Drawing.TextStyle.Italic)));
        return styleLbl;
    }

    private static string FormatRuleToggle(bool enabled, string label) =>
        $"{(enabled ? "[x]" : "[ ]")} {label}";

    private static void WireRuleToggle(Label lbl, Action toggle)
    {
        lbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode is Terminal.Gui.Drivers.KeyCode.Space or Terminal.Gui.Drivers.KeyCode.Enter)
            {
                toggle();
                e.Handled = true;
            }
        };
        lbl.MouseEvent += (_, e) =>
        {
            if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
            {
                toggle();
                e.Handled = true;
            }
        };
    }

    public static IReadOnlyList<string> FormatOnlineUsers(
        IEnumerable<(string? Id, string Name)> users,
        string? myUserId)
    {
        var list = users.ToList();
        var dupNames = list
            .GroupBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return list
            .Select(u => myUserId is not null && u.Id == myUserId && dupNames.Contains(u.Name)
                ? $"{u.Name} (me)"
                : u.Name)
            .ToList();
    }

    public static readonly (string Name, string Style)[] BotPersonaRoster =
    [
        ("Del-boy", "The Broker"),
        ("Ebenezer Scrooge", "The Shark"),
        ("Fantastic Mr Fox", "The Dealmaker"),
        ("Suggs", "The Builder"),
        ("Wallace", "The Wildcard"),
        ("Sméagol", "The Hoarder"),
    ];

    public static Dialog CreateOfflineGameDialog(
        GameSettings initial,
        Action<GameSettings> onStart,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0)
    {
        var bots = Math.Clamp(initial.BotPlayers, 1, 4);
        var personaRoster = BotPersonaRoster;
        var selected = new[] { 0, 1, 2, 3 };
        if (initial.BotPersonas is { Length: > 0 } savedPersonas)
        {
            for (var i = 0; i < Math.Min(savedPersonas.Length, selected.Length); i++)
            {
                var found = Array.FindIndex(personaRoster, p => string.Equals(p.Name, savedPersonas[i], StringComparison.OrdinalIgnoreCase));
                if (found >= 0) selected[i] = found;
            }
        }

        var dialog = new Dialog
        {
            Title = " New Offline Game ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 54,
            Height = Dim.Auto(DimAutoStyle.Content, minimumContentDim: 10),
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var botsLbl = new Label { X = 1, Y = 1, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var botRows = new View { X = 1, Y = 3, Width = Dim.Fill(1), Height = Dim.Auto(DimAutoStyle.Content), CanFocus = true };
        var hintContainer = new View
        {
            X = 1,
            Y = 3 + bots + 1,
            Width = Dim.Fill(1),
            Height = 1,
        };
        var hintBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
        void AddHintPart(int x, string text, Terminal.Gui.Drawing.Color fg)
        {
            var l = new Label { X = x, Y = 0, Width = text.Length, Height = 1, Text = text };
            l.SetScheme(new Terminal.Gui.Drawing.Scheme(new Terminal.Gui.Drawing.Attribute(fg, hintBg)));
            hintContainer.Add(l);
        }
        var hx = 0;
        foreach (var (text, fg) in new[]
        {
            ("←/→", MonopolyTheme.Gold),
            (" adjust bots/personas   ", Terminal.Gui.Drawing.Color.Gray),
            ("Enter", MonopolyTheme.Gold),
            (" start", Terminal.Gui.Drawing.Color.Gray),
        })
        {
            AddHintPart(hx, text, fg);
            hx += text.Length;
        }

        void RebuildBotRows()
        {
            botRows.RemoveAll();
            for (var i = 0; i < bots; i++)
            {
                var idx = i;
                var rowLbl = new Label { X = 1, Y = i, Width = 26, Height = 1, CanFocus = true };
                var styleLbl = new Label { X = 27, Y = i, Width = Dim.Fill(1), Height = 1 };
                var styleBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
                styleLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Muted, styleBg, Terminal.Gui.Drawing.TextStyle.Italic)));
                void UpdateRow()
                {
                    var p = personaRoster[selected[idx]];
                    rowLbl.Text = $"Bot {idx + 1}: [{p.Name,-16}]";
                    styleLbl.Text = $"- {p.Style}";
                    rowLbl.SetNeedsDraw();
                    styleLbl.SetNeedsDraw();
                }
                UpdateRow();
                rowLbl.KeyDown += (_, e) =>
                {
                    if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
                    {
                        selected[idx] = (selected[idx] - 1 + personaRoster.Length) % personaRoster.Length;
                        UpdateRow();
                        e.Handled = true;
                    }
                    else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight || e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                    {
                        selected[idx] = (selected[idx] + 1) % personaRoster.Length;
                        UpdateRow();
                        e.Handled = true;
                    }
                };
                rowLbl.MouseEvent += (_, e) =>
                {
                    if (e.Flags.HasFlag(Terminal.Gui.Input.MouseFlags.LeftButtonClicked))
                    {
                        selected[idx] = (selected[idx] + 1) % personaRoster.Length;
                        UpdateRow();
                        e.Handled = true;
                    }
                };
                botRows.Add(rowLbl, styleLbl);
            }
            hintContainer.Y = 3 + bots + 1;
            botRows.SetNeedsLayout();
            dialog.SetNeedsLayout();
        }

        void Refresh()
        {
            botsLbl.Text = $" Bot opponents:        [{bots}]";
            botsLbl.SetNeedsDraw();
            RebuildBotRows();
        }
        Refresh();

        botsLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft && bots > 1)
            {
                bots--;
                Refresh();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight && bots < 4)
            {
                bots++;
                Refresh();
                e.Handled = true;
            }
        };

        dialog.Add(botsLbl, botRows, hintContainer);

        var cancelBtn = new Button { Text = "Cancel" };
        cancelBtn.Accepting += (_, e) =>
        {
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(cancelBtn);

        var startBtn = new Button { Text = "Start", IsDefault = true };
        startBtn.Accepting += (_, e) =>
        {
            var chosen = Enumerable.Range(0, bots).Select(i => personaRoster[selected[i]].Name).ToArray();
            onStart(initial with { HumanPlayers = 1, BotPlayers = bots, BotPersonas = chosen });
            dialog.RequestStop();
            e.Handled = true;
        };
        dialog.AddButton(startBtn);

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                dialog.RequestStop();
                e.Handled = true;
            }
        };

        botsLbl.SetFocus();
        return dialog;
    }

    public static Dialog CreateLobbyDialog(
        string playerName,
        Action<string> onSendChat,
        Action<string, int, int, int> onCreateRoom,
        Action<string> onJoinRoom,
        out Action<IReadOnlyList<string>, IReadOnlyList<(string RoomId, string Summary)>> updateLobby,
        out Action<string> appendChat,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        GameSettings? initialSettings = null,
        Action<OnlineRoomSettings>? onSaveOnlineSettings = null,
        Action? onReady = null,
        Action? onLeaveRoom = null) =>
        CreateLobbyDialog(
            playerName,
            onSendChat,
            onCreateRoom,
            onJoinRoom,
            out updateLobby,
            out appendChat,
            out _,
            scheme,
            minTop,
            initialSettings,
            onSaveOnlineSettings);

    public static Dialog CreateLobbyDialog(
        string playerName,
        Action<string> onSendChat,
        Action<string, int, int, int> onCreateRoom,
        Action<string> onJoinRoom,
        out Action<IReadOnlyList<string>, IReadOnlyList<(string RoomId, string Summary)>> updateLobby,
        out Action<string> appendChat,
        out Action<string, int, IReadOnlyList<(string Name, bool IsReady)>, DateTimeOffset?> showRoom,
        Terminal.Gui.Drawing.Scheme? scheme = null,
        int minTop = 0,
        GameSettings? initialSettings = null,
        Action<OnlineRoomSettings>? onSaveOnlineSettings = null,
        Action? onReady = null,
        Action? onLeaveRoom = null)
    {
        var dialog = new Dialog
        {
            Title = $" Online Lobby — {playerName} ",
            X = ComputeDialogPos(minTop).X,
            Y = ComputeDialogPos(minTop).Y,
            Width = 76,
            Height = 23,
        };
        if (scheme is not null)
            dialog.SetScheme(scheme);

        var breadcrumbLbl = new Label { X = 1, Y = 0, Width = Dim.Fill(1), Height = 1, Text = "Lobby", Visible = false };
        var lobbyPanel = new View { X = 0, Y = 1, Width = Dim.Fill(), Height = 19, CanFocus = true };
        var createPanel = new View { X = 0, Y = 1, Width = Dim.Fill(), Height = 19, Visible = false, CanFocus = true };
        var awaitingPanel = new View { X = 0, Y = 1, Width = Dim.Fill(), Height = 19, Visible = false, CanFocus = true };
        var awaitingTitleLbl = new Label { X = 1, Y = 1, Width = Dim.Fill(1), Height = 1, Text = "Awaiting players..." };
        var awaitingDetails = new View { X = 1, Y = 3, Width = Dim.Fill(1), Height = 10 };
        var awaitingCountdownLbl = new Label { X = 1, Y = 14, Width = Dim.Fill(1), Height = 1, Text = "" };
        awaitingPanel.Add(awaitingTitleLbl, awaitingDetails, awaitingCountdownLbl);

        var headerBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
        var headerScheme = new Terminal.Gui.Drawing.Scheme(
            new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Gold, headerBg, Terminal.Gui.Drawing.TextStyle.Bold));
        var usersLbl = new Label { X = 1, Y = 0, Width = 24, Height = 1, Text = "Online players:" };
        usersLbl.SetScheme(headerScheme);
        var usersList = new ListView { X = 1, Y = 1, Width = 24, Height = 8 };
        var roomsLbl = new Label { X = 27, Y = 0, Width = Dim.Fill(1), Height = 1, Text = "Rooms:" };
        roomsLbl.SetScheme(headerScheme);
        var roomsList = new ListView { X = 27, Y = 1, Width = Dim.Fill(1), Height = 8 };
        var chatLbl = new Label { X = 1, Y = 10, Width = Dim.Fill(1), Height = 1, Text = "Lobby chat:" };
        chatLbl.SetScheme(headerScheme);
        var chatList = new ListView { X = 1, Y = 11, Width = Dim.Fill(1), Height = 5 };
        var chatInput = new TextField { X = 1, Y = 17, Width = Dim.Fill(12), Height = 1 };
        var sendBtn = new Button { X = Pos.Right(chatInput) + 1, Y = 17, Text = "Send" };

        var roomIds = new List<string>();
        var chatLines = new List<string>();

        Button? joinBtn = null;
        void UpdateJoinEnabled()
        {
            if (joinBtn is null) return;
            joinBtn.Enabled = roomsList.SelectedItem is { } sel && sel >= 0 && sel < roomIds.Count;
            joinBtn.SetNeedsDraw();
        }
        roomsList.ValueChanged += (_, _) => UpdateJoinEnabled();

        updateLobby = (users, rooms) =>
        {
            usersList.SetSource(new System.Collections.ObjectModel.ObservableCollection<string>(users));
            roomIds.Clear();
            var roomLabels = new List<string>();
            foreach (var (id, summary) in rooms)
            {
                roomIds.Add(id);
                roomLabels.Add(summary);
            }
            roomsList.SetSource(new System.Collections.ObjectModel.ObservableCollection<string>(roomLabels));
            var visibleRows = Math.Clamp(Math.Max(users.Count, rooms.Count), 1, 8);
            var chatHeaderY = 1 + visibleRows + 1;
            chatLbl.Y = chatHeaderY;
            chatList.Y = chatHeaderY + 1;
            chatList.Height = Math.Max(2, 16 - (chatHeaderY + 1));
            lobbyPanel.SetNeedsLayout();
            usersList.SetNeedsDraw();
            roomsList.SetNeedsDraw();
            chatLbl.SetNeedsDraw();
            chatList.SetNeedsDraw();
            UpdateJoinEnabled();
        };

        appendChat = line =>
        {
            chatLines.Add(line);
            if (chatLines.Count > 50) chatLines.RemoveAt(0);
            chatList.SetSource(new System.Collections.ObjectModel.ObservableCollection<string>(chatLines));
            chatList.SelectedItem = Math.Max(0, chatLines.Count - 1);
            chatList.SetNeedsDraw();
        };

        void DoSend()
        {
            var text = chatInput.Text?.ToString()?.Trim();
            if (string.IsNullOrEmpty(text)) return;
            chatInput.Text = "";
            onSendChat(text);
        }

        sendBtn.Accepting += (_, e) => { DoSend(); e.Handled = true; };
        chatInput.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Enter)
            {
                DoSend();
                e.Handled = true;
            }
        };

        roomsList.Accepting += (_, e) =>
        {
            var idx = roomsList.SelectedItem ?? -1;
            if (idx >= 0 && idx < roomIds.Count)
            {
                onJoinRoom(roomIds[idx]);
                e.Handled = true;
            }
        };

        lobbyPanel.Add(usersLbl, usersList, roomsLbl, roomsList, chatLbl, chatList, chatInput, sendBtn);

        // Embedded Create Room step (reuses BotPersonaRoster)
        var onlineInitial = initialSettings?.OnlineRoom;
        var roomNameLbl = new Label { X = 1, Y = 1, Width = 14, Height = 1, Text = "Room name:" };
        var roomNameInput = new TextField
        {
            X = 16,
            Y = 1,
            Width = 30,
            Text = !string.IsNullOrWhiteSpace(onlineInitial?.RoomName) ? onlineInitial.RoomName : $"{playerName}'s Room",
        };
        var maxPlayers = onlineInitial is not null ? Math.Clamp(onlineInitial.MaxPlayers, 2, 5) : 4;
        var botCount = onlineInitial is not null ? Math.Clamp(onlineInitial.BotCount, 0, maxPlayers - 1) : 1;
        var minRank = onlineInitial is not null ? Math.Max(0, onlineInitial.MinRank) : 0;
        var auctionOnDecline = onlineInitial?.AuctionOnDecline ?? initialSettings?.AuctionOnDecline ?? false;
        var doubleGoOnLanding = onlineInitial?.DoubleGoOnLanding ?? initialSettings?.DoubleGoOnLanding ?? false;
        var freeParkingPot = onlineInitial?.FreeParkingPot ?? initialSettings?.FreeParkingPot ?? true;
        var selectedBots = new[] { 0, 1, 2, 3 };
        if (onlineInitial?.BotPersonas is { Length: > 0 } savedBots)
        {
            for (var i = 0; i < Math.Min(selectedBots.Length, savedBots.Length); i++)
            {
                var found = Array.FindIndex(BotPersonaRoster, p => string.Equals(p.Name, savedBots[i], StringComparison.OrdinalIgnoreCase));
                if (found >= 0) selectedBots[i] = found;
            }
        }

        var maxLbl = new Label { X = 1, Y = 3, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var botLbl = new Label { X = 1, Y = 4, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var rankLbl = new Label { X = 1, Y = 5, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var auctionLbl = new Label { X = 1, Y = 7, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var doubleGoLbl = new Label { X = 1, Y = 8, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var freeParkingLbl = new Label { X = 1, Y = 9, Width = Dim.Fill(1), Height = 1, CanFocus = true };
        var botRows = new View { X = 1, Y = 11, Width = Dim.Fill(1), Height = 4, CanFocus = true };
        var hintContainer = new View { X = 1, Y = 15, Width = Dim.Fill(1), Height = 1 };

        void SetCreateHint(string key, string desc)
        {
            var curBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
            SetColoredHint(
                hintContainer,
                curBg,
                (key, MonopolyTheme.Gold),
                (desc, Terminal.Gui.Drawing.Color.Gray));
        }

        SetCreateHint("Type", " room name");
        roomNameInput.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("Type", " room name"); };
        maxLbl.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("←/→", " adjust"); };
        botLbl.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("←/→", " adjust"); };
        rankLbl.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("←/→", " adjust"); };
        auctionLbl.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("Space", " toggle"); };
        doubleGoLbl.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("Space", " toggle"); };
        freeParkingLbl.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("Space", " toggle"); };

        void RebuildCreateBots()
        {
            botRows.RemoveAll();
            var styleBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
            for (var i = 0; i < botCount; i++)
            {
                var idx = i;
                var row = new Label { X = 0, Y = i, Width = 26, Height = 1, CanFocus = true };
                var styleLbl = CreateBotPersonaStyleLabel(26, i, styleBg);
                void UpdateRow()
                {
                    var p = BotPersonaRoster[selectedBots[idx]];
                    row.Text = $"Bot {idx + 1}: [{p.Name,-16}]";
                    styleLbl.Text = $" - {p.Style}";
                    row.SetNeedsDraw();
                    styleLbl.SetNeedsDraw();
                }
                UpdateRow();
                row.HasFocusChanged += (_, e) => { if (e.NewValue) SetCreateHint("←/→", " cycle bot"); };
                row.KeyDown += (_, e) =>
                {
                    if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft)
                    {
                        selectedBots[idx] = (selectedBots[idx] - 1 + BotPersonaRoster.Length) % BotPersonaRoster.Length;
                        UpdateRow();
                        e.Handled = true;
                    }
                    else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight || e.KeyCode == Terminal.Gui.Drivers.KeyCode.Space)
                    {
                        selectedBots[idx] = (selectedBots[idx] + 1) % BotPersonaRoster.Length;
                        UpdateRow();
                        e.Handled = true;
                    }
                };
                botRows.Add(row, styleLbl);
            }
            hintContainer.Y = 11 + botCount + 1;
            botRows.SetNeedsLayout();
            hintContainer.SetNeedsLayout();
        }

        void RefreshCreate()
        {
            maxLbl.Text = $"Max players:    [{maxPlayers}]";
            botLbl.Text = $"Bot opponents:  [{botCount}]";
            rankLbl.Text = $"Min rank:       [{minRank}]";
            auctionLbl.Text = FormatRuleToggle(auctionOnDecline, "Auction on decline");
            doubleGoLbl.Text = FormatRuleToggle(doubleGoOnLanding, "Double GO on landing (£400)");
            freeParkingLbl.Text = FormatRuleToggle(freeParkingPot, "Free Parking pot");
            maxLbl.SetNeedsDraw();
            botLbl.SetNeedsDraw();
            rankLbl.SetNeedsDraw();
            auctionLbl.SetNeedsDraw();
            doubleGoLbl.SetNeedsDraw();
            freeParkingLbl.SetNeedsDraw();
            RebuildCreateBots();
        }

        WireRuleToggle(auctionLbl, () => { auctionOnDecline = !auctionOnDecline; RefreshCreate(); });
        WireRuleToggle(doubleGoLbl, () => { doubleGoOnLanding = !doubleGoOnLanding; RefreshCreate(); });
        WireRuleToggle(freeParkingLbl, () => { freeParkingPot = !freeParkingPot; RefreshCreate(); });

        maxLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft && maxPlayers > 2)
            {
                maxPlayers--;
                if (botCount >= maxPlayers) botCount = maxPlayers - 1;
                RefreshCreate();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight && maxPlayers < 5)
            {
                maxPlayers++;
                RefreshCreate();
                e.Handled = true;
            }
        };
        botLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft && botCount > 0)
            {
                botCount--;
                RefreshCreate();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight && botCount < maxPlayers - 1)
            {
                botCount++;
                RefreshCreate();
                e.Handled = true;
            }
        };
        rankLbl.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorLeft && minRank > 0)
            {
                minRank = Math.Max(0, minRank - 100);
                RefreshCreate();
                e.Handled = true;
            }
            else if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.CursorRight)
            {
                minRank += 100;
                RefreshCreate();
                e.Handled = true;
            }
        };

        RefreshCreate();
        createPanel.Add(roomNameLbl, roomNameInput, maxLbl, botLbl, rankLbl, auctionLbl, doubleGoLbl, freeParkingLbl, botRows, hintContainer);
        dialog.Add(breadcrumbLbl, lobbyPanel, createPanel, awaitingPanel);

        var step = 0; // 0 = Lobby, 1 = Create Room, 2 = Awaiting Players
        var backBtn = new Button { Text = "Back" };
        var createBtn = new Button { Text = "Create Room" };
        var readyBtn = new Button { Text = "Count me in!", Visible = false };
        readyBtn.Accepting += (_, e) =>
        {
            onReady?.Invoke();
            e.Handled = true;
        };
        joinBtn = new Button { Text = "Join Room", IsDefault = true, Enabled = false };

        var isHost = false;
        void SetStep(int nextStep)
        {
            step = nextStep;
            lobbyPanel.Visible = step == 0;
            createPanel.Visible = step == 1;
            awaitingPanel.Visible = step == 2;
            breadcrumbLbl.Visible = step > 0;
            breadcrumbLbl.Text = step switch
            {
                1 => "Lobby  ▸  Create Room",
                2 => "Lobby  ▸  Create Room  ▸  Awaiting Players",
                _ => "Lobby",
            };
            createBtn.Visible = step < 2;
            createBtn.Text = step == 1 ? "Create" : "Create Room";
            createBtn.IsDefault = step == 1;
            readyBtn.Visible = step == 2 && !isHost;
            readyBtn.IsDefault = step == 2 && !isHost;
            joinBtn.Visible = step == 0;
            joinBtn.IsDefault = step == 0;
            breadcrumbLbl.SetNeedsDraw();
            dialog.SetNeedsLayout();
            if (step == 1) createBtn.SetFocus();
            else if (step == 2) (readyBtn.Visible ? readyBtn : backBtn).SetFocus();
            else createBtn.SetFocus();
        }

        backBtn.Accepting += (_, e) =>
        {
            if (step == 2) { onLeaveRoom?.Invoke(); SetStep(0); }
            else if (step == 1) SetStep(0);
            else dialog.RequestStop();
            e.Handled = true;
        };
        createBtn.Accepting += (_, e) =>
        {
            if (step == 0)
            {
                SetStep(1);
            }
            else if (step == 1)
            {
                var name = roomNameInput.Text?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(name)) name = $"{playerName}'s Room";
                onSaveOnlineSettings?.Invoke(new OnlineRoomSettings(
                    RoomName: name,
                    MaxPlayers: maxPlayers,
                    BotCount: botCount,
                    MinRank: minRank,
                    AuctionOnDecline: auctionOnDecline,
                    DoubleGoOnLanding: doubleGoOnLanding,
                    FreeParkingPot: freeParkingPot,
                    BotPersonas: selectedBots.Take(botCount).Select(idx => BotPersonaRoster[idx].Name).ToArray()));
                awaitingTitleLbl.Text = $"Awaiting players in {name}...";
                awaitingDetails.RemoveAll();
                var detailBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
                var detailRow = 0;
                var activeRules = new List<string>();
                if (auctionOnDecline) activeRules.Add("Auction on decline");
                if (doubleGoOnLanding) activeRules.Add("Double GO on landing (£400)");
                if (freeParkingPot) activeRules.Add("Free Parking pot");
                var rulesText = activeRules.Count > 0 ? string.Join(" · ", activeRules) : "Standard rules";
                awaitingDetails.Add(new Label { X = 0, Y = detailRow++, Width = Dim.Fill(), Height = 1, Text = $"Rules: {rulesText}" });
                detailRow++;
                var seatsHeader = new Label { X = 0, Y = detailRow++, Width = Dim.Fill(), Height = 1, Text = "Players:" };
                seatsHeader.SetScheme(headerScheme);
                awaitingDetails.Add(seatsHeader);
                void AddReadyRow(string text, bool ready)
                {
                    if (ready)
                    {
                        var tick = new Label { X = 0, Y = detailRow, Width = 2, Height = 1, Text = "✓ " };
                        tick.SetScheme(new Terminal.Gui.Drawing.Scheme(
                            new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.BrightGreen, detailBg)));
                        awaitingDetails.Add(tick);
                    }
                    awaitingDetails.Add(new Label { X = 2, Y = detailRow++, Width = Dim.Fill(), Height = 1, Text = text });
                }
                AddReadyRow(playerName, ready: true);
                for (var bi = 0; bi < botCount; bi++)
                    AddReadyRow(BotPersonaRoster[selectedBots[bi]].Name, ready: true);
                var openSlots = Math.Max(0, maxPlayers - 1 - botCount);
                for (var oi = 0; oi < openSlots; oi++)
                {
                    var availLbl = new Label { X = 2, Y = detailRow++, Width = Dim.Fill(), Height = 1, Text = "Available" };
                    availLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                        new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Gold, detailBg)));
                    awaitingDetails.Add(availLbl);
                }
                awaitingDetails.SetNeedsLayout();
                awaitingDetails.SetNeedsDraw();
                awaitingCountdownLbl.Text = "Waiting for remaining players to join...";
                onCreateRoom(name, maxPlayers, botCount, minRank);
                isHost = true;
                SetStep(2);
            }
            e.Handled = true;
        };
        joinBtn.Accepting += (_, e) =>
        {
            var idx = roomsList.SelectedItem ?? -1;
            if (idx >= 0 && idx < roomIds.Count)
                onJoinRoom(roomIds[idx]);
            e.Handled = true;
        };

        dialog.AddButton(backBtn);
        dialog.AddButton(createBtn);
        dialog.AddButton(joinBtn);
        dialog.AddButton(readyBtn);

        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Terminal.Gui.Drivers.KeyCode.Esc)
            {
                if (step == 2) { onLeaveRoom?.Invoke(); SetStep(0); }
                else if (step > 0) SetStep(0);
                else dialog.RequestStop();
                e.Handled = true;
            }
        };

        showRoom = (roomName, max, seats, startDeadline) =>
        {
            awaitingTitleLbl.Text = $"Awaiting players in {roomName}...";
            awaitingDetails.RemoveAll();
            var detailBg = dialog.GetAttributeForRole(Terminal.Gui.Drawing.VisualRole.Normal).Background;
            var detailRow = 0;
            var seatsHeader = new Label { X = 0, Y = detailRow++, Width = Dim.Fill(), Height = 1, Text = "Players:" };
            seatsHeader.SetScheme(headerScheme);
            awaitingDetails.Add(seatsHeader);
            foreach (var (seatName, isReady) in seats)
            {
                if (isReady)
                {
                    var tick = new Label { X = 0, Y = detailRow, Width = 2, Height = 1, Text = "✓ " };
                    tick.SetScheme(new Terminal.Gui.Drawing.Scheme(
                        new Terminal.Gui.Drawing.Attribute(Terminal.Gui.Drawing.Color.BrightGreen, detailBg)));
                    awaitingDetails.Add(tick);
                }
                awaitingDetails.Add(new Label { X = 2, Y = detailRow++, Width = Dim.Fill(), Height = 1, Text = seatName });
            }
            var openSlots = Math.Max(0, max - seats.Count);
            for (var oi = 0; oi < openSlots; oi++)
            {
                var availLbl = new Label { X = 2, Y = detailRow++, Width = Dim.Fill(), Height = 1, Text = "Available" };
                availLbl.SetScheme(new Terminal.Gui.Drawing.Scheme(
                    new Terminal.Gui.Drawing.Attribute(MonopolyTheme.Gold, detailBg)));
                awaitingDetails.Add(availLbl);
            }
            awaitingDetails.SetNeedsLayout();
            awaitingDetails.SetNeedsDraw();
            if (startDeadline is { } deadline)
            {
                var secs = Math.Max(0, (int)Math.Ceiling((deadline - DateTimeOffset.UtcNow).TotalSeconds));
                awaitingCountdownLbl.Text = $"Starting in {secs}s...";
            }
            else
            {
                awaitingCountdownLbl.Text = "Waiting for remaining players to join...";
            }
            awaitingCountdownLbl.SetNeedsDraw();
            SetStep(2);
        };

        createBtn.SetFocus();
        return dialog;
    }
}
